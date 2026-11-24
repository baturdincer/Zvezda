using System;

namespace Zvezda
{
    /// <summary>
    /// The legality of the two trade commands (pure). The host's CommandProcessor, the AI plan validator (GameActionValidator) and the tests all ask here,
    /// so they cannot disagree. A null result means "legal"; otherwise it is the rejection reason.
    /// </summary>
    public static class TradeRules
    {
        /// <summary>Buy (`buy`) or sell `lots` lots of the resource `resource` (resources.json index) at the market of the player's bloc.</summary>
        public static string CheckMarketTrade(GameCatalog catalog, MarketSim sim, int factionIndex, int player, bool hasMarketBuilding, Budget budget,
                                              int resource, bool buy, int lots, out TradeQuote quote)
        {
            quote = default;
            var book = catalog.Trade;
            if (book == null) return "Trading is not available";
            var market = book.MarketOfFaction(factionIndex);
            if (market == null) return "Your bloc has no market";
            int tradable = book.TradableOf(resource);
            if (tradable < 0) return "That resource cannot be traded";
            if (!hasMarketBuilding) return "Required building missing: " + catalog.BuildingAt(market.buildingIndex).id;
            quote = sim.Quote(market, player, tradable, buy, lots);
            if (!quote.Ok) return quote.Error;
            int currency = CurrencyIndex(catalog);
            if (currency < 0) return "The game has no currency";
            if (buy) { if (budget.stock[currency] < quote.Total) return "Insufficient resources"; }
            else if (budget.stock[resource] < quote.Units) return "Insufficient resources";
            return null;
        }

        /// <summary>Starts (or plans) a caravan trip: `lots` lots of `resource` to a colony `distance` away, for one caravan of `caravanUnit` (a unit index).</summary>
        public static string CheckStartRoute(GameCatalog catalog, MarketSim sim, int factionIndex, int caravanUnit, bool colonyDiscovered, Budget budget,
                                             int colonyKind, int resource, int lots, float distance, int caravans = 1)
        {
            var book = catalog.Trade;
            if (book == null) return "Trading is not available";
            var cap = book.CaravanOf(caravanUnit);
            if (cap == null) return "That unit is not a trade caravan";
            if (book.MarketOfFaction(factionIndex) == null) return "Your bloc has no market";
            if (!colonyDiscovered) return "That trade colony has not been discovered";
            int tradable = book.TradableOf(resource);
            if (tradable < 0) return "That resource cannot be traded";
            if (lots < 1 || lots > book.MaxLots) return "Invalid amount";
            int units = lots * book.LotSize;
            string why = sim.CheckRoute(book.Kind(colonyKind), tradable, units, cap.capacity, distance);
            if (why != null) return why;
            if (budget.stock[resource] < units * Math.Max(1, caravans)) return "Insufficient resources";
            return null;
        }

        public static int CurrencyIndex(GameCatalog catalog)
        {
            for (int i = 0; i < catalog.Resources.Length; i++) if (catalog.Resources[i].IsTradeOnly) return i;
            return -1;
        }
    }

    /// <summary>The caravan's life as numbers a test can follow (pure): what it carries and what it brings home.</summary>
    public static class RouteStates
    {
        public const int None = 0, ToColony = 1, Selling = 2, Returning = 3;
    }
}
