using System.Collections.Generic;
using UnityEngine;

namespace Zvezda.AI
{
    public class ActionOutcome
    {
        public int index;
        public bool ok;
        public string reason = "";
        /// <summary>Set when the action waits for a building that an earlier action of the plan builds; its later fate is on this item.</summary>
        public AiDeferredActions.Item deferred;
    }

    /// <summary>
    /// Turns an APPROVED, schema-valid plan into ordinary GameCommands.
    ///
    ///   approve -> GameActionValidator (live state) -> GameCommand -> PlayerAgent.RPC_Command -> host CommandProcessor
    ///
    /// This is the same RPC and the same host-side validation a mouse click uses. The AI has no
    /// other way to affect the match: it cannot spawn, set resources or call Fusion APIs.
    /// </summary>
    public static class AiPlanExecutor
    {
        public static List<ActionOutcome> Execute(ActionPlan plan, PlayerAgent player, FogOfWar fog)
        {
            var outcomes = new List<ActionOutcome>();
            var validator = new GameActionValidator(player, fog);
            var planned = new Dictionary<int, int>();
            var usedCaravans = new HashSet<int>();
            // One worker builds one thing at a time (a new order replaces the old one), and the client does not see a worker's new job until the host has
            // replicated it: so every BUILD of a plan gets its OWN workers, the idle ones shared out over the buildings, the first building first.
            var usedWorkers = new HashSet<int>();
            int builds = 0;
            foreach (var a in plan.actions) if (a != null && a.action_type == "BUILD") builds++;
            int[] shares = PlanSequence.BuilderShares(IdleWorkerCount(player), builds, MaxBuildersPerSite);
            int buildIndex = 0, researchStarted = 0;
            for (int i = 0; i < plan.actions.Count; i++)
            {
                var action = plan.actions[i];
                var check = validator.Validate(action);
                var outcome = new ActionOutcome { index = i, ok = check.Ok, reason = check.Reason };
                if (check.Ok && check.WaitsFor != null)
                {
                    // a second step: legal now, carried out when the building it needs is finished
                    outcome.deferred = AiDeferredActions.Add(player, action, check.WaitsFor, i);
                    outcome.reason = "waits for the " + AiDeferredActions.BuildingName(check.WaitsFor);
                }
                else if (check.Ok && !Dispatch(action, player, fog, planned, usedCaravans, usedWorkers, shares, ref buildIndex, ref researchStarted))
                {
                    outcome.ok = false; outcome.reason = "Could not be converted to a command";
                }
                outcomes.Add(outcome);
            }
            return outcomes;
        }

        /// <summary>One action on its own, against the state now: validator, then the same command road. Used for the second step of a plan once its building stands.</summary>
        public static ActionOutcome ExecuteOne(AiAction action, PlayerAgent player, FogOfWar fog)
        {
            var check = new GameActionValidator(player, fog).Validate(action);
            var outcome = new ActionOutcome { ok = check.Ok, reason = check.Reason };
            int researchStarted = 0, buildIndex = 0;
            var shares = new[] { Mathf.Clamp(IdleWorkerCount(player), 1, MaxBuildersPerSite) };      // a building ordered on its own: the idle workers build it together
            if (check.Ok && check.WaitsFor != null) { outcome.ok = false; outcome.reason = "the building it needs is not finished"; }
            else if (check.Ok && !Dispatch(action, player, fog, new Dictionary<int, int>(), new HashSet<int>(), new HashSet<int>(), shares, ref buildIndex, ref researchStarted))
            {
                outcome.ok = false; outcome.reason = "Could not be converted to a command";
            }
            return outcome;
        }

