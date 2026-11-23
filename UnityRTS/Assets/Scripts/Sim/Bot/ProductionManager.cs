using System.Collections.Generic;

namespace Zvezda.Bot
{
    /// <summary>
    /// Fills the production queues: workers up to the cap, a scout or two, then an army that follows the personality's role
    /// shares - or, when enemy units have been seen, the unit with the biggest damage bonus against their armour class.
    /// Every order is checked with Rules.CheckTrain against the budget left in this round, so it is legal when it is sent.
    /// </summary>
    public static class ProductionManager
    {
        public static void Run(BotContext c)
        {
            var roleCount = new Dictionary<string, int>();
            int workersTotal = 0, scoutsTotal = 0, militaryTotal = 0;
            void Count(UnitDef def)
            {
                if (def == null) return;
                if (def.IsWorker) workersTotal++;
                else if (def.role == "scout") scoutsTotal++;
                else if (def.IsCaravan) { }                       // trade caravans are not army: TradeManager orders them
                else { militaryTotal++; roleCount.TryGetValue(def.role, out int n); roleCount[def.role] = n + 1; }
            }
            foreach (var u in c.V.OwnUnits) Count(c.C.UnitAt(u.Type));
            foreach (var b in c.V.OwnBuildings) foreach (int t in b.Queue) Count(c.C.UnitAt(t));

            foreach (var b in c.V.OwnBuildings)
            {
                var def = c.C.BuildingAt(b.Type);
                if (def == null || !b.Completed || def.trains == null || def.trains.Length == 0) continue;
                if (b.QueueCount + c.Planned(b.Id) >= c.P.maxQueuePerBuilding || b.QueueCount + c.Planned(b.Id) >= GameLimits.MaxQueue) continue;

                var trainable = new List<UnitDef>();
                foreach (var id in def.trains)
                {
                    var u = c.C.Unit(id);
                    if (u != null && Rules.HasTech(c.C, c.V, c.V.Me, u.requiresTech)) trainable.Add(u);
                }
                var pick = Choose(c, trainable, workersTotal, scoutsTotal, militaryTotal, roleCount);
                if (pick == null) continue;
                if (Rules.CheckTrain(c.C, c.V, c.V.Me, c.Budget, pick, 1) != null) continue;
                if (!c.Emit(new GameCommand { Kind = CommandKind.Train, A = b.Id, B = pick.index, C = 1 })) return;
                c.Budget.Spend(pick.CostSet);
                c.Budget.popFree -= pick.population;
                c.PlannedQueue[b.Id] = c.Planned(b.Id) + 1;
                Count(pick);
            }
        }

        static UnitDef Choose(BotContext c, List<UnitDef> trainable, int workers, int scouts, int military, Dictionary<string, int> roleCount)
        {
            if (trainable.Count == 0) return null;
            if (workers < c.P.workerCap)
            {
                var w = Cheapest(trainable, u => u.IsWorker);
                if (w != null) return w;
            }
            if (workers < System.Math.Min(8, c.P.workerCap)) return null;       // economy first
            if (scouts < c.P.scoutCount)
            {
                var s = Cheapest(trainable, u => u.role == "scout");
                if (s != null) return s;
            }
            var army = trainable.FindAll(u => !u.IsWorker && !u.IsCaravan && u.role != "scout");
            if (army.Count == 0) return null;

            // the units in the order the bot would like them: the counter to what it has seen, then the roles furthest below their share
            var ranking = new List<UnitDef>();
            if (c.Memory.RecentEnemyClass != null && c.V.Time - c.Memory.RecentEnemyClassAt < 120f && c.Rng.NextDouble() < c.P.counterShare)
            {
                UnitDef counter = null; float bestMult = 1f;
                foreach (var u in army)
                {
                    float m = Rules.ArmorBonus(u, c.Memory.RecentEnemyClass);
                    if (m > bestMult || (m == bestMult && counter != null && BotContext.Sum(u.CostSet) < BotContext.Sum(counter.CostSet))) { bestMult = m; counter = u; }
                }
                if (counter != null) ranking.Add(counter);
            }
            if (c.P.army != null && c.P.army.Length > 0)
            {
                var roles = new List<(string role, float deficit)>();
                foreach (var share in c.P.army)
                {
                    if (!army.Exists(u => u.role == share.role)) continue;
                    roleCount.TryGetValue(share.role, out int have);
                    roles.Add((share.role, share.share * (military + 1) - have));
                }
                roles.Sort((x, y) => y.deficit.CompareTo(x.deficit));
                foreach (var r in roles) { var u = Cheapest(army, x => x.role == r.role); if (u != null && !ranking.Contains(u)) ranking.Add(u); }
            }
            var rest = Cheapest(army, u => true);
            if (rest != null && !ranking.Contains(rest)) ranking.Add(rest);

            // buy the first choice if it is affordable; if not, save for it for a while (a tank is worth waiting for) and then buy
            // what can be afforded instead, so a missing resource (rare metals nobody has found yet) never stalls the whole army
            var top = ranking[0];
            if (Rules.CheckTrain(c.C, c.V, c.V.Me, c.Budget, top, 1) == null) { c.BlockedUnit = -1; return top; }
            if (c.BlockedUnit != top.index) { c.BlockedUnit = top.index; c.BlockedSince = c.V.Time; }
            if (c.V.Time - c.BlockedSince < SaveSeconds) return top;
            foreach (var u in ranking) if (Rules.CheckTrain(c.C, c.V, c.V.Me, c.Budget, u, 1) == null) return u;
            return top;
        }

