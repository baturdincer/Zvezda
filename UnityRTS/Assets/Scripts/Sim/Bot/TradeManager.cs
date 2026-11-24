using System;

namespace Zvezda.Bot
{
    /// <summary>
    /// The computer opponent's trade (phase 10), with the same commands and the same rules (TradeRules) a player has:
    ///  - it sells what it holds far more of than it needs, a few lots at a time, at its bloc's market (personality: sellAbove, sellMaxLots);
    ///  - Normal and Hard also keep a trade caravan on a road: they train one at the depot, and send it with the good that earns most to the
    ///    colony it has SEEN (BotMemory.Neutrals; never one in the fog) with the repeat flag set (personality: runCaravans, caravanNotBefore, caravanLots).
    /// It does not guard the road; a raided caravan is simply replaced.
    /// </summary>
    public static class TradeManager
    {
        const float SaleCooldown = 25f;

        public static void Run(BotContext c)
        {
            var book = c.C.Trade;
            var sim = c.V.Market;
            if (book == null || sim == null || c.Capital == null) return;
            SellSurplus(c, book, sim);
            RunCaravan(c, book, sim);
        }

        static void SellSurplus(BotContext c, TradeBook book, MarketSim sim)
        {
            if (c.P.sellAbove <= 0) return;
            int faction = c.C.FactionIndex(c.V.FactionOf(c.V.Me));
            var market = book.MarketOfFaction(faction);
            if (market == null || !c.V.HasCompletedBuilding(c.V.Me, c.C.BuildingAt(market.buildingIndex).id)) return;
            // the good it has most of beyond the threshold goes first
            int best = -1; float bestOver = 0f;
            for (int t = 0; t < book.TradableCount; t++)
            {
                int res = book.Tradable(t).resource;
                float over = c.Budget.stock[res] - c.P.sellAbove;
                if (over < book.LotSize) continue;
                if (c.Memory.LastSale.TryGetValue(res, out float last) && c.V.Time - last < SaleCooldown) continue;
                if (over > bestOver) { bestOver = over; best = t; }
            }
            if (best < 0) return;
            int resource = book.Tradable(best).resource;
            int lots = Math.Min(Math.Min(c.P.sellMaxLots, book.MaxLots), (int)(bestOver / book.LotSize));
            if (market.dailyQuotaLots > 0) lots = Math.Min(lots, sim.QuotaLeft(market, c.V.Me, best));
            if (lots < 1) return;
            if (TradeRules.CheckMarketTrade(c.C, sim, faction, c.V.Me, true, c.Budget, resource, false, lots, out var quote) != null) return;
            if (!c.Emit(new GameCommand { Kind = CommandKind.MarketTrade, A = resource, B = 2, C = lots })) return;
            int currency = TradeRules.CurrencyIndex(c.C);
            c.Budget.stock[resource] -= quote.Units; c.Budget.stock[currency] += quote.Total;
            c.Memory.LastSale[resource] = c.V.Time;
        }