        static bool Dispatch(AiAction a, PlayerAgent player, FogOfWar fog, Dictionary<int, int> planned, HashSet<int> usedCaravans, HashSet<int> usedWorkers,
                             int[] shares, ref int buildIndex, ref int researchStarted)
        {
            switch (a.action_type)
            {
                case "TRAIN_UNIT":
                {
                    var unit = GameDatabase.Unit(a.unit_type);
                    var producer = FindProducer(player, unit, a.count, planned);
                    if (producer == null) return false;
                    planned[producer.EntityId] = (planned.TryGetValue(producer.EntityId, out int n) ? n : 0) + a.count;
                    player.Send(new GameCommand { Kind = CommandKind.Train, A = producer.EntityId, B = unit.index, C = a.count });
                    return true;
                }
                case "BUILD":
                {
                    var def = GameDatabase.Building(a.building_type);
                    if (!FindBuildSpot(player, def, a.target_zone, out Vector3 spot)) return false;
                    int want = shares != null && buildIndex < shares.Length ? shares[buildIndex] : 1;
                    buildIndex++;
                    var builders = FindWorkers(player, spot, want, usedWorkers);
                    if (builders.Count == 0) return false;
                    foreach (var id in builders) usedWorkers.Add(id);
                    player.Send(new GameCommand { Kind = CommandKind.Build, A = def.index, X = spot.x, Z = spot.z, Ids = builders.ToArray() });
                    return true;
                }
                case "MOVE_GROUP":
                {
                    var ids = MilitaryIds(player, a.unit_type);
                    var zone = GameDatabase.Zone(a.target_zone);
                    if (ids.Count == 0 || zone == null) return false;
                    Vector3 goal = GridMap.NearestFree(new Vector3(zone.centerX, 0f, zone.centerZ));
                    SelectionController.Send(new GameCommand { Kind = CommandKind.AttackMove, X = goal.x, Z = goal.z }, ids);
                    return true;
                }
                case "RESEARCH":
                {
                    var tech = GameDatabase.Tech(a.tech_id);
                    var bureau = FindIdleBureau(player, tech, researchStarted);
                    if (bureau == null) return false;
                    researchStarted++;
                    player.Send(new GameCommand { Kind = CommandKind.Research, A = bureau.EntityId, B = tech.index });
                    return true;
                }
                case "ACTIVATE_MISSION":
                case "CLAIM_MISSION":
                {
                    var tree = MissionView.TreeOf(player);
                    var m = tree != null ? tree.Get(a.mission_id) : null;
                    if (m == null) return false;
                    player.Send(new GameCommand { Kind = a.action_type == "CLAIM_MISSION" ? CommandKind.ClaimMission : CommandKind.ActivateMission, A = m.index });
                    return true;
                }
                case "TRADE":
                {
                    int res = GameDatabase.ResourceIndex(a.resource);
                    if (res < 0 || (a.direction != "buy" && a.direction != "sell")) return false;
                    player.Send(new GameCommand { Kind = CommandKind.MarketTrade, A = res, B = a.direction == "buy" ? 1 : 2, C = a.count });
                    return true;
                }
                case "START_ROUTE":
                {
                    int res = GameDatabase.ResourceIndex(a.resource);
                    var trade = GameDatabase.Catalog.Trade;
                    var caravan = FindIdleCaravan(player, usedCaravans);
                    var colony = trade != null ? FindColony(fog, a.target_zone, trade.TradableOf(res)) : null;
                    if (res < 0 || caravan == null || colony == null) return false;
                    usedCaravans.Add(caravan.EntityId);
                    SelectionController.Send(new GameCommand { Kind = CommandKind.StartRoute, A = colony.EntityId, B = res, C = a.count }, new[] { caravan.EntityId });
                    return true;
                }
                case "ASSIGN_WORKERS":
                {
                    int type = GameDatabase.ResourceIndex(a.resource);
                    var ids = WorkerIds(player, type, a.count);
                    if (ids.Count == 0) return false;
                    if (GameDatabase.Catalog.Resources[type].IsProduced)
                    {
                        var workplace = FindWorkplace(player, type);                // a farm with a free workplace
                        if (workplace == null) return false;
                        SelectionController.Send(new GameCommand { Kind = CommandKind.Gather, A = workplace.EntityId }, ids);
                        return true;
                    }
                    var node = FindNode(player, fog, type);
                    if (node == null) return false;
                    SelectionController.Send(new GameCommand { Kind = CommandKind.Gather, A = node.EntityId }, ids);
                    return true;
                }
            }
            return false;
        }

        // ---- helpers shared with GameActionValidator ---------------------------------------------
        /// <summary>An own caravan that is idle and empty (not one already used by this plan).</summary>
        public static UnitEntity FindIdleCaravan(PlayerAgent player, HashSet<int> used)
        {
            foreach (var u in World.Units)
                if (u.Alive && u.OwnerIndex == player.PlayerIndex && u.IsCaravan && u.RouteState == RouteStates.None && u.CargoAmount == 0 && u.Proceeds == 0 && !used.Contains(u.EntityId)) return u;
            return null;
        }

