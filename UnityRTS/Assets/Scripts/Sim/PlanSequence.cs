using Zvezda.AI;
using System.Collections.Generic;

namespace Zvezda
{
    /// <summary>
    /// A rules world that also counts the buildings which EARLIER actions of the same plan will put up. With it the rules (Rules.CheckTrain,
    /// CheckBuild, CheckResearch) accept an action that needs such a building: the plan is read in order, the way a player would play it.
    /// </summary>
    public sealed class PlannedWorld : IRulesWorld
    {
        readonly IRulesWorld inner;
        /// <summary>Ids of the buildings an earlier action of the plan builds.</summary>
        public readonly HashSet<string> Planned = new HashSet<string>();

        public PlannedWorld(IRulesWorld inner) { this.inner = inner; }

        public bool HasCompletedBuilding(int owner, string buildingId) => inner.HasCompletedBuilding(owner, buildingId) || Planned.Contains(buildingId);
        public bool HasTech(int owner, int techIndex) => inner.HasTech(owner, techIndex);
        public bool IsResearching(int owner, int techIndex) => inner.IsResearching(owner, techIndex);
        public string FactionOf(int owner) => inner.FactionOf(owner);
        public float MissionEffect(int owner, string effectType, string unitId, string armorClass) => inner.MissionEffect(owner, effectType, unitId, armorClass);
    }

    /// <summary>
    /// Plans in two steps ("build a Kolkhoz, then put the workers on grain"). An action may count on a building that an earlier action of the
    /// same plan builds; it is then legal NOW and is carried out when that building is finished (it WAITS for it). Pure C#, mirrors
    /// ai/common/rules.py (`waits_for`).
    /// </summary>
    public static class PlanSequence
    {
        /// <summary>
        /// The id of the building this action has to wait for, or null when it needs nothing that is still to be built: what it needs is already
        /// finished (`live`), or no earlier action of the plan builds it (then the normal rules refuse it).
        /// </summary>
        public static string WaitsFor(GameCatalog catalog, IRulesWorld live, int owner, ISet<string> planned, AiAction a)
        {
            if (a == null || planned == null || planned.Count == 0) return null;
            switch (a.action_type)
            {
                case "TRAIN_UNIT": return Missing(live, owner, planned, catalog.Unit(a.unit_type)?.trainedAt);
                case "RESEARCH": return Missing(live, owner, planned, catalog.Tech(a.tech_id)?.researchedAt);
                case "BUILD": return Missing(live, owner, planned, catalog.Building(a.building_type)?.requiresBuilding);
                case "ASSIGN_WORKERS":
                {
                    int res = catalog.ResourceIndex(a.resource);
                    if (res < 0 || !catalog.Resources[res].IsProduced) return null;
                    string faction = live.FactionOf(owner);
                    string coming = null;
                    foreach (var b in catalog.ProducersOf(res))
                    {
                        if (!Rules.IsAvailable(b.faction, faction)) continue;
                        if (live.HasCompletedBuilding(owner, b.id)) return null;           // one stands already: nothing to wait for
                        if (coming == null && planned.Contains(b.id)) coming = b.id;
                    }
                    return coming;
                }
            }
            return null;
        }

        /// <summary>
        /// How many builders each BUILD of a plan gets. One worker can build one thing at a time (a new order replaces the old one), so the idle workers are
        /// shared out over the plan's buildings, the earlier buildings first (the first one is usually what the later steps wait for); every building gets at least one
        /// and none more than `maxPerBuilding`.
        /// </summary>
        public static int[] BuilderShares(int idleWorkers, int buildActions, int maxPerBuilding)
        {
            var shares = new int[buildActions < 0 ? 0 : buildActions];
            if (shares.Length == 0) return shares;
            int each = idleWorkers / shares.Length, extra = idleWorkers % shares.Length;
            for (int i = 0; i < shares.Length; i++)
            {
                int n = each + (i < extra ? 1 : 0);
                shares[i] = n < 1 ? 1 : n > maxPerBuilding ? maxPerBuilding : n;
            }
            return shares;
        }

        /// <summary>
        /// The second step "assign N workers" runs when its building is finished, but the workers may still be busy raising the plan's other buildings. This says
        /// what to do right now: the number to assign (all N when enough are free), 0 = wait for the builders to finish, -1 = nobody is free and nobody will be.
        /// </summary>
        public static int AssignNow(int wanted, int free, bool buildersStillWorking)
        {
            if (free >= wanted) return wanted;
            if (buildersStillWorking) return 0;
            return free > 0 ? free : -1;
        }

        static string Missing(IRulesWorld live, int owner, ISet<string> planned, string building)
            => !string.IsNullOrEmpty(building) && !live.HasCompletedBuilding(owner, building) && planned.Contains(building) ? building : null;
    }
}
