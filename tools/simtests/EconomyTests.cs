using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Xunit;
using Zvezda.AI;

namespace Zvezda.SimTests
{
    public class EconomyMathTests
    {
        static readonly GameCatalog Catalog = Data.Real();
        static readonly JsonNode Snapshot = JsonNode.Parse(File.ReadAllText(Path.Combine(Data.Dir, "../../../../ai/tests/golden/balance_snapshot.json")));

        [Fact]
        public void Gathering_income_equals_the_python_mirror_the_ai_reports()
        {
            foreach (var s in Snapshot["gather_samples"].AsArray())
            {
                float got = EconomyMath.GatherPerMinute((int)s["amount"], (float)s["time"], (float)s["distance"], (float)s["speed"], (float)s["multiplier"]);
                Assert.Equal((double)s["per_minute"], got, 2);
            }
        }

        [Fact]
        public void Production_equals_the_python_mirror()
        {
            foreach (var s in Snapshot["production_samples"].AsArray())
            {
                var def = Catalog.Building((string)s["building"]);
                var p = def.produces.Single(x => x.resource == (string)s["resource"]);
                Assert.Equal((double)s["per_second"], EconomyMath.ProductionPerSecond(p, (int)s["workers"]), 5);
            }
        }

        [Fact]
        public void A_depot_beside_a_far_deposit_multiplies_the_income_of_the_workers_there()
        {
            var coal = Catalog.ResourceIndex("coal");
            var speed = Catalog.Unit("trudovik").speed;
            var farHome = new List<(float x, float z)> { (0f, 0f) };                    // only the headquarters, 30 away from the deposit
            var withDepot = new List<(float x, float z)> { (0f, 0f), (28f, 0f) };         // a depot 2 from the deposit
            float Income(List<(float x, float z)> dropOffs) => EconomyMath.IncomePerMinute(Catalog,
                Enumerable.Range(0, 4).Select(_ => new WorkerRoute { Resource = coal, Speed = speed, HarvestSpeedMultiplier = 1f, Distance = EconomyMath.NearestDistance(30f, 0f, dropOffs) }),
                new ProducerState[0])[coal];
            float before = Income(farHome), after = Income(withDepot);
            Assert.Equal(EconomyMath.GatherPerMinute(10, 2f, 30f, speed) * 4, before, 2);
            Assert.True(after > before * 3f, $"depot: {before:F0} -> {after:F0} per minute");
            Assert.Equal(2f, EconomyMath.NearestDistance(30f, 0f, withDepot), 3);
        }

        [Fact]
        public void Farms_produce_with_workers_up_to_their_limit_and_the_tax_office_without_any()
        {
            var farm = Catalog.Building("kolkhoz").index; var tax = Catalog.Building("party_committee").index;
            var grain = Catalog.ResourceIndex("grain"); var currency = Catalog.ResourceIndex("currency");
            float[] Income(params ProducerState[] ps) => EconomyMath.IncomePerMinute(Catalog, new WorkerRoute[0], ps);
            Assert.Equal(24f, Income(new ProducerState { BuildingType = farm, Workers = 0 })[grain], 3);          // 0.4/s alone
            Assert.Equal(216f, Income(new ProducerState { BuildingType = farm, Workers = 4 })[grain], 3);         // 0.4 + 4 x 0.8
            Assert.Equal(264f, Income(new ProducerState { BuildingType = farm, Workers = 9 })[grain], 3);         // a sixth worker adds nothing (the Kolkhoz takes five)
            Assert.Equal(432f, Income(new ProducerState { BuildingType = farm, Workers = 4 }, new ProducerState { BuildingType = farm, Workers = 4 })[grain], 3);
            var westFarm = Catalog.Building("farm").index;
            Assert.Equal(240f, Income(new ProducerState { BuildingType = westFarm, Workers = 5 })[grain], 3);     // 0.4 + 3 x 1.2: fewer hands, more per hand
            var tax1 = Income(new ProducerState { BuildingType = tax, Workers = 0 });
            Assert.Equal(24f, tax1[currency], 3);
            Assert.Equal(24f, Income(new ProducerState { BuildingType = tax, Workers = 5 })[currency], 3);       // workers cannot speed up taxes
            Assert.Equal(36f, Income(new ProducerState { BuildingType = Catalog.Building("stock_exchange").index })[currency], 3);   // the Western Stock Exchange
            Assert.Equal(0f, tax1[grain]);
        }

        [Fact]
        public void Income_adds_routes_and_producers_per_resource_and_ignores_unknown_ones()
        {
            var coal = Catalog.ResourceIndex("coal"); var steel = Catalog.ResourceIndex("steel");
            var routes = new[]
            {
                new WorkerRoute { Resource = coal, Distance = 10, Speed = 3.5f }, new WorkerRoute { Resource = coal, Distance = 10, Speed = 3.5f },
                new WorkerRoute { Resource = steel, Distance = 5, Speed = 3.5f }, new WorkerRoute { Resource = 99, Distance = 5, Speed = 3.5f }
            };
            var income = EconomyMath.IncomePerMinute(Catalog, routes, new ProducerState[0]);
            Assert.Equal(2 * EconomyMath.GatherPerMinute(10, 2f, 10, 3.5f), income[coal], 3);
            Assert.Equal(EconomyMath.GatherPerMinute(10, 2f, 5, 3.5f), income[steel], 3);
            Assert.Equal(0f, income[Catalog.ResourceIndex("oil")]);
        }

