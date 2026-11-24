using System;

namespace Zvezda
{
    /// <summary>A resource that can be bought and sold: its base price in currency per unit and how far the price may drift from it (trade.json "resources").</summary>
    [Serializable]
    public class TradeResourceDef
    {
        public string id;
        public float basePrice = 1f, minMul = 0.6f, maxMul = 1.6f;
        [NonSerialized] public int index, resource;       // position in the trade list / in resources.json
    }

    /// <summary>
    /// The market of one bloc (trade.json "markets"). "planned" (East): fixed rates with a buy/sell spread and a daily quota per player.
    /// "floating" (West): the price moves with every trade, returns to the base price and swings a little by itself; commission on every trade, no quota.
    /// </summary>
    [Serializable]
    public class MarketDef
    {
        public string faction, name, mode, building, description;
        public float spread, commission, impact, reversion, volatility, noiseInterval = 15f, dayLength = 240f;
        public int dailyQuotaLots;
        [NonSerialized] public int index, factionIndex, buildingIndex;
        public bool Floating => mode == "floating";
    }

    [Serializable] public class ColonyDemandDef { public string resource; public float mul = 1f; [NonSerialized] public int tradable; }

    /// <summary>A kind of trade colony: what it buys (at what multiple of the base price), how much it can take before the price drops, how fast that recovers.</summary>
    [Serializable]
    public class ColonyKindDef
    {
        public string id, name;
        public float stockCap = 500f, regenPerSecond = 1f, floorMul = 0.4f;
        public ColonyDemandDef[] demand;
        [NonSerialized] public int index;
    }

    /// <summary>A unit that carries goods to colonies and its capacity in units of cargo.</summary>
    [Serializable] public class CaravanDef { public string unit; public int capacity = 80; [NonSerialized] public int unitIndex; }

    [Serializable]
    public class RouteDef
    {
        public float minDistance = 30f, maxDistance = 150f;
        public float distanceBonusPerUnit = 0.003f, maxDistanceBonus = 0.4f;     // the longer the road, the better the price (up to a cap)
        public float lossPerDamage = 1.5f;       // a caravan hit for 10% of its hit points loses 15% of what it carries
        public float dropOffRange = 3.5f;        // how close to the colony / the depot counts as arrived
        public float loadingSeconds = 3f;
    }

    /// <summary>trade.json as written in the file.</summary>
    [Serializable]
    public class TradeDef
    {
        public int lotSize = 20, maxLots = 20, journalSize = 12;
        public TradeResourceDef[] resources;
        public MarketDef[] markets;
        public ColonyKindDef[] colonyKinds;
        public CaravanDef[] caravans;
        public RouteDef route;
    }
}
