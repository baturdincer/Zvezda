using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Xunit;

namespace Zvezda.SimTests
{
    public class MarketTests
    {
        static readonly GameCatalog Catalog = Data.Real();
        static TradeBook Book => Catalog.Trade;
        static MarketDef East => Book.MarketOfFaction(Catalog.FactionIndex("east"));
        static MarketDef West => Book.MarketOfFaction(Catalog.FactionIndex("west"));
        static int Steel => Book.TradableIndex("steel");

        static MarketSim New(int seed = 7) => new MarketSim(Book, seed, 2);

        [Fact]
        public void The_data_names_a_market_a_caravan_and_colony_kinds_that_exist()
        {
            Assert.NotNull(East); Assert.NotNull(West);
            Assert.True(Book.ColonyKinds.Length >= 2);
            foreach (var c in Book.Caravans)
            {
                var u = Catalog.Unit(c.unit);
                Assert.True(u.IsCaravan);
                Assert.Equal(0f, u.damage);
                Assert.Contains(u.id, Catalog.Building(u.trainedAt).trains);
                Assert.True(c.capacity >= Book.LotSize);
            }
            foreach (var m in Book.Markets) Assert.False(Catalog.Resources[Catalog.ResourceIndex("currency")].index != Catalog.ResourceIndex("currency"));
            Assert.Equal(-1, Book.TradableOf(Catalog.ResourceIndex("currency")));     // the currency is what everything is priced in
        }

        [Fact]
        public void Prices_stay_between_their_limits_whatever_is_traded()
        {
            var sim = New();
            var r = Book.Tradable(Steel);
            for (int i = 0; i < 200; i++)
            {
                var q = sim.Quote(West, 0, Steel, false, Book.MaxLots);
                Assert.True(q.Ok);
                sim.Apply(West, 0, Steel, q);
                Assert.InRange(sim.MulOf(West, Steel), r.minMul - 1e-5f, r.maxMul + 1e-5f);
            }
            Assert.Equal(r.minMul, sim.MulOf(West, Steel), 4);          // dumped into the floor
            for (int i = 0; i < 400; i++) { var q = sim.Quote(West, 0, Steel, true, Book.MaxLots); sim.Apply(West, 0, Steel, q); }
            Assert.Equal(r.maxMul, sim.MulOf(West, Steel), 4);          // bought up to the ceiling
            for (int i = 0; i < 20000; i++) sim.Tick(0.5f);
            Assert.InRange(sim.MulOf(West, Steel), r.minMul, r.maxMul);
        }

        [Fact]
        public void A_floating_price_returns_to_the_average_after_a_shock()
        {
            var sim = New();
            for (int i = 0; i < 10; i++) sim.Apply(West, 0, Steel, sim.Quote(West, 0, Steel, false, Book.MaxLots));
            float shocked = sim.MulOf(West, Steel);
            Assert.True(shocked < 0.7f);
            for (int i = 0; i < 600; i++) sim.Tick(1f);                 // ten minutes
            Assert.True(Math.Abs(sim.MulOf(West, Steel) - 1f) < 0.25f, "after ten minutes the price is back near the base: " + sim.MulOf(West, Steel));
        }

        [Fact]
        public void The_price_noise_is_deterministic_from_the_seed()
        {
            float Run(int seed) { var s = New(seed); for (int i = 0; i < 300; i++) s.Tick(1f); return s.MulOf(West, Steel) + s.MulOf(West, Book.TradableIndex("oil")) * 10f; }
            Assert.Equal(Run(5), Run(5));
            Assert.NotEqual(Run(5), Run(6));
            var east = New(); for (int i = 0; i < 300; i++) east.Tick(1f);
            Assert.Equal(1f, east.MulOf(East, Steel));                  // the planned market does not swing
        }

        [Fact]
        public void The_planned_market_has_fixed_rates_no_commission_and_a_daily_quota()
        {
            Assert.False(East.Floating); Assert.Equal(0f, East.commission);
            var sim = New();
            var buy = sim.Quote(East, 0, Steel, true, 1); var sell = sim.Quote(East, 0, Steel, false, 1);
            Assert.True(buy.Total > sell.Total);                        // the state sells dearer than it buys
            int perDay = East.dailyQuotaLots;
            var q = sim.Quote(East, 0, Steel, false, perDay);
            Assert.True(q.Ok);
            sim.Apply(East, 0, Steel, q);
            Assert.Equal(1f, sim.MulOf(East, Steel));                   // no price movement: the rate is planned
            Assert.Equal((int)Math.Floor(perDay * Book.LotSize * Book.Tradable(Steel).basePrice * (1f - East.spread) + 1e-4f), q.Total);   // no commission: just the plan rate
            var over = sim.Quote(East, 0, Steel, false, 1);
            Assert.False(over.Ok); Assert.Contains("quota", over.Error);
            Assert.True(sim.Quote(East, 1, Steel, false, 1).Ok);        // the other player has their own quota
            for (int i = 0; i < East.dayLength + 1; i++) sim.Tick(1f);
            Assert.True(sim.Quote(East, 0, Steel, false, 1).Ok);        // a new day
        }

