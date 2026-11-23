using System.Collections.Generic;

namespace Zvezda.Bot
{
    /// <summary>Housing before the population cap is reached; then the structure steps of the personality, in order, by category.</summary>
    public static class BuildManager
    {
        public static void Run(BotContext c)
        {
            if (c.Capital == null || c.Workers.Count == 0) return;
            int incomplete = 0, incompleteHousing = 0;
            foreach (var b in c.V.OwnBuildings)
            {
                if (b.Completed) continue;
                incomplete++;
                if (c.C.BuildingAt(b.Type)?.category == "housing") incompleteHousing++;
            }

            if (c.Budget.popFree <= c.P.housingPopMargin && c.V.PopCap < c.C.Map.maxPopulation && incompleteHousing == 0)
                if (TryBuild(c, "housing")) incomplete++;

            // Hold back the currency that the structure steps still to come will cost, so that units and research cannot spend it first.
            c.Memory.ReservedTrade = null;
            if (c.P.structures != null)
                foreach (var step in c.P.structures)
                {
                    if (Count(c, step.category) >= step.count) continue;
                    var held = TradeOnlyCost(c, step.category);
                    if (held == null) continue;
                    if (c.Memory.ReservedTrade == null) c.Memory.ReservedTrade = held; else c.Memory.ReservedTrade.Add(held);
                }
            if (c.P.structures == null || incomplete >= c.P.maxConcurrentBuilds) return;
            foreach (var step in c.P.structures)
            {
                if (Count(c, step.category) >= step.count) continue;
                if (c.Workers.Count < step.minWorkers) return;               // steps are taken in order: wait for this one
                TryBuild(c, step.category);
                return;
            }
        }

        /// <summary>The currency part of the price of the building the next step of this category will build (an unowned type first, else the cheapest).</summary>
        static ResourceSet TradeOnlyCost(BotContext c, string category)
        {
            string bloc = c.V.FactionOf(c.V.Me);
            BuildingDef pick = null; bool pickOwned = true; float pickCost = float.MaxValue;
            foreach (var def in c.C.Buildings)
            {
                if (def.category != category || !def.buildable || !Rules.IsAvailable(def.faction, bloc)) continue;
                bool owned = false;
                foreach (var b in c.V.OwnBuildings) if (b.Type == def.index) { owned = true; break; }
                float cost = BotContext.Sum(def.CostSet);
                if (pick == null || (pickOwned && !owned) || (owned == pickOwned && cost < pickCost)) { pick = def; pickOwned = owned; pickCost = cost; }
            }
            if (pick == null) return null;
            var held = c.C.NewResourceSet();
            bool any = false;
            for (int r = 0; r < held.Count; r++)
                if (c.C.Resources[r].IsTradeOnly && pick.CostSet[r] > 0) { held[r] = pick.CostSet[r]; any = true; }
            return any ? held : null;
        }

        static int Count(BotContext c, string category)
        {
            int n = 0;
            foreach (var b in c.V.OwnBuildings) if (c.C.BuildingAt(b.Type)?.category == category) n++;
            return n;
        }

        /// <summary>Builds the cheapest building of a category that the rules allow right now. False when none can be started.</summary>
        public static bool TryBuild(BotContext c, string category)
        {
            // The cheapest building of the category that the rules allow - but a type the bot does not own yet comes first, so "two
            // production buildings" means an infantry building AND a vehicle building, never two of the cheaper one. When that new
            // type is only too expensive right now the bot waits for the money instead of building a duplicate.
            BuildingDef pick = null; float pickCost = float.MaxValue; bool pickOwned = true, pickAffordable = false;
            foreach (var def in c.C.Buildings)
            {
                if (def.category != category) continue;
                string why = Rules.CheckBuild(c.C, c.V, c.V.Me, c.Budget, def);
                if (why != null && why != "Insufficient resources") continue;          // not allowed at all (prerequisite, other bloc)
                bool affordable = why == null;
                bool owned = false;
                foreach (var b in c.V.OwnBuildings) if (b.Type == def.index) { owned = true; break; }
                float cost = BotContext.Sum(def.CostSet);
                bool better = pick == null || (pickOwned && !owned) || (owned == pickOwned && (owned ? (affordable && !pickAffordable) || (affordable == pickAffordable && cost < pickCost) : cost < pickCost));
                if (better) { pick = def; pickCost = cost; pickOwned = owned; pickAffordable = affordable; }
            }
            if (pick != null && !pickAffordable) return false;
            if (pick == null) return false;

            float ax = c.HomeX, az = c.HomeZ;
            float dx = -ax, dz = -az, len = (float)System.Math.Sqrt(dx * dx + dz * dz);
            if (len > 1f) { ax += dx / len * 7f; az += dz / len * 7f; }       // build between the base and the middle of the map
            ax += 7f * c.BuildsThisRound;                                     // two buildings in one round must not pick the same spot
            if (!c.V.FindBuildSpot(pick, ax, az, out float x, out float z)) return false;

            var worker = ChooseBuilder(c, x, z);
            if (worker == null) return false;
            if (!c.Emit(new GameCommand { Kind = CommandKind.Build, A = pick.index, X = x, Z = z, Ids = new[] { worker.Id } })) return false;
            c.Claimed.Add(worker.Id);
            c.Budget.Spend(pick.CostSet);
            c.BuildsThisRound++;
            return true;
        }

        static BotUnit ChooseBuilder(BotContext c, float x, float z)
        {
            BotUnit best = null; float bestScore = float.MaxValue;
            foreach (var w in c.Workers)
            {
                if (c.Claimed.Contains(w.Id) || w.State == (int)UnitState.Building) continue;
                float score = BotMath.Dist(w.X, w.Z, x, z) + (w.State == (int)UnitState.Idle ? 0f : 20f) + (w.Carry > 0 ? 30f : 0f);
                if (score < bestScore || (score == bestScore && best != null && w.Id < best.Id)) { bestScore = score; best = w; }
            }
            return best;
        }
    }
}
