using System;
using System.Collections.Generic;

namespace Zvezda
{
    /// <summary>trade.json checked against the game data and indexed (pure; both the game and the tests build it through <see cref="GameCatalog"/>).</summary>
    public sealed class TradeBook
    {
        public readonly TradeDef Def;
        public readonly TradeResourceDef[] Resources;
        public readonly MarketDef[] Markets;
        public readonly ColonyKindDef[] ColonyKinds;
        public readonly CaravanDef[] Caravans;
        public RouteDef Route => Def.route;
        public int LotSize => Def.lotSize;
        public int MaxLots => Def.maxLots;
        public int TradableCount => Resources.Length;

        readonly Dictionary<string, int> tradableById = new Dictionary<string, int>();
        readonly int[] tradableOfResource;
        readonly Dictionary<int, CaravanDef> caravanByUnit = new Dictionary<int, CaravanDef>();

        public TradeBook(TradeDef def, GameCatalog catalog)
        {
            Def = def;
            if (def.resources == null || def.resources.Length < 1) throw new InvalidOperationException("trade.json lists no resource");
            if (def.resources.Length > GameLimits.MaxResources) throw new InvalidOperationException("trade.json lists more resources than the network state holds");
            if (def.lotSize < 1 || def.maxLots < 1) throw new InvalidOperationException("trade.json: lotSize and maxLots must be positive");
            if (def.route == null) throw new InvalidOperationException("trade.json: route settings are missing");
            Resources = def.resources;
            tradableOfResource = new int[catalog.ResourceCount];
            for (int i = 0; i < tradableOfResource.Length; i++) tradableOfResource[i] = -1;
            for (int i = 0; i < Resources.Length; i++)
            {
                var r = Resources[i];
                int ri = catalog.ResourceIndex(r.id);
                if (ri < 0) throw new InvalidOperationException("trade.json: unknown resource '" + r.id + "'");
                if (catalog.Resources[ri].IsTradeOnly) throw new InvalidOperationException("trade.json: the currency '" + r.id + "' cannot be traded for itself");
                if (r.basePrice <= 0f || r.minMul <= 0f || r.maxMul < r.minMul) throw new InvalidOperationException("trade.json: bad price limits for " + r.id);
                r.index = i; r.resource = ri; tradableById[r.id] = i; tradableOfResource[ri] = i;
            }
            Markets = def.markets ?? new MarketDef[0];
            for (int i = 0; i < Markets.Length; i++)
            {
                var m = Markets[i];
                m.index = i; m.factionIndex = catalog.FactionIndex(m.faction);
                if (m.factionIndex < 0) throw new InvalidOperationException("trade.json: market for unknown bloc '" + m.faction + "'");
                var b = catalog.Building(m.building);
                if (b == null) throw new InvalidOperationException("trade.json: market building '" + m.building + "' does not exist");
                m.buildingIndex = b.index;
                if (m.mode != "planned" && m.mode != "floating") throw new InvalidOperationException("trade.json: market mode must be planned or floating");
                if (m.spread < 0f || m.spread >= 1f || m.commission < 0f || m.commission >= 1f) throw new InvalidOperationException("trade.json: spread and commission must be in 0..1");
            }
            ColonyKinds = def.colonyKinds ?? new ColonyKindDef[0];
            for (int i = 0; i < ColonyKinds.Length; i++)
            {
                var k = ColonyKinds[i]; k.index = i;
                if (k.demand == null || k.demand.Length < 1) throw new InvalidOperationException("trade.json: colony kind " + k.id + " buys nothing");
                if (k.demand.Length > MaxDemand) throw new InvalidOperationException("trade.json: colony kind " + k.id + " buys more than " + MaxDemand + " goods");
                if (k.stockCap <= 0f || k.floorMul <= 0f || k.floorMul > 1f) throw new InvalidOperationException("trade.json: bad stock settings for " + k.id);
                foreach (var d in k.demand)
                {
                    if (!tradableById.TryGetValue(d.resource, out d.tradable)) throw new InvalidOperationException("trade.json: colony " + k.id + " buys '" + d.resource + "', which is not tradable");
                    if (d.mul <= 0f) throw new InvalidOperationException("trade.json: colony " + k.id + ": price multiple must be positive");
                }
            }
            Caravans = def.caravans ?? new CaravanDef[0];
            foreach (var c in Caravans)
            {
                var u = catalog.Unit(c.unit);
                if (u == null) throw new InvalidOperationException("trade.json: caravan unit '" + c.unit + "' does not exist");
                if (c.capacity < def.lotSize) throw new InvalidOperationException("trade.json: caravan " + c.unit + " cannot carry one lot");
                c.unitIndex = u.index; caravanByUnit[u.index] = c;
            }
        }

        /// <summary>The network state keeps this many demand slots per colony.</summary>
        public const int MaxDemand = 4;

        public int TradableIndex(string resourceId) => resourceId != null && tradableById.TryGetValue(resourceId, out int i) ? i : -1;
        /// <summary>The trade index of a resource of resources.json (-1 when it cannot be traded).</summary>
        public int TradableOf(int resource) => resource >= 0 && resource < tradableOfResource.Length ? tradableOfResource[resource] : -1;
        public TradeResourceDef Tradable(int index) => index >= 0 && index < Resources.Length ? Resources[index] : null;

        public MarketDef MarketOfFaction(int factionIndex)
        {
            foreach (var m in Markets) if (m.factionIndex == factionIndex) return m;
            return null;
        }

        public ColonyKindDef Kind(int index) => ColonyKinds.Length == 0 ? null : ColonyKinds[((index % ColonyKinds.Length) + ColonyKinds.Length) % ColonyKinds.Length];
        public ColonyKindDef KindById(string id) { foreach (var k in ColonyKinds) if (k.id == id) return k; return null; }

        /// <summary>The caravan record of a unit type (by unit index), or null when the unit does not carry goods.</summary>
        public CaravanDef CaravanOf(int unitIndex) => caravanByUnit.TryGetValue(unitIndex, out var c) ? c : null;

        public static int DemandSlot(ColonyKindDef kind, int tradable)
        {
            for (int i = 0; i < kind.demand.Length; i++) if (kind.demand[i].tradable == tradable) return i;
            return -1;
        }
    }
}