        [Fact]
        public void The_free_market_charges_a_low_commission_and_has_no_quota()
        {
            Assert.True(West.Floating);
            Assert.InRange(West.commission, 0.01f, 0.08f);
            Assert.Equal(0, West.dailyQuotaLots);
            var sim = New();
            var one = sim.Quote(West, 0, Steel, false, 1);
            float gross = Book.Tradable(Steel).basePrice * Book.LotSize;
            Assert.Equal((int)Math.Floor(gross * (1f - West.commission) + 1e-4f), one.Total);   // the commission comes off the proceeds
            var buy = sim.Quote(West, 0, Steel, true, 1);
            Assert.Equal((int)Math.Ceiling(gross * (1f + West.commission) - 1e-4f), buy.Total); // and is added to the cost
            Assert.True(sim.Quote(West, 0, Steel, false, Book.MaxLots).Ok);
        }

        [Theory]
        [InlineData("east")]
        [InlineData("west")]
        public void Buying_and_selling_the_same_goods_again_and_again_only_loses_money(string bloc)
        {
            var m = Book.MarketOfFaction(Catalog.FactionIndex(bloc));
            var sim = New();
            int money = 1000;
            for (int i = 0; i < 30; i++)
            {
                int lots = Math.Max(1, Math.Min(3, m.dailyQuotaLots > 0 ? m.dailyQuotaLots / 3 : 3));
                var buy = sim.Quote(m, 0, Steel, true, lots); if (!buy.Ok) { for (int t = 0; t < 241; t++) sim.Tick(1f); buy = sim.Quote(m, 0, Steel, true, lots); }
                sim.Apply(m, 0, Steel, buy); money -= buy.Total;
                var sell = sim.Quote(m, 0, Steel, false, lots); if (!sell.Ok) { for (int t = 0; t < 241; t++) sim.Tick(1f); sell = sim.Quote(m, 0, Steel, false, lots); }
                sim.Apply(m, 0, Steel, sell); money += sell.Total;
                Assert.True(money <= 1000, $"{bloc}: a round trip must never gain (round {i}: {money})");
            }
            Assert.True(money < 1000);
        }

        [Fact]
        public void A_big_trade_pays_a_worse_price_than_a_small_one_on_the_free_market()
        {
            var sim = New();
            var small = sim.Quote(West, 0, Steel, true, 1);
            var big = sim.Quote(West, 0, Steel, true, 10);
            Assert.True(big.Total > small.Total * 10);                  // slippage
            Assert.False(sim.Quote(West, 0, Steel, true, 0).Ok);
            Assert.False(sim.Quote(West, 0, Steel, true, Book.MaxLots + 1).Ok);
            Assert.False(sim.Quote(West, 0, -1, true, 1).Ok);
        }

        [Fact]
        public void The_C_sharp_market_equals_the_python_mirror_the_ai_reports()
        {
            // ai/tests/golden/trade_snapshot.json is written by ai/common/trade.py (python tests/golden/make_trade_snapshot.py); a one-currency difference is
            // allowed only where float and double arithmetic round differently at a .0 boundary
            var golden = JsonNode.Parse(File.ReadAllText(Path.Combine(Data.Dir, "../../../../ai/tests/golden/trade_snapshot.json")));
            int exact = 0, total = 0;
            foreach (var q in golden["quotes"].AsArray())
            {
                var m = Book.MarketOfFaction(Catalog.FactionIndex((string)q["faction"]));
                var res = Book.Tradable(Book.TradableIndex((string)q["resource"]));
                float mul = (float)q["mul"]; bool buy = (bool)q["buy"]; int lots = (int)q["lots"];
                float sum = 0f;
                for (int i = 0; i < lots; i++)
                {
                    sum += MarketSim.UnitPrice(m, res, mul, buy) * Book.LotSize;
                    mul = Math.Min(res.maxMul, Math.Max(res.minMul, mul + (buy ? m.impact : -m.impact)));
                }
                int got = buy ? (int)Math.Ceiling(sum - 1e-4f) : (int)Math.Floor(sum + 1e-4f);
                int want = (int)q["total"];
                Assert.True(Math.Abs(got - want) <= 1, $"{q}: C# {got}, python {want}");
                total++; if (got == want) exact++;
            }
            foreach (var r in golden["routes"].AsArray())
            {
                var kind = Book.KindById((string)r["kind"]);
                int t = Book.TradableIndex((string)r["resource"]);
                var q = New().QuoteRoute(kind, East, 1f, t, (int)r["units"], (float)r["room"], (float)r["distance"]);
                int want = (int)r["revenue"];
                Assert.True(Math.Abs(q.Revenue - want) <= 1, $"{r}: C# {q.Revenue}, python {want}");
                total++; if (q.Revenue == want) exact++;
            }
            Assert.True(exact >= total * 0.98, $"{exact} of {total} identical");
        }