        [Fact]
        public void The_production_accumulator_loses_no_fraction_between_ticks()
        {
            var acc = new ProductionAccumulator();
            int total = 0;
            for (int i = 0; i < 1000; i++) total += acc.Add(0.4f, 0.02f);                 // 1000 ticks of 20 ms at 0.4 per second = 8 units
            Assert.InRange(total, 7, 8);
            var acc2 = new ProductionAccumulator();
            int sum = 0;
            for (int i = 0; i < 6000; i++) { int n = acc2.Add(3.6f, 0.02f); Assert.True(n >= 0 && n <= 1); sum += n; }
            Assert.InRange(sum, 431, 432);                                                // 120 seconds of a staffed farm
            Assert.Equal(0, new ProductionAccumulator().Add(0f, 5f));
            Assert.Equal(7, new ProductionAccumulator().Add(1.4f, 5f));                   // a long tick delivers all that is due at once
        }
    }

    public class EconomyDesignTests
    {
        static readonly GameCatalog Catalog = Data.Real();

        static IEnumerable<(string name, ResourceSet cost)> Items() =>
            Catalog.Units.Select(u => ("unit " + u.id, u.CostSet))
                   .Concat(Catalog.Buildings.Select(b => ("building " + b.id, b.CostSet)))
                   .Concat(Catalog.Techs.Select(t => ("technology " + t.id, t.CostSet)));

        static int Distinct(ResourceSet s) { int n = 0; for (int i = 0; i < s.Count; i++) if (s[i] > 0) n++; return n; }

        [Fact]
        public void No_item_asks_for_more_than_four_resources_and_none_for_all_six()
        {
            foreach (var (name, cost) in Items())
            {
                Assert.True(Distinct(cost) <= 4, name + " costs " + Distinct(cost) + " different resources");
                Assert.True(Distinct(cost) < Catalog.ResourceCount, name + " asks for every resource");
            }
        }

        [Fact]
        public void Every_resource_is_spent_somewhere_and_obtainable_in_the_way_its_kind_says()
        {
            var spent = new bool[Catalog.ResourceCount];
            foreach (var (_, cost) in Items()) for (int i = 0; i < cost.Count; i++) if (cost[i] > 0) spent[i] = true;
            Assert.All(Enumerable.Range(0, Catalog.ResourceCount), i => Assert.True(spent[i], Catalog.ResourceIds[i] + " is never spent"));
            foreach (var r in Catalog.Resources)
            {
                if (r.IsGathered) Assert.Contains(Catalog.Map.resourceNodes, n => n.type == r.id);
                if (r.IsProduced) Assert.Contains(Catalog.ProducersOf(r.index), b => b.buildable);
                if (r.IsTradeOnly) Assert.False(Catalog.IsWorkable(r.index));
            }
            Assert.DoesNotContain(Catalog.Map.resourceNodes, n => !Catalog.Resources[Catalog.ResourceIndex(n.type)].IsGathered);   // no deposit of grain or currency
        }

        [Fact]
        public void The_opening_needs_only_steel_coal_and_grain_and_rare_metals_are_for_late_items()
        {
            var steel = Catalog.ResourceIndex("steel"); var coal = Catalog.ResourceIndex("coal"); var grain = Catalog.ResourceIndex("grain"); var currency = Catalog.ResourceIndex("currency");
            // the East opens on steel, coal and grain only; most Western units also cost a little of the 100 currency everyone starts with
            var eastEarly = new[] { "unit trudovik", "unit red_guard", "unit bronebojshchik", "building kolkhoz", "building railway_depot", "building enlistment_office", "building heavy_foundry", "building kommunalka" };
            var westEarly = new[] { "unit laborer", "unit gi_rifleman", "unit bazooka_team", "building farm", "building trade_station", "building barracks", "building motor_pool", "building suburban_housing" };
            foreach (var (early, openers) in new[] { (eastEarly, new HashSet<int> { steel, coal, grain }), (westEarly, new HashSet<int> { steel, coal, grain, currency }) })
                foreach (var (name, cost) in Items().Where(i => early.Contains(i.name)))
                    for (int r = 0; r < cost.Count; r++) if (cost[r] > 0) Assert.True(openers.Contains(r), name + " needs " + Catalog.ResourceIds[r] + " in the opening");

            int rare = Catalog.ResourceIndex("rare_metals");
            foreach (var u in Catalog.Units.Where(u => u.CostSet[rare] > 0)) Assert.False(string.IsNullOrEmpty(u.requiresTech), u.id + " costs rare metals but is available from the start");
            foreach (var t in Catalog.Techs.Where(t => t.CostSet[rare] > 0)) Assert.Equal("tech", Catalog.Building(t.researchedAt).category);
            foreach (var b in Catalog.Buildings) Assert.Equal(0, b.CostSet[rare]);                          // no building needs the far veins
        }

