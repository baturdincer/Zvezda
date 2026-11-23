using System;

namespace Zvezda
{
    /// <summary>The price of a trade, worked out before anything is spent (pure).</summary>
    public struct TradeQuote
    {
        public string Error;          // null when the trade can go ahead
        public int Lots, Units;
        public int Total;             // currency: the cost of a purchase, the proceeds of a sale (the commission is in it)
        public float NewMul;          // the price multiple after the trade
        public bool Ok => Error == null;
    }

    /// <summary>What a caravan trip is worth (pure): the revenue at the colony, what the same goods would have fetched at home and the difference.</summary>
    public struct RouteQuote
    {
        public string Error;
        public int Units, Revenue, HomeValue;
        public int Profit => Revenue - HomeValue;
        public float UnitPrice, DistanceBonus, StockFactor;
        public bool Ok => Error == null;
    }

    /// <summary>
    /// The market of the match (pure, deterministic): one price multiple per bloc market and tradable resource, the daily quota every player has used,
    /// and the price noise. Prices are bounded (min..max of the base price), return to the base price over time and move against whoever trades,
    /// so buying and selling the same lot again and again loses money. Colony prices and caravan profit are static functions below: a colony's stock
    /// lives on the colony itself.
    ///
    /// The host owns one instance and copies it into the network state; every peer can quote with the static functions from the replicated numbers.
    /// </summary>
    public sealed class MarketSim
    {
        public readonly TradeBook Book;
        public readonly int Seed, Players;
        public readonly float[] Mul;                 // [market * TradableCount + tradable]
        public readonly int[] Used;                  // [player * TradableCount + tradable]: lots traded today (planned markets)
        public int Day { get; private set; }
        float dayClock, noiseClock;
        int noiseStep;

        public MarketSim(TradeBook book, int seed, int players)
        {
            Book = book; Seed = seed; Players = Math.Max(1, players);
            Mul = new float[Math.Max(1, book.Markets.Length) * book.TradableCount];
            Used = new int[Players * book.TradableCount];
            for (int i = 0; i < Mul.Length; i++) Mul[i] = 1f;
        }

        public int MulIndex(MarketDef m, int tradable) => m.index * Book.TradableCount + tradable;
        public float MulOf(MarketDef m, int tradable) => Mul[MulIndex(m, tradable)];
        public int UsedLots(int player, int tradable) => player >= 0 && player < Players ? Used[player * Book.TradableCount + tradable] : 0;
        public int QuotaLeft(MarketDef m, int player, int tradable) => m.dailyQuotaLots <= 0 ? int.MaxValue : Math.Max(0, m.dailyQuotaLots - UsedLots(player, tradable));

        // ---- time ---------------------------------------------------------------------------------
        /// <summary>Advances the market by dt seconds: prices return towards the base price, floating markets swing, a new day resets the quotas.</summary>
        public void Tick(float dt)
        {
            if (dt <= 0f) return;
            foreach (var m in Book.Markets)
            {
                if (!m.Floating) continue;
                float pull = Math.Min(1f, m.reversion * dt);
                for (int t = 0; t < Book.TradableCount; t++)
                {
                    int i = MulIndex(m, t);
                    Mul[i] += (1f - Mul[i]) * pull;
                    Mul[i] = Clamp(Book.Resources[t], Mul[i]);
                }
            }
            noiseClock += dt;
            float interval = 15f;
            foreach (var m in Book.Markets) if (m.Floating) { interval = Math.Max(1f, m.noiseInterval); break; }
            while (noiseClock >= interval)
            {
                noiseClock -= interval; noiseStep++;
                foreach (var m in Book.Markets)
                {
                    if (!m.Floating || m.volatility <= 0f) continue;
                    for (int t = 0; t < Book.TradableCount; t++)
                    {
                        int i = MulIndex(m, t);
                        Mul[i] = Clamp(Book.Resources[t], Mul[i] + m.volatility * Noise(Seed, noiseStep, m.index * 31 + t));
                    }
                }
            }
            float dayLength = Book.Markets.Length > 0 ? Math.Max(10f, Book.Markets[0].dayLength) : 240f;
            dayClock += dt;
            while (dayClock >= dayLength) { dayClock -= dayLength; Day++; Array.Clear(Used, 0, Used.Length); }
        }