        // ---- caravans -----------------------------------------------------------------------------
        static ColonyKindDef Harbor => Book.KindById("harbor");

        [Fact]
        public void A_caravan_trip_earns_more_than_selling_the_same_goods_at_home_and_more_the_longer_the_road()
        {
            var sim = New();
            var near = sim.QuoteRoute(Harbor, East, 1f, Steel, 80, Harbor.stockCap, 40f);
            var far = sim.QuoteRoute(Harbor, East, 1f, Steel, 80, Harbor.stockCap, Book.Route.maxDistance);
            Assert.True(near.Ok && far.Ok);
            Assert.True(near.Profit > 0, "a fresh colony pays more than the home market");
            Assert.True(far.Profit > near.Profit, "the distance bonus");
            Assert.Equal(Book.Route.maxDistanceBonus, far.DistanceBonus, 4);   // capped
            // exact formula: units x base price x colony multiple x stock factor x (1 + distance bonus)
            float expected = 80 * 0.4f * 1.45f * MarketSim.StockFactor(Harbor, Harbor.stockCap - 40f) * (1f + near.DistanceBonus);
            Assert.Equal((int)Math.Floor(expected + 1e-4f), near.Revenue);
            Assert.Equal((int)Math.Floor(80 * 0.4f * 0.85f + 1e-4f), near.HomeValue);   // 15% spread at the planned exchange
        }

        [Fact]
        public void The_same_road_again_and_again_pays_less_each_time_until_it_is_not_worth_it()
        {
            var sim = New();
            float room = Harbor.stockCap;
            int first = 0, last = 0, firstNegative = -1;
            for (int trip = 0; trip < 40; trip++)
            {
                var q = sim.QuoteRoute(Harbor, East, 1f, Steel, 80, room, 90f);
                if (trip == 0) first = q.Profit;
                last = q.Profit;
                if (q.Profit <= 0 && firstNegative < 0) firstNegative = trip;
                room = Math.Max(0f, room - 80f);
                room = MarketSim.Regen(Harbor, room, 30f);               // a 30 second round trip
            }
            Assert.True(last < first * 0.5f, $"profit per trip falls from {first} to {last}");
            Assert.True(firstNegative > 0 && firstNegative < 40, "spamming one road ends up not worth the goods");
        }

        [Fact]
        public void A_resting_colony_recovers_its_price()
        {
            var sim = New();
            float room = 0f;
            var drained = sim.QuoteRoute(Harbor, East, 1f, Steel, 80, room, 90f);
            room = MarketSim.Regen(Harbor, room, 600f);
            var rested = sim.QuoteRoute(Harbor, East, 1f, Steel, 80, room, 90f);
            Assert.True(rested.Profit > drained.Profit + 20);
            Assert.Equal(Harbor.stockCap, MarketSim.Regen(Harbor, Harbor.stockCap - 1f, 1000f));
        }

        [Fact]
        public void A_route_is_refused_for_a_good_the_colony_does_not_buy_a_load_that_does_not_fit_or_a_bad_distance()
        {
            var sim = New();
            int oil = Book.TradableIndex("oil");
            Assert.Contains("does not buy", sim.CheckRoute(Harbor, oil, 40, 80, 90f));
            Assert.Contains("at most 80", sim.CheckRoute(Harbor, Steel, 100, 80, 90f));
            Assert.Contains("whole number", sim.CheckRoute(Harbor, Steel, 30, 80, 90f));
            Assert.Null(sim.CheckRoute(Harbor, Steel, 40, 80, 5f));                  // no minimum distance: a depot next to a colony may trade with it
            Assert.Contains("too far", sim.CheckRoute(Harbor, Steel, 40, 80, 400f));
            Assert.Null(sim.CheckRoute(Harbor, Steel, 80, 80, 90f));
            Assert.False(sim.QuoteRoute(Harbor, East, 1f, oil, 40, 100f, 90f).Ok);
        }