        [Fact]
        public void The_starting_stock_buys_the_opening()
        {
            var stock = Catalog.StartingResources();
            Assert.True(stock.CanAfford(Catalog.Unit("trudovik").CostSet.Times(3)));       // three more workers right away
            var after = stock.Clone(); after.Spend(Catalog.Building("farm").CostSet);
            Assert.True(after.CanAfford(Catalog.Building("enlistment_office").CostSet));   // and a farm and a production building
            Assert.True(stock[Catalog.ResourceIndex("currency")] > 0);                     // the currency starts above zero
            Assert.Equal(0, stock[Catalog.ResourceIndex("rare_metals")]);
        }

        [Fact]
        public void Placement_is_symmetric_every_resource_is_equally_far_from_both_spawns()
        {
            var spawns = Catalog.Map.spawns;
            Assert.Equal(2, spawns.Length);
            foreach (var r in Catalog.Resources.Where(r => r.IsGathered))
            {
                List<double> Distances(SpawnDef s) => Catalog.Map.resourceNodes.Where(n => n.type == r.id)
                    .Select(n => Math.Round(Math.Sqrt((n.x - s.x) * (n.x - s.x) + (n.z - s.z) * (n.z - s.z)) * 1000.0) / 1000.0).OrderBy(d => d).ToList();
                Assert.Equal(Distances(spawns[0]), Distances(spawns[1]));
                Assert.Equal(Catalog.Map.resourceNodes.Where(n => n.type == r.id).Sum(n => n.amount) % 2, 0);
            }
        }

        [Fact]
        public void Rare_metals_are_few_and_far()
        {
            var rare = Catalog.Map.resourceNodes.Where(n => n.type == "rare_metals").ToList();
            Assert.InRange(rare.Count, 2, 6);
            var nearestOther = Catalog.Map.resourceNodes.Where(n => n.type != "rare_metals").ToList();
            foreach (var n in rare)
                foreach (var s in Catalog.Map.spawns)
                    Assert.True(Math.Sqrt((n.x - s.x) * (n.x - s.x) + (n.z - s.z) * (n.z - s.z)) >= 30, "a rare-metal vein is too close to a base");
            Assert.True(rare.Sum(n => n.amount) < Catalog.Map.resourceNodes.Where(n => n.type == "steel").Sum(n => n.amount));    // scarcer than steel
        }

        [Fact]
        public void The_currency_has_a_name_per_bloc_and_costs_say_it()
        {
            var cost = Catalog.Tech("five_year_plan").CostSet;
            Assert.Equal("200 steel, 150 coal, 100 oil, 50 Ruble", Catalog.Describe(cost, Catalog.Faction("east")));
            Assert.Equal("200 steel, 150 coal, 100 oil, 50 Dollar", Catalog.Describe(cost, Catalog.Faction("west")));
            Assert.Equal("200 steel, 150 coal, 100 oil, 50 Currency", Catalog.Describe(cost, null));
            int currency = Catalog.ResourceIndex("currency");
            Assert.Equal("RUB", Catalog.ResourceShortName(currency, Catalog.Faction("east")));
            Assert.Equal("USD", Catalog.ResourceShortName(currency, Catalog.Faction("west")));
            Assert.Equal("STEEL", Catalog.ResourceShortName(0, Catalog.Faction("west")));          // only the currency is renamed
            Assert.Equal("rare metals", Catalog.Describe(Catalog.Unit("t34").CostSet, null).Split(',').Last().Trim().Substring(3));
        }

        [Fact]
        public void The_currency_cannot_be_worked_so_a_plan_may_not_assign_workers_to_it()
        {
            var plan = new ActionPlan { summary = "s", confidence = 0.5f, actions = new List<AiAction> { new AiAction { action_type = "ASSIGN_WORKERS", resource = "currency", count = 2, reason = "r" } } };
            Assert.Contains(PlanValidator.Validate(plan, Catalog), e => e.Contains("resource: must be one of") && !e.Contains("currency,"));
            plan.actions[0].resource = "grain";
            Assert.Empty(PlanValidator.Validate(plan, Catalog));
            plan.actions[0].resource = "rare_metals";
            Assert.Empty(PlanValidator.Validate(plan, Catalog));
        }

        [Fact]
        public void The_computer_opponent_is_told_to_build_farms_and_to_work_them()
        {
            foreach (var id in new[] { "east_easy", "east_normal", "east_hard", "west_easy", "west_normal", "west_hard" })
            {
                var p = Data.Bot(id);
                Assert.Contains(p.structures, s => s.category == "farming");
                Assert.Contains(p.workerTargets, t => t.resource == "grain");
                Assert.All(p.workerTargets, t => Assert.True(Catalog.IsWorkable(Catalog.ResourceIndex(t.resource))));
            }
        }
    }
}