        /// <summary>A deterministic number in [-1, 1] from (seed, step, slot): the same on every machine, nothing is drawn from a shared stream.</summary>
        public static float Noise(int seed, int step, int slot)
        {
            ulong z = unchecked((ulong)seed * 0x9E3779B97F4A7C15UL + (ulong)step * 0xBF58476D1CE4E5B9UL + (ulong)slot * 0x94D049BB133111EBUL + 0x1234ABCD5678EF01UL);
            unchecked
            {
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                z ^= z >> 31;
            }
            return ((z >> 40) / 16777216f) * 2f - 1f;
        }

        static float Clamp(TradeResourceDef r, float mul) => mul < r.minMul ? r.minMul : mul > r.maxMul ? r.maxMul : mul;

        // ---- trading ------------------------------------------------------------------------------
        /// <summary>The unit price at a price multiple: what a buyer pays (buy) or a seller gets (sell) for one unit, spread and commission included.</summary>
        public static float UnitPrice(MarketDef m, TradeResourceDef r, float mul, bool buy)
        {
            float mid = r.basePrice * mul;
            return buy ? mid * (1f + m.spread) * (1f + m.commission) : mid * (1f - m.spread) * (1f - m.commission);
        }

        /// <summary>The price of trading `lots` lots, lot by lot (a floating market moves after each one, so a big trade costs more than its first lot).</summary>
        public TradeQuote Quote(MarketDef m, int player, int tradable, bool buy, int lots)
        {
            var q = new TradeQuote { Lots = lots };
            var r = Book.Tradable(tradable);
            if (m == null) { q.Error = "Your bloc has no market"; return q; }
            if (r == null) { q.Error = "That resource cannot be traded"; return q; }
            if (lots < 1 || lots > Book.MaxLots) { q.Error = "Trade between 1 and " + Book.MaxLots + " lots"; return q; }
            if (m.dailyQuotaLots > 0 && UsedLots(player, tradable) + lots > m.dailyQuotaLots)
            { q.Error = "Daily quota for " + r.id + " is used up (" + Math.Max(0, m.dailyQuotaLots - UsedLots(player, tradable)) + " lots left today)"; return q; }
            float mul = MulOf(m, tradable), total = 0f;
            for (int i = 0; i < lots; i++)
            {
                total += UnitPrice(m, r, mul, buy) * Book.LotSize;
                mul = Clamp(r, mul + (buy ? m.impact : -m.impact));
            }
            q.Units = lots * Book.LotSize; q.NewMul = mul;
            q.Total = buy ? (int)Math.Ceiling(total - 1e-4f) : (int)Math.Floor(total + 1e-4f);
            return q;
        }

        /// <summary>Carries a quoted trade out: moves the price and counts the lots against the quota.</summary>
        public void Apply(MarketDef m, int player, int tradable, TradeQuote q)
        {
            if (!q.Ok) return;
            Mul[MulIndex(m, tradable)] = q.NewMul;
            if (player >= 0 && player < Players) Used[player * Book.TradableCount + tradable] += q.Lots;
        }

        /// <summary>-1, 0 or +1: whether the price multiple went down, held or went up compared with an earlier value.</summary>
        public static int Trend(float earlier, float now) => now - earlier > 0.015f ? 1 : now - earlier < -0.015f ? -1 : 0;