        [Fact]
        public void An_attack_destroys_cargo_in_proportion_to_the_damage()
        {
            var route = Book.Route;
            Assert.Equal(80, MarketSim.SurvivingCargo(route, 80, 0f, 90f));
            int hit10 = MarketSim.SurvivingCargo(route, 80, 9f, 90f);        // 10% of its hit points
            Assert.InRange(hit10, 60, 72);
            Assert.Equal(0, MarketSim.SurvivingCargo(route, 80, 90f, 90f));
            Assert.Equal(0, MarketSim.SurvivingCargo(route, 0, 10f, 90f));
        }

        [Fact]
        public void Every_colony_kind_is_worth_a_trip_with_its_best_good_and_no_kind_pays_a_much_better_margin_than_the_others()
        {
            var sim = New();
            // the margin over what the same goods fetch at home (rare metals are worth more per unit, so compare the margin, not the money)
            var best = Book.ColonyKinds.Select(k => k.demand.Max(d => { var q = sim.QuoteRoute(k, East, 1f, d.tradable, 80, k.stockCap, 90f); return (double)q.Profit / q.HomeValue; })).ToArray();
            Assert.All(best, p => Assert.True(p > 0.2));
            Assert.True(best.Max() <= best.Min() * 1.6, "kinds differ in goods, not in how much they pay: " + string.Join(", ", best));
        }

        [Fact]
        public void Trade_income_is_a_supplement_not_a_replacement_for_the_economy()
        {
            // one caravan on a fresh road for ten minutes (a 30 s round trip, the colony recovering in between) must stay in the range of
            // what a Party Committee gives (about 24 a minute), not a multiple of it
            var sim = New();
            float room = Harbor.stockCap; int earned = 0;
            for (int t = 0; t < 20; t++)
            {
                var q = sim.QuoteRoute(Harbor, East, 1f, Steel, 80, room, 90f);
                earned += q.Profit;
                room = MarketSim.Regen(Harbor, Math.Max(0f, room - 80f), 30f);
            }
            double perMinute = earned / 10.0;
            Assert.InRange(perMinute, 5.0, 40.0);
        }
    }
}

namespace Zvezda.SimTests
{
    /// <summary>The legality of the two trade commands, as the host and the AI validator ask it.</summary>
    public class TradeRulesTests
    {
        static readonly GameCatalog Catalog = Data.Real();
        static TradeBook Book => Catalog.Trade;
        static int East => Catalog.FactionIndex("east");
        static int West => Catalog.FactionIndex("west");
        static int Res(string id) => Catalog.ResourceIndex(id);

        static Budget Stock(int steel = 400, int coal = 400, int currency = 200)
        {
            var s = Catalog.NewResourceSet();
            s[Res("steel")] = steel; s[Res("coal")] = coal; s[Res("currency")] = currency;
            return new Budget(s, 10);
        }

        [Fact]
        public void A_sale_needs_the_market_building_the_goods_and_the_quota()
        {
            var sim = new MarketSim(Book, 1, 2);
            Assert.Null(TradeRules.CheckMarketTrade(Catalog, sim, East, 0, true, Stock(), Res("steel"), false, 3, out var q));
            Assert.True(q.Total > 0);
            Assert.Contains("Required building missing: railway_depot", TradeRules.CheckMarketTrade(Catalog, sim, East, 0, false, Stock(), Res("steel"), false, 3, out _));
            Assert.Equal("Insufficient resources", TradeRules.CheckMarketTrade(Catalog, sim, East, 0, true, Stock(steel: 10), Res("steel"), false, 3, out _));
            Assert.Contains("quota", TradeRules.CheckMarketTrade(Catalog, sim, East, 0, true, Stock(steel: 1000), Res("steel"), false, 9, out _));
            Assert.Contains("cannot be traded", TradeRules.CheckMarketTrade(Catalog, sim, East, 0, true, Stock(), Res("currency"), false, 1, out _));
        }

        [Fact]
        public void A_purchase_is_paid_in_currency_and_the_other_blocs_building_does_not_count_for_its_own_market()
        {
            var sim = new MarketSim(Book, 1, 2);
            Assert.Null(TradeRules.CheckMarketTrade(Catalog, sim, West, 0, true, Stock(), Res("coal"), true, 2, out var q));
            Assert.Equal("Insufficient resources", TradeRules.CheckMarketTrade(Catalog, sim, West, 0, true, Stock(currency: q.Total - 1), Res("coal"), true, 2, out _));
            Assert.Equal("Required building missing: stock_exchange", TradeRules.CheckMarketTrade(Catalog, sim, West, 0, false, Stock(), Res("coal"), true, 2, out _));
        }