        /// <summary>How long the bot saves for its first choice before it buys something it can afford now.</summary>
        const float SaveSeconds = 25f;

        static UnitDef Cheapest(List<UnitDef> list, System.Predicate<UnitDef> match)
        {
            UnitDef best = null; float bestCost = float.MaxValue;
            foreach (var u in list)
            {
                if (!match(u)) continue;
                float cost = BotContext.Sum(u.CostSet);
                if (cost < bestCost) { bestCost = cost; best = u; }
            }
            return best;
        }
    }

    /// <summary>Starts research in idle research buildings, preferring the effect types the personality lists first.</summary>
    public static class ResearchManager
    {
        public static void Run(BotContext c)
        {
            if (c.Workers.Count < c.P.researchMinWorkers) return;
            var started = new HashSet<int>();
            TechDef waiting = null;
            foreach (var b in c.V.OwnBuildings)
            {
                var def = c.C.BuildingAt(b.Type);
                if (def == null || !b.Completed || b.ResearchTech >= 0 || def.researches == null || def.researches.Length == 0) continue;
                TechDef pick = null; int pickRank = int.MaxValue; float pickCost = float.MaxValue;
                foreach (var id in def.researches)
                {
                    var t = c.C.Tech(id);
                    if (t == null || started.Contains(t.index)) continue;
                    string why = Rules.CheckResearch(c.C, c.V, c.V.Me, c.Budget, t);
                    if (why != null && why != "Insufficient resources") continue;
                    int rank = c.P.researchEffects == null ? 0 : System.Array.IndexOf(c.P.researchEffects, t.effectType);
                    if (rank < 0) continue;                                           // an effect the personality does not care about
                    float cost = BotContext.Sum(t.CostSet);
                    if (why != null)
                    {
                        // wanted but not affordable yet: remember it so the currency it needs is held back from units (unlocking units only)
                        if (t.effectType == "unlock_units" && (waiting == null || cost < BotContext.Sum(waiting.CostSet))) waiting = t;
                        continue;
                    }
                    if (rank < pickRank || (rank == pickRank && cost < pickCost)) { pickRank = rank; pickCost = cost; pick = t; }
                }
                if (pick == null) continue;
                if (!c.Emit(new GameCommand { Kind = CommandKind.Research, A = b.Id, B = pick.index })) return;
                c.Budget.Spend(pick.CostSet);
                started.Add(pick.index);
            }
            if (waiting != null && !started.Contains(waiting.index)) HoldTradeCost(c, waiting);
        }

        static void HoldTradeCost(BotContext c, TechDef tech)
        {
            ResourceSet held = null;
            for (int r = 0; r < tech.CostSet.Count; r++)
            {
                if (!c.C.Resources[r].IsTradeOnly || tech.CostSet[r] <= 0) continue;
                if (held == null) held = c.C.NewResourceSet();
                held[r] = tech.CostSet[r];
            }
            if (held == null) return;
            if (c.Memory.ReservedTrade == null) c.Memory.ReservedTrade = held; else c.Memory.ReservedTrade.Add(held);
        }
    }
}
