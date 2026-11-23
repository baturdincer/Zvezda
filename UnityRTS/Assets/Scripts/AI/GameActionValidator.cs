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

        int Planned(int buildingId) => plannedQueue.TryGetValue(buildingId, out int n) ? n : 0;
    }
}