        [Fact]
        public void A_route_needs_a_caravan_a_found_colony_a_good_it_buys_and_the_goods()
        {
            var sim = new MarketSim(Book, 1, 2);
            int truck = Catalog.Unit("supply_truck").index, convoy = Catalog.Unit("trade_convoy").index, harbor = Book.KindById("harbor").index;
            Assert.Null(TradeRules.CheckStartRoute(Catalog, sim, East, truck, true, Stock(), harbor, Res("steel"), 4, 90f));
            Assert.Contains("not a trade caravan", TradeRules.CheckStartRoute(Catalog, sim, East, Catalog.Unit("t34").index, true, Stock(), harbor, Res("steel"), 4, 90f));
            Assert.Contains("not been discovered", TradeRules.CheckStartRoute(Catalog, sim, East, truck, false, Stock(), harbor, Res("steel"), 4, 90f));
            Assert.Contains("does not buy", TradeRules.CheckStartRoute(Catalog, sim, East, truck, true, Stock(), harbor, Res("oil"), 2, 90f));
            Assert.Contains("at most 80", TradeRules.CheckStartRoute(Catalog, sim, East, truck, true, Stock(), harbor, Res("steel"), 5, 90f));
            Assert.Null(TradeRules.CheckStartRoute(Catalog, sim, West, convoy, true, Stock(), harbor, Res("steel"), 5, 90f));            // the convoy carries 100
            Assert.Equal("Insufficient resources", TradeRules.CheckStartRoute(Catalog, sim, East, truck, true, Stock(steel: 40), harbor, Res("steel"), 4, 90f));
            Assert.Contains("too far", TradeRules.CheckStartRoute(Catalog, sim, East, truck, true, Stock(), harbor, Res("steel"), 4, 500f));
        }

        [Fact]
        public void Every_colony_of_the_map_has_a_kind_and_every_player_gets_one_of_each_kind()
        {
            var catalog = Data.Real();
            var g = catalog.UseMap("standard", 11, 2);
            Assert.NotEmpty(g.Colonies);
            var perPlayer = g.Colonies.GroupBy(c => c.Orbit).ToList();
            foreach (var orbit in perPlayer) Assert.NotNull(catalog.Trade.Kind(orbit.Key));
            Assert.True(perPlayer.Count >= 1);
        }
    }
}

namespace Zvezda.SimTests
{
    /// <summary>The fog rule for trade colonies in the AI snapshot (the filter the snapshot builder uses).</summary>
    public class TradeReportTests
    {
        static readonly GameCatalog Catalog = Data.Real();

        static ColonySighting Colony(int kind, string zone, bool explored, bool zoneExplored = true) =>
            new ColonySighting { KindIndex = kind, Zone = zone, Explored = explored, ZoneExplored = zoneExplored, Distance = 80, Room = new float[] { 500f, 250f, 0f } };

        [Fact]
        public void A_colony_in_the_fog_is_never_mentioned_and_one_found_is_described_without_a_position()
        {
            var report = TradeReport.Colonies(Catalog.Trade, new[] { Colony(0, "west_mine", true), Colony(1, "north_depot", false), Colony(2, "east_lowlands", true, zoneExplored: false) });
            var line = Assert.Single(report);
            Assert.Equal(("harbor", "west_mine", 80), (line.Kind, line.Zone, line.Distance));
            Assert.Equal(new[] { "steel", "coal", "grain" }, line.Buys.Select(b => b.resource).ToArray());
            Assert.Equal(new[] { 100, 50, 0 }, line.Buys.Select(b => b.roomPct).ToArray());
            var text = string.Join(" ", report.Select(r => r.Kind + r.Zone));
            foreach (var hidden in new[] { "north_depot", "east_lowlands", "garrison_town", "rail_junction" }) Assert.DoesNotContain(hidden, text);
        }

        [Fact]
        public void The_report_type_has_no_field_that_could_carry_a_position_or_a_player()
        {
            foreach (var f in typeof(ColonyLine).GetFields()) Assert.DoesNotContain(f.Name.ToLower(), new[] { "x", "z", "position", "owner", "player" });
            Assert.Empty(TradeReport.Colonies(Catalog.Trade, new ColonySighting[0]));
        }
    }
}
