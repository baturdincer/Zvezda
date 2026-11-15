using System.Collections.Generic;
using UnityEngine;

namespace Zvezda
{
    /// <summary>Lobby, resource bar, selection/command panel, minimap, health bars, match result.</summary>
    public class GameUI : MonoBehaviour
    {
        string sessionName = "zvezda-demo";
        const float BottomH = 170f, MiniSize = 170f;

        void OnGUI()
        {
            UiTheme.Ensure();
            if (Event.current.type == EventType.Layout) UiState.BeginFrame();
            var net = ZvezdaNetwork.Instance;
            if (net == null) return;

            if (!net.InSession) { DrawLobby(net); TrackFocus(); return; }

            DrawWorldOverlays();
            DrawTopBar(net);
            var local = PlayerAgent.Local;
            if (local == null) { CenterBox("Synchronising with the host..."); return; }

            var match = World.Match;
            if (match != null && match.IsSpawned && match.Phase == MatchState.PhaseWaiting)
            {
                var r = CenterBox(net.IsHost ? "Waiting for the second player to join session '" + net.SessionName + "'" : "Waiting for the match to start");
                if (net.IsHost && GUI.Button(new Rect(r.x + r.width / 2 - 110, r.yMax + 6, 220, 30), "START ALONE (TEST)", UiTheme.Button)) match.ForceStart();
            }
            DrawMinimap();
            DrawSelectionPanel(local);
            DrawToast();
            if (match != null && match.IsSpawned && match.Phase == MatchState.PhaseEnded) DrawResult(net, local, match);
            TrackFocus();
        }

        static void TrackFocus()
        {
            if (Event.current.type == EventType.Repaint)
                UiState.TextFocused = GUIUtility.keyboardControl != 0 && GUI.GetNameOfFocusedControl().StartsWith("txt");
        }

        // ------------------------------------------------------------------ lobby -------------
        void DrawLobby(ZvezdaNetwork net)
        {
            UiTheme.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.07f, 0.07f, 0.08f));
            UiTheme.Fill(new Rect(0, Screen.height * 0.16f, Screen.width, 96), UiTheme.Red);
            GUI.Label(new Rect(0, Screen.height * 0.16f, Screen.width, 70), "★  Z V E Z D A  ★", UiTheme.Title);
            GUI.Label(new Rect(0, Screen.height * 0.16f + 62, Screen.width, 26), "RED DIRECTIVE  -  AGENTIC MULTIPLAYER RTS", UiTheme.Center);

