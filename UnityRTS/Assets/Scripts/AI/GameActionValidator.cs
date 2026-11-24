using System.Collections.Generic;
using UnityEngine;

namespace Zvezda.AI
{
    /// <summary>
    /// Deterministic gameplay validation of AI actions against the CURRENT state, run immediately
    /// before execution - i.e. after the player pressed APPROVE. A plan that was sensible when the
    /// model wrote it can be impossible a few seconds later (resources spent, building destroyed).
    ///
    /// One validator instance checks one plan: costs and population accumulate across its actions.
    /// It uses the same GameRules as the host's CommandProcessor, which validates once more.
    /// </summary>
    public class GameActionValidator
    {
        readonly PlayerAgent player;
        readonly FogOfWar fog;
        readonly Budget budget;
        readonly HashSet<int> plannedResearch = new HashSet<int>();
        readonly Dictionary<int, int> plannedQueue = new Dictionary<int, int>();
        readonly HashSet<int> plannedCaravans = new HashSet<int>();
        MissionState plannedMissions;
        MissionEngine missionEngine;

        public GameActionValidator(PlayerAgent player, FogOfWar fog)
        {
            this.player = player;
            this.fog = fog;
            budget = GameRules.BudgetOf(player);
        }

        public ValidationResult Validate(AiAction action)
        {
            if (player == null || !World.IsPlaying) return ValidationResult.Fail("Match is not running");
            if (action == null || System.Array.IndexOf(ActionPlanSchema.ActionTypes, action.action_type) < 0)
                return ValidationResult.Fail("Unknown action type");

            switch (action.action_type)
            {
                case "TRAIN_UNIT":
                {
                    var unit = GameDatabase.Unit(action.unit_type);
                    string error = GameRules.CheckTrain(player, budget, unit, action.count);
                    if (error != null) return ValidationResult.Fail(error);
                    var producer = AiPlanExecutor.FindProducer(player, unit, action.count, plannedQueue);
                    if (producer == null) return ValidationResult.Fail("Production queue is full");
                    plannedQueue[producer.EntityId] = Planned(producer.EntityId) + action.count;
                    budget.Spend(unit.CostSet.Times(action.count));
                    budget.popFree -= unit.population * action.count;
                    return ValidationResult.Pass();
                }
                case "BUILD":
                {
                    var def = GameDatabase.Building(action.building_type);
                    string error = GameRules.CheckBuild(player, budget, def);
                    if (error != null) return ValidationResult.Fail(error);
                    if (AiPlanExecutor.FindWorker(player, Vector3.zero) == null) return ValidationResult.Fail("No Trudovik available to build");
                    if (!string.IsNullOrEmpty(action.target_zone) && !fog.ExploredZones.Contains(action.target_zone))
                        return ValidationResult.Fail("Target zone has not been explored");
                    if (!AiPlanExecutor.FindBuildSpot(player, def, action.target_zone, out _))
                        return ValidationResult.Fail("No visible free location to build");
                    budget.Spend(def.CostSet);
                    return ValidationResult.Pass();
                }
                case "MOVE_GROUP":
                {
                    if (GameDatabase.Zone(action.target_zone) == null) return ValidationResult.Fail("Unknown target zone");
                    if (AiPlanExecutor.MilitaryIds(player, action.unit_type).Count == 0) return ValidationResult.Fail("No matching units to move");
                    return ValidationResult.Pass();
                }
                case "RESEARCH":
                {
                    var tech = GameDatabase.Tech(action.tech_id);
                    string error = GameRules.CheckResearch(player, budget, tech);
                    if (error != null) return ValidationResult.Fail(error);
                    if (plannedResearch.Contains(tech.index)) return ValidationResult.Fail("Technology already being researched");
                    if (AiPlanExecutor.FindIdleBureau(player, tech, plannedResearch.Count) == null) return ValidationResult.Fail("No free building to research it");
                    plannedResearch.Add(tech.index);
                    budget.Spend(tech.CostSet);
                    return ValidationResult.Pass();
                }
                case "ACTIVATE_MISSION":
                case "CLAIM_MISSION": return ValidateMission(action);
                case "TRADE": return ValidateTrade(action);
                case "START_ROUTE": return ValidateRoute(action);
                case "ASSIGN_WORKERS":
                {
                    int res = GameDatabase.ResourceIndex(action.resource);
                    if (res < 0) return ValidationResult.Fail("Unknown resource");
                    if (!GameDatabase.Catalog.IsWorkable(res)) return ValidationResult.Fail("Workers cannot work on " + action.resource);
                    if (action.count < 1 || action.count > GameRules.MaxTrainCount) return ValidationResult.Fail("Invalid count");
                    if (AiPlanExecutor.WorkerIds(player, res, action.count).Count < action.count) return ValidationResult.Fail("Not enough Trudoviks");
                    if (GameDatabase.Catalog.Resources[res].IsProduced)
                    {
                        if (AiPlanExecutor.FindWorkplace(player, res) == null) return ValidationResult.Fail("No finished " + string.Join(" or ", GameDatabase.Catalog.ProducersOf(res).ConvertAll(b => b.name)) + " with a free workplace produces " + action.resource);
                    }
                    else if (AiPlanExecutor.FindNode(player, fog, res) == null) return ValidationResult.Fail("No known " + action.resource + " deposit");
                    return ValidationResult.Pass();
                }
            }
            return ValidationResult.Fail("Unknown action type");
        }

