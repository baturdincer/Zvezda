using Fusion;
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// The market of the match, replicated. The host owns the real <see cref="MarketSim"/>: it advances the prices, moves them with every trade, counts the
    /// quotas, and copies the numbers into the networked arrays (prices in thousandths, quota lots used, trend). Every client rebuilds a read-only
    /// MarketSim view from those arrays, so the panel and the AI snapshot can quote a trade with the same pure code the host runs.
    /// </summary>
    public class MarketState : NetworkBehaviour
    {
        public const int MaxMarkets = 4;
        public const int Slots = GameLimits.MaxResources;

        [Networked, Capacity(MaxMarkets * Slots)] public NetworkArray<int> MulMilli => default;
        [Networked, Capacity(MaxMarkets * Slots)] public NetworkArray<int> TrendSign => default;
        [Networked, Capacity(GameLimits.MaxPlayers * Slots)] public NetworkArray<int> QuotaUsed => default;
        [Networked] public int Day { get; set; }

        public MarketSim Sim { get; private set; }
        public bool IsSpawned { get; private set; }
        public static TradeBook Book => GameDatabase.Catalog.Trade;

        float[] earlier;
        float trendTimer, publishTimer;

        public override void Spawned()
        {
            GameDatabase.EnsureLoaded();
            IsSpawned = true;
            World.Market = this;
            if (Book == null) return;
            int seed = World.Match != null && World.Match.MapSeed > 0 ? World.Match.MapSeed : 1;
            Sim = new MarketSim(Book, seed, GameLimits.MaxPlayers);
            earlier = (float[])Sim.Mul.Clone();
            if (HasStateAuthority) Publish(true);
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            IsSpawned = false;
            if (World.Market == this) World.Market = null;
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || Sim == null || !World.IsPlaying) return;
            Sim.Tick(Runner.DeltaTime);
            trendTimer += Runner.DeltaTime; publishTimer += Runner.DeltaTime;
            if (trendTimer >= 10f)
            {
                trendTimer = 0f;
                for (int i = 0; i < Sim.Mul.Length && i < MaxMarkets * Slots; i++) { TrendSign.Set(i, MarketSim.Trend(earlier[i], Sim.Mul[i])); earlier[i] = Sim.Mul[i]; }
            }
            if (publishTimer >= 0.5f) { publishTimer = 0f; Publish(false); }
        }

        /// <summary>Host: copies the simulation into the network arrays.</summary>
        void Publish(bool all)
        {
            int n = Mathf.Min(Sim.Mul.Length, MaxMarkets * Slots);
            for (int m = 0; m < Book.Markets.Length && m < MaxMarkets; m++)
                for (int t = 0; t < Book.TradableCount; t++)
                {
                    int v = Mathf.RoundToInt(Sim.Mul[m * Book.TradableCount + t] * 1000f), idx = m * Slots + t;
                    if (all || MulMilli.Get(idx) != v) MulMilli.Set(idx, v);
                }
            for (int p = 0; p < GameLimits.MaxPlayers; p++)
                for (int t = 0; t < Book.TradableCount; t++)
                {
                    int v = Sim.Used[p * Book.TradableCount + t], idx = p * Slots + t;
                    if (all || QuotaUsed.Get(idx) != v) QuotaUsed.Set(idx, v);
                }
            if (Day != Sim.Day) Day = Sim.Day;
        }

        /// <summary>Clients: rebuild the view from the replicated numbers (every frame; it is a few dozen numbers).</summary>
        public override void Render()
        {
            if (!IsSpawned || Sim == null || HasStateAuthority || Book == null) return;
            for (int m = 0; m < Book.Markets.Length && m < MaxMarkets; m++)
                for (int t = 0; t < Book.TradableCount; t++)
                {
                    int v = MulMilli.Get(m * Slots + t);
                    if (v > 0) Sim.Mul[m * Book.TradableCount + t] = v / 1000f;
                }
            for (int p = 0; p < GameLimits.MaxPlayers; p++)
                for (int t = 0; t < Book.TradableCount; t++) Sim.Used[p * Book.TradableCount + t] = QuotaUsed.Get(p * Slots + t);
        }

        // ---- what the panel, the AI snapshot and the bots ask --------------------------------------------------------------------
        public MarketDef MarketOf(PlayerAgent p) => p == null || Book == null ? null : Book.MarketOfFaction(p.FactionIndex);

        public int TrendOf(PlayerAgent p, int tradable)
        {
            var m = MarketOf(p);
            return m == null ? 0 : TrendSign.Get(m.index * Slots + tradable);
        }

        public TradeQuote Quote(PlayerAgent p, int tradable, bool buy, int lots) => Sim.Quote(MarketOf(p), p.PlayerIndex, tradable, buy, lots);

        /// <summary>The price of one unit right now (what a buyer pays / a seller gets, before the price moves with the trade).</summary>
        public float UnitPrice(PlayerAgent p, int tradable, bool buy)
        {
            var m = MarketOf(p);
            return m == null ? 0f : MarketSim.UnitPrice(m, Book.Tradable(tradable), Sim.MulOf(m, tradable), buy);
        }

        public static bool HasMarketBuilding(PlayerAgent p)
        {
            var m = Book?.MarketOfFaction(p.FactionIndex);
            return m != null && GameRules.HasCompletedBuilding(p.PlayerIndex, GameDatabase.BuildingAt(m.buildingIndex).id);
        }

        /// <summary>Host only: the MarketTrade command. Returns null when it went through, otherwise the reason.</summary>
        public string HostTrade(PlayerAgent player, int resource, bool buy, int lots)
        {
            if (!HasStateAuthority || Sim == null) return "Trading is not available";
            string error = TradeRules.CheckMarketTrade(GameDatabase.Catalog, Sim, player.FactionIndex, player.PlayerIndex, HasMarketBuilding(player), GameRules.BudgetOf(player),
                                                       resource, buy, lots, out var quote);
            if (error != null) return error;
            int currency = TradeRules.CurrencyIndex(GameDatabase.Catalog);
            int tradable = Book.TradableOf(resource);
            Sim.Apply(Book.MarketOfFaction(player.FactionIndex), player.PlayerIndex, tradable, quote);
            if (buy) { player.AddResource(currency, -quote.Total); player.AddResource(resource, quote.Units); }
            else { player.AddResource(resource, -quote.Units); player.AddResource(currency, quote.Total); }
            Publish(false);
            string good = GameDatabase.Catalog.Resources[resource].id.Replace('_', ' ');
            string money = GameDatabase.Catalog.ResourceName(currency, player.Faction);
            player.NotifyTrade("TRADE_MARKET", (buy ? "Bought " : "Sold ") + quote.Units + " " + good + (buy ? " for " : " for ") + quote.Total + " " + money);
            return null;
        }
    }
}