        /// <summary>The trade colony in a zone that the player has explored and that buys the good (a colony in the fog is never found this way).</summary>
        public static TradeColony FindColony(FogOfWar fog, string zone, int tradable)
        {
            if (string.IsNullOrEmpty(zone) || !fog.ExploredZones.Contains(zone)) return null;
            foreach (var c in World.Colonies)
            {
                if (c == null || !c.Alive || c.Zone != zone || !fog.IsExplored(c.transform.position)) continue;
                var kind = c.Kind;
                if (kind != null && TradeBook.DemandSlot(kind, tradable) >= 0) return c;
            }
            return null;
        }

        public static BuildingEntity FindProducer(PlayerAgent player, UnitDef unit, int count, Dictionary<int, int> planned)
        {
            if (unit == null) return null;
            BuildingEntity best = null; int bestLoad = int.MaxValue;
            foreach (var b in World.Buildings)
            {
                if (!b.Alive || b.OwnerIndex != player.PlayerIndex || !b.Completed) continue;
                if (System.Array.IndexOf(b.Def.trains, unit.id) < 0) continue;
                int load = b.QueueCount + (planned != null && planned.TryGetValue(b.EntityId, out int n) ? n : 0);
                if (load + count > GameRules.MaxQueue) continue;
                if (load < bestLoad) { bestLoad = load; best = b; }
            }
            return best;
        }

        /// <summary>The n-th idle bureau that can research the technology (n = bureaus already used by this plan).</summary>
        public static BuildingEntity FindIdleBureau(PlayerAgent player, TechDef tech, int skip)
        {
            foreach (var b in World.Buildings)
            {
                if (!b.Alive || b.OwnerIndex != player.PlayerIndex || !b.Completed || b.ResearchTech >= 0) continue;
                if (System.Array.IndexOf(b.Def.researches, tech.id) < 0) continue;
                if (skip-- > 0) continue;
                return b;
            }
            return null;
        }

        /// <summary>True while one of the player's workers is raising a building.</summary>
        public static bool AnyWorkerBuilding(PlayerAgent player)
        {
            foreach (var u in World.Units)
                if (u.Alive && u.OwnerIndex == player.PlayerIndex && u.Def.IsWorker && u.UnitState == UnitState.Building) return true;
            return false;
        }

        /// <summary>At most this many workers raise one building of an approved plan.</summary>
        public const int MaxBuildersPerSite = 3;

        /// <summary>Own workers that are not on a job at all: no resource, not building.</summary>
        public static int IdleWorkerCount(PlayerAgent player)
        {
            int n = 0;
            foreach (var u in World.Units)
                if (u.Alive && u.OwnerIndex == player.PlayerIndex && u.Def.IsWorker && u.UnitState != UnitState.Building && u.AssignedResource < 0) n++;
            return n;
        }

        public static int WorkerCount(PlayerAgent player)
        {
            int n = 0;
            foreach (var u in World.Units)
                if (u.Alive && u.OwnerIndex == player.PlayerIndex && u.Def.IsWorker) n++;
            return n;
        }

        /// <summary>
        /// Up to `count` workers for one building, nearest first, never one in `taken` (already given a building by this plan). Idle workers come before busy ones;
        /// only the first worker may be a busy one (a plan is never allowed to pull several workers off their resources just to build).
        /// </summary>
        public static List<int> FindWorkers(PlayerAgent player, Vector3 near, int count, HashSet<int> taken)
        {
            var idle = new List<(float score, int id)>(); var busy = new List<(float score, int id)>();
            foreach (var u in World.Units)
            {
                if (!u.Alive || u.OwnerIndex != player.PlayerIndex || !u.Def.IsWorker || taken.Contains(u.EntityId)) continue;
                float d = World.FlatDistance(u.transform.position, near);
                bool free = u.UnitState != UnitState.Building && u.AssignedResource < 0;
                (free ? idle : busy).Add((d + (u.UnitState == UnitState.Building ? 100f : 0f), u.EntityId));
            }
            idle.Sort((x, y) => x.score.CompareTo(y.score)); busy.Sort((x, y) => x.score.CompareTo(y.score));
            var ids = new List<int>();
            for (int i = 0; i < idle.Count && ids.Count < count; i++) ids.Add(idle[i].id);
            if (ids.Count == 0 && busy.Count > 0) ids.Add(busy[0].id);
            return ids;
        }