        // ---- colonies and caravans ----------------------------------------------------------------
        /// <summary>How well a colony pays for what it still has room for: 1 when it is empty (hungry), the floor when it is full of your goods.</summary>
        public static float StockFactor(ColonyKindDef kind, float demandLeft)
        {
            float f = kind.stockCap <= 0f ? 0f : demandLeft / kind.stockCap;
            if (f < 0f) f = 0f; else if (f > 1f) f = 1f;
            return kind.floorMul + (1f - kind.floorMul) * f;
        }

        public static float DistanceBonus(RouteDef route, float distance) => Math.Min(route.maxDistanceBonus, Math.Max(0f, distance) * route.distanceBonusPerUnit);

        /// <summary>
        /// Revenue of delivering `units` of a good to a colony that still has room (`demandLeft`) for that many units of it, after a road of `distance`.
        /// The price is evaluated half way through the delivery, so a big load is paid at a falling price, and the colony's room is what makes the
        /// same road worth less each time. Home value = what selling the same goods at the home market now would give (no price impact).
        /// </summary>
        public RouteQuote QuoteRoute(ColonyKindDef kind, MarketDef home, float homeMul, int tradable, int units, float demandLeft, float distance)
        {
            var q = new RouteQuote { Units = units };
            var r = Book.Tradable(tradable);
            int slot = kind == null ? -1 : TradeBook.DemandSlot(kind, tradable);
            if (kind == null || r == null || slot < 0) { q.Error = "That colony does not buy this good"; return q; }
            if (home == null) { q.Error = "Your bloc has no market"; return q; }
            if (units < Book.LotSize || units % Book.LotSize != 0) { q.Error = "A cargo is a whole number of lots (" + Book.LotSize + " units)"; return q; }
            float used = Math.Min(Math.Max(0f, demandLeft), units);
            q.StockFactor = StockFactor(kind, demandLeft - used * 0.5f);
            q.DistanceBonus = DistanceBonus(Book.Route, distance);
            q.UnitPrice = r.basePrice * kind.demand[slot].mul * q.StockFactor * (1f + q.DistanceBonus);
            q.Revenue = (int)Math.Floor(units * q.UnitPrice + 1e-4f);
            q.HomeValue = (int)Math.Floor(units * UnitPrice(home, r, homeMul, false) + 1e-4f);
            return q;
        }

        /// <summary>Why a route cannot be started, or null: the colony must buy the good, the load must fit and the road must be neither pointless nor endless.</summary>
        public string CheckRoute(ColonyKindDef kind, int tradable, int units, int capacity, float distance)
        {
            if (kind == null) return "Unknown colony";
            if (TradeBook.DemandSlot(kind, tradable) < 0) return "That colony does not buy this good";
            if (units < Book.LotSize || units % Book.LotSize != 0) return "A cargo is a whole number of lots (" + Book.LotSize + " units)";
            if (units > capacity) return "The caravan carries at most " + capacity + " units";
            if (distance < Book.Route.minDistance) return "The colony is too close for a trade route (at least " + (int)Book.Route.minDistance + ")";
            if (distance > Book.Route.maxDistance) return "The colony is too far for a trade route (at most " + (int)Book.Route.maxDistance + ")";
            return null;
        }

        /// <summary>A colony's room for goods after `dt` seconds: it refills towards its cap.</summary>
        public static float Regen(ColonyKindDef kind, float demandLeft, float dt) => Math.Min(kind.stockCap, demandLeft + kind.regenPerSecond * dt);

        /// <summary>The cargo that survives an attack: a hit for `damage` of `maxHp` takes `lossPerDamage` times that share of the load with it.</summary>
        public static int SurvivingCargo(RouteDef route, int cargo, float damage, float maxHp)
        {
            if (cargo <= 0 || maxHp <= 0f || damage <= 0f) return Math.Max(0, cargo);
            float keep = 1f - route.lossPerDamage * damage / maxHp;
            return keep <= 0f ? 0 : (int)Math.Floor(cargo * keep);
        }
    }
}