        static void RunCaravan(BotContext c, TradeBook book, MarketSim sim)
        {
            if (!c.P.runCaravans || c.V.Time < c.P.caravanNotBefore) return;
            int faction = c.C.FactionIndex(c.V.FactionOf(c.V.Me));
            var market = book.MarketOfFaction(faction);
            if (market == null) return;

            // one caravan is enough for the bot: train it when it has none (and none is on its way out of the depot)
            CaravanDef mine = null;
            foreach (var cd in book.Caravans)
            {
                var u = c.C.Unit(cd.unit);
                if (u != null && Rules.IsAvailable(u.faction, c.V.FactionOf(c.V.Me))) { mine = cd; break; }
            }
            if (mine == null) return;
            var unit = c.C.UnitAt(mine.unitIndex);
            BotUnit idle = null; int total = c.Caravans.Count;
            foreach (var u in c.Caravans) if (u.Route == RouteStates.None && u.Cargo == 0 && !c.Claimed.Contains(u.Id)) { idle = u; break; }
            foreach (var b in c.V.OwnBuildings) foreach (int q in b.Queue) if (q == mine.unitIndex) total++;
            if (total == 0)
            {
                BotBuilding depot = null;
                foreach (var b in c.V.OwnBuildings) if (b.Completed && c.C.BuildingAt(b.Type).id == unit.trainedAt && b.QueueCount + c.Planned(b.Id) < c.P.maxQueuePerBuilding) { depot = b; break; }
                if (depot == null || Rules.CheckTrain(c.C, c.V, c.V.Me, c.Budget, unit, 1) != null) return;
                if (!c.Emit(new GameCommand { Kind = CommandKind.Train, A = depot.Id, B = unit.index, C = 1 })) return;
                c.Budget.Spend(unit.CostSet); c.Budget.popFree -= unit.population;
                c.PlannedQueue[depot.Id] = c.Planned(depot.Id) + 1;
                return;
            }
            if (idle == null || c.V.Time - c.Memory.CaravanOrderAt < 8f) return;

            // the best (colony, good): the biggest profit over selling the same goods at home
            BotNeutral bestColony = null; int bestRes = -1, bestLots = 0; float bestProfit = 0f;
            var home = NearestDepot(c, unit, idle.X, idle.Z);
            if (home == null) return;
            foreach (var n in c.Memory.Neutrals.Values)
            {
                if (n.Kind != "trade_colony" || n.ColonyKind < 0) continue;
                var kind = book.Kind(n.ColonyKind);
                float distance = BotMath.Dist(home.X, home.Z, n.X, n.Z);
                if (distance < book.Route.minDistance || distance > book.Route.maxDistance) continue;
                for (int slot = 0; slot < kind.demand.Length; slot++)
                {
                    int t = kind.demand[slot].tradable, res = book.Tradable(t).resource;
                    int spare = (int)c.Budget.stock[res] - c.P.caravanKeep;
                    int lots = Math.Min(Math.Min(c.P.caravanLots, mine.capacity / book.LotSize), spare / book.LotSize);
                    if (lots < 1) continue;
                    float room = n.Room != null && slot < n.Room.Length ? n.Room[slot] : kind.stockCap;
                    var quote = sim.QuoteRoute(kind, market, sim.MulOf(market, t), t, lots * book.LotSize, room, distance);
                    if (quote.Ok && quote.Profit > bestProfit) { bestProfit = quote.Profit; bestColony = n; bestRes = res; bestLots = lots; }
                }
            }
            if (bestColony == null) return;
            float dist = BotMath.Dist(home.X, home.Z, bestColony.X, bestColony.Z);
            string error = TradeRules.CheckStartRoute(c.C, sim, faction, unit.index, true, c.Budget, book.Kind(bestColony.ColonyKind).index, bestRes, bestLots, dist);
            if (error != null) return;
            if (!c.Emit(new GameCommand { Kind = CommandKind.StartRoute, A = bestColony.Id, B = bestRes, C = bestLots, X = 1f, Ids = new[] { idle.Id } })) return;
            c.Budget.stock[bestRes] -= bestLots * book.LotSize;
            c.Claimed.Add(idle.Id);
            c.Memory.CaravanOrderAt = c.V.Time;
        }

        static BotBuilding NearestDepot(BotContext c, UnitDef caravan, float x, float z)
        {
            BotBuilding best = null; float bestD = float.MaxValue;
            foreach (var b in c.V.OwnBuildings)
            {
                if (!b.Completed) continue;
                var def = c.C.BuildingAt(b.Type);
                if (def.id != caravan.trainedAt) continue;
                float d = BotMath.Dist(b.X, b.Z, x, z);
                if (d < bestD) { bestD = d; best = b; }
            }
            if (best != null) return best;
            foreach (var b in c.V.OwnBuildings)
            {
                if (!b.Completed || !c.C.BuildingAt(b.Type).isDropOff) continue;
                float d = BotMath.Dist(b.X, b.Z, x, z);
                if (d < bestD) { bestD = d; best = b; }
            }
            return best;
        }
    }
}