        ValidationResult ValidateMission(AiAction action)
        {
            var tree = MissionView.TreeOf(player);
            if (tree == null) return ValidationResult.Fail("Your bloc has no mission tree");
            var m = tree.Get(action.mission_id);          // only the player's OWN tree: another bloc's mission is simply unknown
            if (m == null) return ValidationResult.Fail("Unknown mission");
            if (plannedMissions == null) { plannedMissions = MissionView.StateOf(player, tree); missionEngine = new MissionEngine(tree); }
            bool ready = GameRules.HasCompletedBuilding(player.PlayerIndex, tree.Def.centerBuilding);
            if (action.action_type == "CLAIM_MISSION")
            {
                string why = missionEngine.CheckClaim(plannedMissions, m.index, ready);
                if (why != null) return ValidationResult.Fail(why);
                missionEngine.Claim(plannedMissions, m.index);          // the next missions open for a later action of this plan
                return ValidationResult.Pass();
            }
            string error = missionEngine.CheckActivate(plannedMissions, m.index, ready);
            if (error != null) return ValidationResult.Fail(error);
            missionEngine.Activate(plannedMissions, m.index, World.Match != null ? World.Match.GameTime : 0f);
            return ValidationResult.Pass();
        }

        ValidationResult ValidateTrade(AiAction action)
        {
            var catalog = GameDatabase.Catalog;
            if (World.Market == null || World.Market.Sim == null) return ValidationResult.Fail("Trading is not available");
            int res = GameDatabase.ResourceIndex(action.resource);
            bool buy = action.direction == "buy";
            if (action.direction != "buy" && action.direction != "sell") return ValidationResult.Fail("Choose buy or sell");
            string error = TradeRules.CheckMarketTrade(catalog, World.Market.Sim, player.FactionIndex, player.PlayerIndex, MarketState.HasMarketBuilding(player), budget, res, buy, action.count, out var quote);
            if (error != null) return ValidationResult.Fail(error);
            int currency = TradeRules.CurrencyIndex(catalog);
            if (buy) { budget.stock[currency] -= quote.Total; budget.stock[res] += quote.Units; }
            else { budget.stock[res] -= quote.Units; budget.stock[currency] += quote.Total; }
            return ValidationResult.Pass();
        }

        ValidationResult ValidateRoute(AiAction action)
        {
            var catalog = GameDatabase.Catalog;
            if (World.Market == null || World.Market.Sim == null) return ValidationResult.Fail("Trading is not available");
            var caravan = AiPlanExecutor.FindIdleCaravan(player, plannedCaravans);
            if (caravan == null) return ValidationResult.Fail("No idle trade caravan");
            int res = GameDatabase.ResourceIndex(action.resource);
            var colony = AiPlanExecutor.FindColony(fog, action.target_zone, catalog.Trade != null ? catalog.Trade.TradableOf(res) : -1);
            if (colony == null) return ValidationResult.Fail("No trade colony found in that zone that buys " + action.resource);
            var home = UnitEntity.FindHomeFor(caravan, colony.transform.position);
            if (home == null) return ValidationResult.Fail("No depot to start from");
            float distance = World.FlatDistance(home.transform.position, colony.transform.position);
            string error = TradeRules.CheckStartRoute(catalog, World.Market.Sim, player.FactionIndex, caravan.Def.index, colony.DiscoveredBy(player.PlayerIndex), budget, colony.KindIndex, res, action.count, distance);
            if (error != null) return ValidationResult.Fail(error);
            budget.stock[res] -= action.count * catalog.Trade.LotSize;
            plannedCaravans.Add(caravan.EntityId);
            return ValidationResult.Pass();
        }

        int Planned(int buildingId) => plannedQueue.TryGetValue(buildingId, out int n) ? n : 0;
    }
}
