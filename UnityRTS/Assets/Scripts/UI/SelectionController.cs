using System.Collections.Generic;
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// Mouse and keyboard control: click / drag-box selection and right-click orders.
    /// It never changes game state itself; it only sends GameCommands through the local PlayerAgent.
    /// </summary>
    public class SelectionController : MonoBehaviour
    {
        public static SelectionController Instance { get; private set; }

        public readonly List<Entity> Selected = new List<Entity>();
        public BuildingDef PendingBuild { get; private set; }
        public bool Dragging { get; private set; }
        public Rect DragRect { get; private set; }

        Vector3 dragStart;
        bool mouseDownOnWorld;
        GameObject ghost;
        Renderer ghostRenderer;

        void Awake() { Instance = this; }

        public void BeginPlacement(BuildingDef def)
        {
            PendingBuild = def;
            if (ghost == null)
            {
                ghost = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(ghost.GetComponent<Collider>());
                ghostRenderer = ghost.GetComponent<Renderer>();
                ghostRenderer.material = new Material(Visuals.SharedMaterial(Color.green));
            }
            ghost.transform.localScale = new Vector3(def.size, 1.5f, def.size);
            ghost.SetActive(true);
        }

        public void CancelPlacement()
        {
            PendingBuild = null;
            if (ghost != null) ghost.SetActive(false);
        }

        public void Select(Entity e)
        {
            ClearSelection();
            if (e != null) { Selected.Add(e); e.SetSelected(true); }
        }

        public void ClearSelection()
        {
            foreach (var e in Selected) if (e != null && e.IsSpawned) e.SetSelected(false);
            Selected.Clear();
        }

        /// <summary>The average position of the selected units of mine (where "the group" is).</summary>
        Vector3 SelectedCenter()
        {
            Vector3 sum = Vector3.zero; int n = 0;
            foreach (int id in SelectedOwnUnitIds()) { var u = World.Get(id); if (u != null) { sum += u.transform.position; n++; } }
            return n > 0 ? sum / n : Vector3.zero;
        }

        public List<int> SelectedOwnUnitIds(bool workersOnly = false)
        {
            var ids = new List<int>();
            foreach (var e in Selected)
                if (e is UnitEntity u && u.Alive && u.IsMine && (!workersOnly || u.Def.IsWorker)) ids.Add(u.EntityId);
            return ids;
        }

        void Update()
        {
            UiState.Refresh();
            Selected.RemoveAll(e => e == null || !e.Alive || !e.VisibleToLocal);
            var local = PlayerAgent.Local;
            if (local == null || !World.IsPlaying) { if (PendingBuild != null) CancelPlacement(); Dragging = false; return; }

            if (PendingBuild != null) { UpdatePlacement(local); return; }

            if (!UiState.TextFocused)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) ClearSelection();
                if (Input.GetKeyDown(KeyCode.X)) SendToUnits(new GameCommand { Kind = CommandKind.Stop });
                if (Input.GetKeyDown(KeyCode.Q)) SelectAllMilitary();
            }

            if (Input.GetMouseButtonDown(0) && !UiState.MouseOverUi) { mouseDownOnWorld = true; dragStart = Input.mousePosition; }
            if (mouseDownOnWorld && Input.GetMouseButton(0))
            {
                Vector3 m = Input.mousePosition;
                Dragging = (m - dragStart).sqrMagnitude > 64f;
                DragRect = Rect.MinMaxRect(Mathf.Min(m.x, dragStart.x), Mathf.Min(m.y, dragStart.y),
                    Mathf.Max(m.x, dragStart.x), Mathf.Max(m.y, dragStart.y));
            }
            if (mouseDownOnWorld && Input.GetMouseButtonUp(0))
            {
                bool add = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                if (Dragging) BoxSelect(add); else ClickSelect(add);
                mouseDownOnWorld = false; Dragging = false;
            }
            if (Input.GetMouseButtonDown(1) && !UiState.MouseOverUi) IssueOrder();
        }

        void SelectAllMilitary()
        {
            ClearSelection();
            foreach (var u in World.Units)
                if (u.Alive && u.IsMine && u.IsMilitary) { Selected.Add(u); u.SetSelected(true); }
        }

        void ClickSelect(bool add)
        {
            Entity hit = EntityUnderCursor();
            if (!add) ClearSelection();
            if (hit == null) return;
            if (add && (!hit.IsMine || Selected.Contains(hit))) return;
            Selected.Add(hit); hit.SetSelected(true);
        }

        void BoxSelect(bool add)
        {
            if (!add) ClearSelection();
            var cam = Camera.main;
            foreach (var u in World.Units)
            {
                if (!u.Alive || !u.IsMine || Selected.Contains(u)) continue;
                Vector3 sp = cam.WorldToScreenPoint(u.transform.position);
                if (sp.z > 0f && DragRect.Contains(new Vector2(sp.x, sp.y))) { Selected.Add(u); u.SetSelected(true); }
            }
        }

        /// <summary>Picking by math: the visible entity whose footprint is closest to the cursor's ground point.</summary>
        public static Entity EntityUnderCursor()
        {
            if (!RtsCamera.GroundPoint(Input.mousePosition, out Vector3 p)) return null;
            Entity best = null; float bestD = 0.7f;
            foreach (var kv in World.ById)
            {
                var e = kv.Value;
                if (e == null || !e.Alive || !e.VisibleToLocal) continue;
                float d = World.FlatDistance(p, e.transform.position) - e.Radius;
                if (d < bestD) { bestD = d; best = e; }
            }
            return best;
        }

        /// <summary>Selected own units that may do `kind` to this target right now (the pure rules decide; the host checks again).</summary>
        List<int> SupportIds(string kind, SupportTarget info)
        {
            var result = new List<int>();
            foreach (int id in SelectedOwnUnitIds())
            {
                var u = World.Get(id) as UnitEntity;
                if (u == null) continue;
                string why = kind == AbilityKinds.Repair ? SupportRules.CheckRepair(u.Def, u.OwnerIndex, info)
                           : kind == AbilityKinds.Heal ? SupportRules.CheckHeal(u.Def, u.OwnerIndex, info)
                           : SupportRules.CheckCapture(u.Def, u.OwnerIndex, info);
                if (why == null) result.Add(id);
            }
            return result;
        }

        void IssueOrder()
        {
            var ids = SelectedOwnUnitIds();
            if (ids.Count == 0) return;
            Entity target = EntityUnderCursor();
            if (target is Village village && !village.IsMine)
            {
                // right click on a village: pay the tribute when one of the selected units already stands next to it, else walk there
                var def = Village.Def; bool near = false;
                foreach (int id in ids)
                {
                    var u = World.Get(id);
                    if (u != null && World.FlatDistance(u.transform.position, village.transform.position) <= def.tributeRange + village.Radius) { near = true; break; }
                }
                if (near) Send(new GameCommand { Kind = CommandKind.Tribute, A = village.EntityId }, ids);
                else
                {
                    Vector3 stand = village.transform.position + (SelectedCenter() - village.transform.position).normalized * (village.Radius + 2f);
                    Send(new GameCommand { Kind = CommandKind.Move, X = stand.x, Z = stand.z }, ids);
                }
                return;
            }
            if (target is TradeColony tradeColony)
            {
                // right click on a trade colony: the selected caravans start a trip with the good chosen in the trade panel; anyone else just walks there
                var caravans = new List<int>();
                foreach (int id in ids) if (World.Get(id) is UnitEntity cu && cu.IsCaravan && cu.RouteState == RouteStates.None && cu.CargoAmount == 0) caravans.Add(id);
                if (caravans.Count > 0 && TradePanel.GoodResource >= 0)
                {
                    Send(new GameCommand { Kind = CommandKind.StartRoute, A = tradeColony.EntityId, B = TradePanel.GoodResource, C = Mathf.Max(1, TradePanel.Lots), X = TradePanel.Repeat ? 1f : 0f }, caravans);
                    return;
                }
            }
            if (target is ResourceNode)
            {
                var workers = SelectedOwnUnitIds(true);
                if (workers.Count > 0) Send(new GameCommand { Kind = CommandKind.Gather, A = target.EntityId }, workers);
                return;
            }
            if (target != null && target.IsMine && target is BuildingEntity farm && farm.Completed && farm.WorkerResource >= 0)
            {
                var workers = SelectedOwnUnitIds(true);
                if (workers.Count > 0) { Send(new GameCommand { Kind = CommandKind.Gather, A = farm.EntityId }, workers); return; }
            }
            if (target != null && target.IsMine && target is BuildingEntity site && !site.Completed)
            {
                var workers = SelectedOwnUnitIds(true);
                if (workers.Count > 0) { Send(new GameCommand { Kind = CommandKind.AssistBuild, A = site.EntityId }, workers); return; }
            }
            if (target != null && target.IsMine && (target is UnitEntity || (target is BuildingEntity done && done.Completed)))
            {
                // right click on a hurt friendly: whoever in the selection can repair or heal it goes to work; the others just walk on below
                var info = SupportAdapter.Of(target);
                var fixers = SupportIds(AbilityKinds.Repair, info);
                var healers = SupportIds(AbilityKinds.Heal, info);
                if (fixers.Count > 0) { Send(new GameCommand { Kind = CommandKind.Repair, A = target.EntityId }, fixers); }
                if (healers.Count > 0) { Send(new GameCommand { Kind = CommandKind.Heal, A = target.EntityId }, healers); }
                if (fixers.Count + healers.Count > 0) return;
            }
            if (target != null && !target.IsMine && target is BuildingEntity enemyBuilding)
            {
                var takers = SupportIds(AbilityKinds.Capture, SupportAdapter.Of(enemyBuilding));
                if (takers.Count > 0) Send(new GameCommand { Kind = CommandKind.Capture, A = enemyBuilding.EntityId }, takers);
                var rest = new List<int>();
                foreach (int id in ids) if (!takers.Contains(id)) rest.Add(id);
                if (rest.Count > 0) Send(new GameCommand { Kind = CommandKind.Attack, A = enemyBuilding.EntityId }, rest);
                return;
            }
            if (target != null && !target.IsMine && target.OwnerIndex >= 0)
            {
                Send(new GameCommand { Kind = CommandKind.Attack, A = target.EntityId }, ids);
                return;
            }
            if (RtsCamera.GroundPoint(Input.mousePosition, out Vector3 p))
            {
                bool attackMove = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
                Send(new GameCommand { Kind = attackMove ? CommandKind.AttackMove : CommandKind.Move, X = p.x, Z = p.z }, ids);
            }
        }

        void UpdatePlacement(PlayerAgent local)
        {
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1)) { CancelPlacement(); return; }
            if (!RtsCamera.GroundPoint(Input.mousePosition, out Vector3 p)) return;
            Vector3 spot = GridMap.ToWorldSnap(p);
            bool ok = GridMap.IsAreaFree(spot, PendingBuild.size) && FogOfWar.Instance.IsVisible(spot);
            ghost.transform.position = spot + Vector3.up * 0.75f;
            ghostRenderer.material.color = ok ? new Color(0.2f, 0.9f, 0.3f) : new Color(0.9f, 0.2f, 0.2f);
            if (Input.GetMouseButtonDown(0) && !UiState.MouseOverUi)
            {
                var workers = SelectedOwnUnitIds(true);
                if (ok && workers.Count > 0)
                {
                    if (workers.Count > GameCommand.MaxIds) workers.RemoveRange(GameCommand.MaxIds, workers.Count - GameCommand.MaxIds);
                    local.Send(new GameCommand { Kind = CommandKind.Build, A = PendingBuild.index, X = spot.x, Z = spot.z, Ids = workers.ToArray() });
                    CancelPlacement();
                }
                else GameEvents.Toast(ok ? "Select a Trudovik first" : "Cannot build there");
            }
        }

        void SendToUnits(GameCommand template)
        {
            var ids = SelectedOwnUnitIds();
            if (ids.Count > 0) Send(template, ids);
        }

        public static void Send(GameCommand template, IList<int> ids)
        {
            var local = PlayerAgent.Local;
            if (local == null) return;
            AutoExplore.Cancel(ids);                       // any other order ends the exploring of those units
            foreach (var c in GameCommand.Split(template, ids)) local.Send(c);
        }
    }
}