        public static UnitEntity FindWorker(PlayerAgent player, Vector3 near)
        {
            UnitEntity best = null; float bestScore = float.MaxValue;
            foreach (var u in World.Units)
            {
                if (!u.Alive || u.OwnerIndex != player.PlayerIndex || !u.Def.IsWorker) continue;
                float score = World.FlatDistance(u.transform.position, near) + (u.UnitState == UnitState.Idle ? 0f : 25f)
                              + (u.UnitState == UnitState.Building ? 100f : 0f);
                if (score < bestScore) { bestScore = score; best = u; }
            }
            return best;
        }

        public static bool FindBuildSpot(PlayerAgent player, BuildingDef def, string targetZone, out Vector3 spot)
        {
            spot = Vector3.zero;
            if (def == null) return false;
            Vector3? anchor = null; float bestD = float.MaxValue;
            var zone = string.IsNullOrEmpty(targetZone) ? null : GameDatabase.Zone(targetZone);
            Vector3 want = zone != null ? new Vector3(zone.centerX, 0f, zone.centerZ) : Vector3.zero;
            foreach (var b in World.Buildings)
            {
                if (!b.Alive || b.OwnerIndex != player.PlayerIndex) continue;
                // Without a zone: next to the Assembly. With a zone: next to our own presence closest to it.
                float d = zone != null ? World.FlatDistance(b.transform.position, want) : (b.Def.IsHeadquarters && !b.Def.buildable ? 0f : 1000f + World.FlatDistance(b.transform.position, want));
                if (d < bestD) { bestD = d; anchor = b.transform.position; }
            }
            if (zone != null)
                foreach (var u in World.Units)
                {
                    if (!u.Alive || u.OwnerIndex != player.PlayerIndex) continue;
                    float d = World.FlatDistance(u.transform.position, want);
                    if (d < bestD) { bestD = d; anchor = u.transform.position; }
                }
            if (!anchor.HasValue) return false;
            if (!GridMap.FindBuildSpot(anchor.Value, def.size, out spot)) return false;
            if (zone != null && GameDatabase.ZoneAt(spot).id != zone.id) return false;
            // The host will only accept a location this player can see.
            return World.IsVisibleTo(player.PlayerIndex, spot);
        }

        public static List<int> MilitaryIds(PlayerAgent player, string unitType)
        {
            var ids = new List<int>();
            foreach (var u in World.Units)
            {
                if (!u.Alive || u.OwnerIndex != player.PlayerIndex || u.Def.IsWorker || u.Def.IsCaravan) continue;
                if (!string.IsNullOrEmpty(unitType) && u.Def.id != unitType) continue;
                ids.Add(u.EntityId);
            }
            return ids;
        }

        /// <summary>Up to `count` workers to reassign: idle ones first, never ones already on that resource or building.</summary>
        public static List<int> WorkerIds(PlayerAgent player, int resource, int count)
        {
            var idle = new List<int>(); var busy = new List<int>();
            foreach (var u in World.Units)
            {
                if (!u.Alive || u.OwnerIndex != player.PlayerIndex || !u.Def.IsWorker) continue;
                if (u.UnitState == UnitState.Building || u.AssignedResource == resource) continue;
                if (u.AssignedResource < 0) idle.Add(u.EntityId); else busy.Add(u.EntityId);
            }
            idle.AddRange(busy);
            if (idle.Count > count) idle.RemoveRange(count, idle.Count - count);
            return idle;
        }

        /// <summary>A finished building of the player that produces `resource` with workers and still has a free workplace (a farm for grain).</summary>
        public static BuildingEntity FindWorkplace(PlayerAgent player, int resource)
        {
            foreach (var b in World.Buildings)
            {
                if (!b.Alive || b.OwnerIndex != player.PlayerIndex || !b.Completed || b.WorkerResource != resource) continue;
                if (b.AssignedWorkers() < b.WorkerSlots) return b;
            }
            return null;
        }

        public static ResourceNode FindNode(PlayerAgent player, FogOfWar fog, int resource)
        {
            Vector3 home = Vector3.zero;
            foreach (var b in World.Buildings)
                if (b.Alive && b.OwnerIndex == player.PlayerIndex && b.Def.isDropOff) { home = b.transform.position; break; }
            ResourceNode best = null; float bestD = float.MaxValue;
            foreach (var n in World.Nodes)
            {
                if (!n.Alive || n.Resource != resource || !fog.CanSee(n)) continue;
                float d = World.FlatDistance(home, n.transform.position);
                if (d < bestD) { bestD = d; best = n; }
            }
            return best;
        }
    }
}
