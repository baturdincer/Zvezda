using System.Collections.Generic;
using Fusion;
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// HOST-ONLY authority for gameplay commands. Every command - whether it came from a mouse click
    /// or from an approved AI directive - is validated here against the true game state before it
    /// changes anything: ownership, prerequisites, resources, population, target visibility.
    /// Returns null on success or a rejection reason.
    /// </summary>
    public static class CommandProcessor
    {
        public static string Execute(NetworkRunner runner, PlayerAgent player, GameCommand cmd)
        {
            if (!World.IsPlaying) return "Match is not running";
            if (player.Defeated != 0) return "Player is defeated";

            switch (cmd.Kind)
            {
                case CommandKind.Move:
                case CommandKind.AttackMove:
                {
                    var units = OwnedUnits(player, cmd.Ids);
                    if (units.Count == 0) return "No valid units";
                    Vector3 target = GridMap.Clamp(new Vector3(cmd.X, 0f, cmd.Z));
                    int columns = Mathf.CeilToInt(Mathf.Sqrt(units.Count + cmd.C));
                    for (int i = 0; i < units.Count; i++)
                    {
                        Vector3 slot = target + FormationOffset(i + cmd.C, Mathf.Max(columns, 1));
                        if (units[i].IsCaravan && units[i].RouteState != RouteStates.None) units[i].Recall();      // a loaded caravan goes home instead
                        else if (cmd.Kind == CommandKind.Move) units[i].OrderMove(slot); else units[i].OrderAttackMove(slot);
                    }
                    return null;
                }
                case CommandKind.Attack:
                {
                    var units = OwnedUnits(player, cmd.Ids);
                    if (units.Count == 0) return "No valid units";
                    var target = World.Get(cmd.A);
                    if (target == null || target is ResourceNode) return "Invalid target";
                    if (target.OwnerIndex == player.PlayerIndex) return "Cannot attack own forces";
                    // Fog of war is enforced by the authority too: an id alone is not enough to attack.
                    if (!World.IsVisibleTo(player.PlayerIndex, target.transform.position)) return "Target is not visible";
                    foreach (var u in units) u.OrderAttack(target.EntityId);
                    return null;
                }
                case CommandKind.Gather:
                {
                    var units = OwnedUnits(player, cmd.Ids);
                    units.RemoveAll(u => !u.Def.IsWorker);
                    if (units.Count == 0) return "No Trudovik selected";
                    var target = World.Get(cmd.A);
                    if (target is BuildingEntity workplace)
                    {
                        // a farm (or any building that produces with workers): fill its free workplaces
                        if (workplace.OwnerIndex != player.PlayerIndex || !workplace.Completed) return "Not a finished building of yours";
                        if (workplace.WorkerResource < 0) return "Nobody can work at this building";
                        int free = workplace.WorkerSlots - workplace.AssignedWorkers();
                        if (free <= 0) return "This building has no free workplace";
                        for (int i = 0; i < units.Count && i < free; i++) units[i].OrderWork(workplace.EntityId);
                        return null;
                    }
                    var node = target as ResourceNode;
                    if (node == null) return "Resource deposit not found";
                    if (!GameDatabase.Catalog.IsWorkable(node.Resource)) return "Workers cannot gather that";
                    foreach (var u in units) u.OrderGather(node.EntityId);
                    return null;
                }
                case CommandKind.Build:
                {
                    var workers = OwnedUnits(player, cmd.Ids);
                    workers.RemoveAll(u => !u.Def.IsWorker);
                    if (workers.Count == 0) return "No Trudovik available to build";
                    var def = GameDatabase.BuildingAt(cmd.A);
                    string error = GameRules.CheckBuild(player, GameRules.BudgetOf(player), def);
                    if (error != null) return error;
                    Vector3 pos = GridMap.ToWorldSnap(new Vector3(cmd.X, 0f, cmd.Z));
                    if (!GridMap.IsAreaFree(pos, def.size)) return "Location is blocked";
                    if (!World.IsVisibleTo(player.PlayerIndex, pos)) return "Location is not visible";
                    player.Spend(def.CostSet);
                    var site = WorldSpawner.SpawnBuilding(runner, def, player.PlayerIndex, pos, false);
                    foreach (var w in workers) w.OrderBuild(site.EntityId);
                    return null;
                }
                case CommandKind.AssistBuild:
                {
                    var workers = OwnedUnits(player, cmd.Ids);
                    workers.RemoveAll(u => !u.Def.IsWorker);
                    if (workers.Count == 0) return "No Trudovik selected";
                    var site = World.Get(cmd.A) as BuildingEntity;
                    if (site == null || site.OwnerIndex != player.PlayerIndex) return "Not your construction site";
                    if (site.Completed) return "Building is already finished";
                    foreach (var w in workers) w.OrderBuild(site.EntityId);
                    return null;
                }
                case CommandKind.Train:
                {
                    var building = World.Get(cmd.A) as BuildingEntity;
                    if (building == null || building.OwnerIndex != player.PlayerIndex) return "Not your building";
                    if (!building.Completed) return "Building is under construction";
                    var unit = GameDatabase.UnitAt(cmd.B);
                    if (unit == null || System.Array.IndexOf(building.Def.trains, unit.id) < 0) return "This building cannot train that unit";
                    int count = cmd.C;
                    string error = GameRules.CheckTrain(player, GameRules.BudgetOf(player), unit, count);
                    if (error != null) return error;
                    if (building.QueueCount + count > GameRules.MaxQueue) return "Production queue is full";
                    player.Spend(unit.CostSet.Times(count));
                    player.Pop += unit.population * count;   // reserve now; MatchState recomputes every tick
                    for (int i = 0; i < count; i++) building.Enqueue(unit.index);
                    return null;
                }
                case CommandKind.Research:
                {
                    var building = World.Get(cmd.A) as BuildingEntity;
                    if (building == null || building.OwnerIndex != player.PlayerIndex) return "Not your building";
                    if (!building.Completed) return "Building is under construction";
                    if (building.ResearchTech >= 0) return "This bureau is already researching";
                    var tech = GameDatabase.TechAt(cmd.B);
                    if (tech == null || System.Array.IndexOf(building.Def.researches, tech.id) < 0) return "This building cannot research that";
                    string error = GameRules.CheckResearch(player, GameRules.BudgetOf(player), tech);
                    if (error != null) return error;
                    player.Spend(tech.CostSet);
                    building.StartResearch(tech.index);
                    return null;
                }
                case CommandKind.Stop:
                {
                    foreach (var u in OwnedUnits(player, cmd.Ids)) { if (u.IsCaravan) u.Recall(); else u.OrderStop(); }
                    return null;
                }
                case CommandKind.Repair:
                case CommandKind.Heal:
                case CommandKind.Capture:
                {
                    string kind = cmd.Kind == CommandKind.Repair ? AbilityKinds.Repair : cmd.Kind == CommandKind.Heal ? AbilityKinds.Heal : AbilityKinds.Capture;
                    var target = World.Get(cmd.A);
                    var info = SupportAdapter.Of(target);
                    // Fog of war again: you cannot order your units at an enemy building you cannot see.
                    if (target != null && target.OwnerIndex != player.PlayerIndex && !World.IsVisibleTo(player.PlayerIndex, target.transform.position))
                        return "Target is not visible";
                    var able = new List<UnitEntity>();
                    string firstError = null;
                    foreach (var u in OwnedUnits(player, cmd.Ids))
                    {
                        string why = kind == AbilityKinds.Repair ? SupportRules.CheckRepair(u.Def, player.PlayerIndex, info)
                                   : kind == AbilityKinds.Heal ? SupportRules.CheckHeal(u.Def, player.PlayerIndex, info)
                                   : SupportRules.CheckCapture(u.Def, player.PlayerIndex, info);
                        if (why == null) able.Add(u); else if (firstError == null) firstError = why;
                    }
                    if (able.Count == 0) return firstError ?? "No valid units";
                    foreach (var u in able) u.OrderSupport(kind, target.EntityId);
                    return null;
                }
                case CommandKind.Tribute:
                {
                    var village = World.Get(cmd.A) as Village;
                    if (village == null) return "Invalid village";
                    if (!World.IsVisibleTo(player.PlayerIndex, village.transform.position)) return "Village is not visible";
                    var def = Village.Def;
                    bool near = false;
                    foreach (var u in OwnedUnits(player, cmd.Ids))
                        if (World.FlatDistance(u.transform.position, village.transform.position) <= def.tributeRange + village.Radius) { near = true; break; }
                    bool ownersUnitNear = false;
                    if (village.OwnerIndex >= 0)
                        foreach (var u in World.Units)
                            if (u.Alive && u.OwnerIndex == village.OwnerIndex && World.FlatDistance(u.transform.position, village.transform.position) <= def.holdRange + village.Radius) { ownersUnitNear = true; break; }
                    var cost = VillageRules.TributeCost(def, GameDatabase.Catalog);
                    string error = VillageRules.CheckTribute(player.PlayerIndex, village.OwnerIndex, near, ownersUnitNear, cost, GameRules.BudgetOf(player));
                    if (error != null) return error;
                    player.Spend(cost);
                    village.SetOwner(player.PlayerIndex);
                    MissionSystem.VillageCaptured(player.PlayerIndex);
                    return null;
                }
                case CommandKind.MarketTrade:
                {
                    if (World.Market == null) return "Trading is not available";
                    if (cmd.B != 1 && cmd.B != 2) return "Choose buy or sell";
                    return World.Market.HostTrade(player, cmd.A, cmd.B == 1, cmd.C);
                }
                case CommandKind.StartRoute:
                {
                    var colony = World.Get(cmd.A) as TradeColony;
                    if (colony == null) return "Invalid trade colony";
                    if (World.Market == null || World.Market.Sim == null) return "Trading is not available";
                    var caravans = OwnedUnits(player, cmd.Ids);
                    caravans.RemoveAll(u => !u.IsCaravan);
                    if (caravans.Count == 0) return "No trade caravan selected";
                    caravans.RemoveAll(u => u.RouteState != RouteStates.None || u.CargoAmount > 0 || u.Proceeds > 0);
                    if (caravans.Count == 0) return "The caravan is already on a trip";
                    var catalog = GameDatabase.Catalog;
                    var budget = GameRules.BudgetOf(player);
                    int started = 0; string firstError = null;
                    foreach (var caravan in caravans)
                    {
                        var home = UnitEntity.FindHomeFor(caravan, colony.transform.position);
                        if (home == null) { firstError = firstError ?? "No depot to start from"; continue; }
                        float distance = World.FlatDistance(home.transform.position, colony.transform.position);
                        string error = TradeRules.CheckStartRoute(catalog, World.Market.Sim, player.FactionIndex, caravan.Def.index, colony.DiscoveredBy(player.PlayerIndex), budget,
                                                                  colony.KindIndex, cmd.B, cmd.C, 1);
                        if (error != null) { firstError = firstError ?? error; continue; }      // this caravan cannot (too close from its depot, ...): the others may
                        int units = cmd.C * catalog.Trade.LotSize;
                        budget.stock[cmd.B] -= units;
                        player.AddResource(cmd.B, -units);
                        caravan.OrderRoute(colony, cmd.B, cmd.C, cmd.X > 0.5f, home, distance);
                        started++;
                    }
                    return started > 0 ? null : (firstError ?? "No caravan could start");
                }
                case CommandKind.ActivateMission: return MissionSystem.Activate(player, cmd.A);
                case CommandKind.ClaimMission: return MissionSystem.Claim(player, cmd.A);
                case CommandKind.Demolish:
                {
                    var building = World.Get(cmd.A) as BuildingEntity;
                    string error = SupportRules.CheckDemolish(player.PlayerIndex, SupportAdapter.Of(building));
                    if (error != null) return error;
                    // the price comes back (less than it cost), and so does whatever was still waiting in the queue or research
                    var refund = SupportRules.DemolishRefundFor(building.Def.CostSet, building.Completed);
                    for (int i = 0; i < building.QueueCount; i++) refund.Add(GameDatabase.UnitAt(building.QueueAt(i)).CostSet);
                    if (building.ResearchTech >= 0) refund.Add(GameDatabase.TechAt(building.ResearchTech).CostSet);
                    for (int r = 0; r < refund.Count; r++) if (refund[r] > 0) player.AddResource(r, refund[r]);
                    building.Kill();
                    return null;
                }
            }
            return "Unknown command";
        }

        /// <summary>Ownership filter: ids that are not living units of this player are dropped.</summary>
        static List<UnitEntity> OwnedUnits(PlayerAgent player, int[] ids)
        {
            var list = new List<UnitEntity>();
            if (ids == null) return list;
            foreach (int id in ids)
            {
                var u = World.Get(id) as UnitEntity;
                if (u != null && u.OwnerIndex == player.PlayerIndex && !list.Contains(u)) list.Add(u);
            }
            return list;
        }

        static Vector3 FormationOffset(int index, int columns)
        {
            const float spacing = 1.4f;
            int row = index / columns, col = index % columns;
            return new Vector3((col - (columns - 1) * 0.5f) * spacing, 0f, -row * spacing);
        }
    }
}