            var box = new Rect(Screen.width / 2 - 230, Screen.height * 0.16f + 130, 460, 360);
            GUILayout.BeginArea(box, UiTheme.Panel);
            GUILayout.Label("SESSION NAME (both players must type the same name)", UiTheme.Small);
            GUI.SetNextControlName("txtSession");
            sessionName = GUILayout.TextField(sessionName, 32, UiTheme.Field, GUILayout.Height(28));
            GUILayout.Space(8);
            GUI.enabled = !net.Busy && sessionName.Trim().Length > 0;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("HOST MATCH\n(player 1 - Red)", UiTheme.Button, GUILayout.Height(46))) net.StartSession(true, sessionName.Trim());
            if (GUILayout.Button("JOIN MATCH\n(player 2 - Blue)", UiTheme.Button, GUILayout.Height(46))) net.StartSession(false, sessionName.Trim());
            GUILayout.EndHorizontal();
            GUI.enabled = true;
            GUILayout.Space(8);
            GUILayout.Label("AI GATEWAY URL", UiTheme.Small);
            var gateway = AI.AiCommanderPanel.Instance != null ? AI.AiCommanderPanel.Instance.Gateway : null;
            if (gateway != null)
            {
                GUI.SetNextControlName("txtGateway");
                gateway.SetBaseUrl(GUILayout.TextField(gateway.BaseUrl, 80, UiTheme.Field, GUILayout.Height(26)));
            }
            DrawGatewayStatus();
            GUILayout.Space(6);
            GUILayout.Label(net.Status, UiTheme.Wrap);
            GUILayout.EndArea();
            GUI.Label(new Rect(0, Screen.height - 30, Screen.width, 22),
                "Left click / drag: select   Right click: move, attack, gather   Ctrl+Right click: attack-move   WASD: camera   Q: select army   X: stop   F1: AI commander", UiTheme.Small);
        }

        static void DrawGatewayStatus()
        {
            var launcher = AI.GatewayLauncher.Instance;
            if (launcher == null) return;
            Color c = launcher.Status == AI.GatewayLauncher.State.Ready ? UiTheme.Good
                    : launcher.Status == AI.GatewayLauncher.State.Failed ? UiTheme.Bad : UiTheme.Gold;
            GUILayout.Space(4);
            UiTheme.Colored("AI: " + launcher.Message, c, UiTheme.Wrap);
            GUILayout.BeginHorizontal();
            launcher.SetAutoStart(GUILayout.Toggle(launcher.AutoStart, " Start the AI gateway automatically", UiTheme.Small));
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("RESTART / CHECK", UiTheme.Button, GUILayout.Width(130), GUILayout.Height(22))) launcher.Restart();
            GUILayout.EndHorizontal();
            if (!launcher.AiDirValid)
            {
                GUILayout.Label("AI FOLDER (the folder that contains gateway/app.py)", UiTheme.Small);
                GUI.SetNextControlName("txtAiDir");
                launcher.SetAiDir(GUILayout.TextField(launcher.AiDir, 260, UiTheme.Field, GUILayout.Height(24)));
            }
        }

        // ------------------------------------------------------------------ top bar -----------
        void DrawTopBar(ZvezdaNetwork net)
        {
            var r = new Rect(0, 0, Screen.width, 30);
            UiState.Block(r);
            UiTheme.Fill(r, new Color(0.09f, 0.09f, 0.10f, 0.95f));
            UiTheme.Fill(new Rect(0, 30, Screen.width, 3), UiTheme.Red);
            var p = PlayerAgent.Local;
            GUILayout.BeginArea(new Rect(10, 5, Screen.width - 20, 24));
            GUILayout.BeginHorizontal();
            if (p != null)
            {
                UiTheme.Colored("★ " + Visuals.TeamName(p.PlayerIndex).ToUpper(), Visuals.TeamColor(p.PlayerIndex) * 1.6f, UiTheme.Label, GUILayout.Width(150));
                GUILayout.Label("STEEL " + p.Steel, UiTheme.Label, GUILayout.Width(100));
                GUILayout.Label("COAL " + p.Coal, UiTheme.Label, GUILayout.Width(100));
                GUILayout.Label("OIL " + p.Oil, UiTheme.Label, GUILayout.Width(90));
                UiTheme.Colored("POPULATION " + p.Pop + " / " + p.PopCap, p.Pop >= p.PopCap ? UiTheme.Bad : UiTheme.Cream, UiTheme.Label, GUILayout.Width(170));
            }
            GUILayout.FlexibleSpace();
            float t = World.Match != null && World.Match.IsSpawned ? World.Match.GameTime : 0f;
            GUILayout.Label(string.Format("{0:00}:{1:00}", (int)t / 60, (int)t % 60), UiTheme.Label, GUILayout.Width(50));
            GUILayout.Label((net.IsHost ? "HOST" : "CLIENT") + " - " + net.SessionName, UiTheme.Small, GUILayout.Width(170));
            if (GUILayout.Button("LEAVE", UiTheme.Button, GUILayout.Width(60), GUILayout.Height(20))) net.LeaveSession();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        // ------------------------------------------------------------------ world overlays ----
        void DrawWorldOverlays()
        {
            if (Event.current.type != EventType.Repaint) return;
            var cam = Camera.main;
            if (cam == null) return;
            foreach (var kv in World.ById)
            {
                var e = kv.Value;
                if (e == null || !e.Alive || !e.VisibleToLocal || e is ResourceNode) continue;
                var b = e as BuildingEntity;
                bool damaged = e.Hp < e.MaxHp - 0.5f;
                bool busy = b != null && (!b.Completed || b.QueueCount > 0 || b.ResearchTech >= 0);
                if (!damaged && !busy) continue;
                Vector3 sp = cam.WorldToScreenPoint(e.transform.position + Vector3.up * (e.VisualHeight + 0.35f));
                if (sp.z <= 0f) continue;
                float w = b != null ? 60f : 30f;
                var bar = new Rect(sp.x - w / 2, Screen.height - sp.y, w, 4);
                UiTheme.Fill(bar, new Color(0, 0, 0, 0.8f));
                float f = Mathf.Clamp01(e.Hp / e.MaxHp);
                UiTheme.Fill(new Rect(bar.x, bar.y, w * f, 4), f > 0.5f ? UiTheme.Good : f > 0.25f ? UiTheme.Gold : UiTheme.Bad);
                if (b != null && b.IsMine && busy)
                {
                    float prog = !b.Completed ? b.BuildProgress : b.QueueCount > 0 ? b.QueueProgress : b.ResearchProgress;
                    UiTheme.Fill(new Rect(bar.x, bar.y + 6, w, 3), new Color(0, 0, 0, 0.8f));
                    UiTheme.Fill(new Rect(bar.x, bar.y + 6, w * Mathf.Clamp01(prog), 3), new Color(0.5f, 0.75f, 1f));
                }
            }
            var sel = SelectionController.Instance;
            if (sel != null && sel.Dragging)
            {
                var d = sel.DragRect;
                var gr = new Rect(d.xMin, Screen.height - d.yMax, d.width, d.height);
                UiTheme.Fill(gr, new Color(0.3f, 1f, 0.4f, 0.12f));
                UiTheme.Fill(new Rect(gr.x, gr.y, gr.width, 1), UiTheme.Good); UiTheme.Fill(new Rect(gr.x, gr.yMax, gr.width, 1), UiTheme.Good);
                UiTheme.Fill(new Rect(gr.x, gr.y, 1, gr.height), UiTheme.Good); UiTheme.Fill(new Rect(gr.xMax, gr.y, 1, gr.height), UiTheme.Good);
            }
        }

        // ------------------------------------------------------------------ minimap -----------
        void DrawMinimap()
        {
            var r = new Rect(8, Screen.height - MiniSize - 8, MiniSize, MiniSize);
            UiState.Block(r);
            UiTheme.Fill(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), UiTheme.Red);
            UiTheme.Fill(r, new Color(0.22f, 0.24f, 0.2f));
            float half = GameDatabase.HalfMap, k = MiniSize / (half * 2f);
            foreach (var kv in World.ById)
            {
                var e = kv.Value;
                if (e == null || !e.Alive || !e.VisibleToLocal) continue;
                Vector3 p = e.transform.position;
                float s = e is BuildingEntity ? 6f : e is ResourceNode ? 4f : 3f;
                Color c = e is ResourceNode ? UiTheme.Gold : Visuals.TeamColor(e.OwnerIndex) * 1.5f;
                UiTheme.Fill(new Rect(r.x + (p.x + half) * k - s / 2, r.yMax - (p.z + half) * k - s / 2, s, s), c);
            }
            // The fog texture has (0,0) at the south-west corner, as GUI textures are drawn bottom-up.
            if (FogOfWar.Instance != null) GUI.DrawTexture(r, FogOfWar.Instance.Texture);
            if (Event.current.type == EventType.MouseDown && r.Contains(Event.current.mousePosition) && RtsCamera.Instance != null)
            {
                Vector2 m = Event.current.mousePosition;
                RtsCamera.Instance.Focus(new Vector3((m.x - r.x) / k - half, 0f, (r.yMax - m.y) / k - half));
                Event.current.Use();
            }
        }

        // ------------------------------------------------------------------ selection panel ---
        void DrawSelectionPanel(PlayerAgent local)
        {
            var sel = SelectionController.Instance;
            var r = new Rect(MiniSize + 20, Screen.height - BottomH - 8, Mathf.Min(760f, Screen.width - MiniSize - 440f), BottomH);
            if (r.width < 300f) r.width = 300f;
            UiState.Block(r);
            GUILayout.BeginArea(r, UiTheme.Panel);
            if (sel == null || sel.Selected.Count == 0)
            {
                GUILayout.Label("NO SELECTION", UiTheme.Header);
                GUILayout.Label("Select Trudoviks to build and gather, the Assembly or the Heavy Foundry to train, the Design Bureau to research.", UiTheme.Wrap);
                GUILayout.EndArea();
                return;
            }
            Entity first = sel.Selected[0];
            if (sel.Selected.Count == 1) DrawSingle(first, local, sel); else DrawGroup(sel, local);
            GUILayout.EndArea();
        }

        void DrawSingle(Entity e, PlayerAgent local, SelectionController sel)
        {
            string owner = e.OwnerIndex < 0 ? "" : "  -  " + Visuals.TeamName(e.OwnerIndex);
            GUILayout.Label(e.DisplayName.ToUpper() + owner, UiTheme.Header);
            if (e is ResourceNode node) { GUILayout.Label("Remaining: " + node.Amount + " " + node.TypeId, UiTheme.Label); return; }
            GUILayout.Label("Health " + Mathf.CeilToInt(e.Hp) + " / " + Mathf.CeilToInt(e.MaxHp), UiTheme.Label);

            if (e is UnitEntity u)
            {
                GUILayout.Label(u.Def.role + "  |  damage " + u.Def.damage + "  range " + u.Def.range + "  speed " + u.Def.speed + "  |  " + u.UnitState
                                + (u.CarryAmount > 0 ? "  |  carrying " + u.CarryAmount : ""), UiTheme.Small);
                if (u.IsMine && u.Def.IsWorker) DrawBuildMenu(local, sel);
                return;
            }
            var b = (BuildingEntity)e;
            if (!b.Completed) { GUILayout.Label("Under construction: " + Mathf.RoundToInt(b.BuildProgress * 100f) + "%", UiTheme.Label); return; }
            if (!b.IsMine) return;

            if (b.QueueCount > 0)
            {
                var names = new List<string>();
                for (int i = 0; i < b.QueueCount; i++) names.Add(GameDatabase.UnitAt(b.QueueAt(i)).name);
                GUILayout.Label("Queue (" + Mathf.RoundToInt(b.QueueProgress * 100f) + "%): " + string.Join(", ", names), UiTheme.Small);
            }
            if (b.ResearchTech >= 0)
                GUILayout.Label("Researching " + GameDatabase.TechAt(b.ResearchTech).name + ": " + Mathf.RoundToInt(b.ResearchProgress * 100f) + "%", UiTheme.Small);

            GUILayout.BeginHorizontal();
            foreach (string id in b.Def.trains)
            {
                var unit = GameDatabase.Unit(id);
                string why = GameRules.CheckTrain(local, Budget.From(local), unit, 1);
                if (why == null && b.QueueCount >= GameRules.MaxQueue) why = "Production queue is full";
                if (CommandButton(unit.name, unit.cost.ToString(), why))
                    local.Send(new GameCommand { Kind = CommandKind.Train, A = b.EntityId, B = unit.index, C = Event.current.shift ? 5 : 1 });
            }
            foreach (string id in b.Def.researches)
            {
                var tech = GameDatabase.Tech(id);
                if (GameRules.HasTech(local, tech.id)) continue;
                string why = GameRules.CheckResearch(local, Budget.From(local), tech);
                if (why == null && b.ResearchTech >= 0) why = "This bureau is already researching";
                if (CommandButton(tech.name, tech.cost.ToString(), why))
                    local.Send(new GameCommand { Kind = CommandKind.Research, A = b.EntityId, B = tech.index });
            }
            GUILayout.EndHorizontal();
            if (b.Def.trains.Length > 0) GUILayout.Label("Shift+click trains 5.", UiTheme.Small);
        }

        void DrawGroup(SelectionController sel, PlayerAgent local)
        {
            var counts = new Dictionary<string, int>();
            bool anyWorker = false;
            foreach (var e in sel.Selected)
            {
                counts.TryGetValue(e.DisplayName, out int n); counts[e.DisplayName] = n + 1;
                if (e is UnitEntity u && u.IsMine && u.Def.IsWorker) anyWorker = true;
            }
            GUILayout.Label(sel.Selected.Count + " UNITS SELECTED", UiTheme.Header);
            var parts = new List<string>();
            foreach (var kv in counts) parts.Add(kv.Value + " x " + kv.Key);
            GUILayout.Label(string.Join("   ", parts), UiTheme.Wrap);
            if (anyWorker) DrawBuildMenu(local, sel);
        }

        void DrawBuildMenu(PlayerAgent local, SelectionController sel)
        {
            GUILayout.Label("BUILD", UiTheme.Small);
            GUILayout.BeginHorizontal();
            foreach (var def in GameDatabase.Buildings)
            {
                if (!def.buildable) continue;
                if (CommandButton(def.name, def.cost.ToString(), GameRules.CheckBuild(local, Budget.From(local), def))) sel.BeginPlacement(def);
            }
            GUILayout.EndHorizontal();
            if (sel.PendingBuild != null) UiTheme.Colored("Click the map to place the " + sel.PendingBuild.name + " (right click cancels).", UiTheme.Gold, UiTheme.Small);
        }

        /// <summary>A button that is greyed out, with the rule that blocks it, when the action is illegal.</summary>
        static bool CommandButton(string title, string cost, string blockedBy)
        {
            bool was = GUI.enabled;
            GUI.enabled = was && blockedBy == null;
            bool clicked = GUILayout.Button(title + "\n" + (blockedBy ?? cost), UiTheme.Button, GUILayout.Width(138), GUILayout.Height(48));
            GUI.enabled = was;
            return clicked;
        }

        // ------------------------------------------------------------------ misc --------------
        void DrawToast()
        {
            if (Time.time > GameEvents.ToastUntil || string.IsNullOrEmpty(GameEvents.ToastText)) return;
            var r = new Rect(Screen.width / 2 - 260, 44, 520, 28);
            UiTheme.Fill(r, new Color(0.45f, 0.06f, 0.05f, 0.92f));
            GUI.Label(r, GameEvents.ToastText, UiTheme.Center);
        }

        static Rect CenterBox(string text)
        {
            var r = new Rect(Screen.width / 2 - 300, Screen.height / 2 - 30, 600, 44);
            UiTheme.Fill(r, new Color(0.09f, 0.09f, 0.10f, 0.92f));
            GUI.Label(r, text, UiTheme.Center);
            return r;
        }

        void DrawResult(ZvezdaNetwork net, PlayerAgent local, MatchState match)
        {
            bool won = match.WinnerIndex == local.PlayerIndex;
            var r = new Rect(Screen.width / 2 - 260, Screen.height / 2 - 90, 520, 150);
            UiState.Block(r);
            UiTheme.Fill(r, won ? new Color(0.5f, 0.07f, 0.05f, 0.95f) : new Color(0.1f, 0.1f, 0.11f, 0.95f));
            GUI.Label(new Rect(r.x, r.y + 8, r.width, 60), won ? "VICTORY" : "DEFEAT", UiTheme.Title);
            GUI.Label(new Rect(r.x, r.y + 70, r.width, 24),
                won ? "The enemy Comrades' Assembly has fallen." : "Your Comrades' Assembly was destroyed.", UiTheme.Center);
            if (GUI.Button(new Rect(r.x + r.width / 2 - 80, r.y + 106, 160, 30), "LEAVE MATCH", UiTheme.Button)) net.LeaveSession();
        }
    }
}
