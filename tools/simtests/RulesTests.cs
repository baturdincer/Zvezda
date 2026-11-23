using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Xunit;

namespace Zvezda.SimTests
{
    public class RulesTests
    {
        static readonly GameCatalog Catalog = Data.Real();

        /// <summary>A budget with the given steel, coal and oil; grain, rare metals and currency are plentiful so the tests below are about what they name.</summary>
        static Budget Stock(int steel, int coal, int oil, int popFree)
        {
            var s = Catalog.NewResourceSet(); s[0] = steel; s[1] = coal; s[2] = oil;
            for (int i = 3; i < s.Count; i++) s[i] = 999;
            return new Budget(s, popFree);
        }

        static FakeWorld WorldWith(params string[] buildings)
        {
            var w = new FakeWorld();
            foreach (var b in buildings) w.Buildings.Add((0, b));
            return w;
        }

        [Fact]
        public void Train_checks_building_technology_resources_and_population_in_that_order()
        {
            var t34 = Catalog.Unit("t34");                             // heavy foundry + five_year_plan, 200 total
            Assert.Equal("Required building missing: heavy_foundry", Rules.CheckTrain(Catalog, WorldWith("assembly"), 0, Stock(999, 999, 999, 99), t34, 1));
            var world = WorldWith("assembly", "heavy_foundry");
            Assert.Equal("Required technology missing: five_year_plan", Rules.CheckTrain(Catalog, world, 0, Stock(999, 999, 999, 99), t34, 1));
            world.Techs.Add((0, Catalog.Tech("five_year_plan").index));
            Assert.Null(Rules.CheckTrain(Catalog, world, 0, Stock(999, 999, 999, 99), t34, 1));
            Assert.Equal("Insufficient resources", Rules.CheckTrain(Catalog, world, 0, Stock(0, 0, 0, 99), t34, 1));
            Assert.Equal("Population cap exceeded", Rules.CheckTrain(Catalog, world, 0, Stock(999, 999, 999, 1), t34, 2));
            Assert.Equal("Invalid count", Rules.CheckTrain(Catalog, world, 0, Stock(999, 999, 999, 99), t34, 0));
            Assert.Equal("Invalid count", Rules.CheckTrain(Catalog, world, 0, Stock(999, 999, 999, 99), t34, GameLimits.MaxTrainCount + 1));
            Assert.Equal("Unknown unit type", Rules.CheckTrain(Catalog, world, 0, Stock(1, 1, 1, 1), null, 1));
        }

        [Fact]
        public void Another_players_buildings_and_technologies_do_not_count()
        {
            var world = new FakeWorld();
            world.Buildings.Add((1, "enlistment_office")); world.Techs.Add((1, Catalog.Tech("five_year_plan").index));
            Assert.Equal("Required building missing: enlistment_office", Rules.CheckTrain(Catalog, world, 0, Stock(999, 999, 999, 9), Catalog.Unit("red_guard"), 1));
            Assert.Null(Rules.CheckTrain(Catalog, world, 1, Stock(999, 999, 999, 9), Catalog.Unit("red_guard"), 1));
        }

        [Fact]
        public void Build_and_research_checks()
        {
            Assert.Equal("Building type is not buildable", Rules.CheckBuild(Catalog, WorldWith(), 0, Stock(999, 999, 999, 0), Catalog.Building("assembly")));
            Assert.Equal("Required building missing: assembly", Rules.CheckBuild(Catalog, WorldWith(), 0, Stock(999, 999, 999, 0), Catalog.Building("heavy_foundry")));
            Assert.Equal("Insufficient resources", Rules.CheckBuild(Catalog, WorldWith("assembly"), 0, Stock(0, 0, 0, 0), Catalog.Building("heavy_foundry")));
            Assert.Null(Rules.CheckBuild(Catalog, WorldWith("assembly"), 0, Stock(150, 50, 0, 0), Catalog.Building("heavy_foundry")));

            var w = WorldWith("assembly", "heavy_foundry", "design_bureau");
            var sloped = Catalog.Tech("sloped_armor");
            Assert.Equal("Required technology missing: five_year_plan", Rules.CheckResearch(Catalog, w, 0, Stock(999, 999, 999, 0), sloped));
            w.Researching.Add((0, Catalog.Tech("five_year_plan").index));
            Assert.Equal("Technology already being researched", Rules.CheckResearch(Catalog, w, 0, Stock(999, 999, 999, 0), Catalog.Tech("five_year_plan")));
            w.Researching.Clear(); w.Techs.Add((0, Catalog.Tech("five_year_plan").index));
            Assert.Equal("Technology already researched", Rules.CheckResearch(Catalog, w, 0, Stock(999, 999, 999, 0), Catalog.Tech("five_year_plan")));
            Assert.Null(Rules.CheckResearch(Catalog, w, 0, Stock(999, 999, 999, 0), sloped));
        }

        [Fact]
        public void A_unit_that_costs_a_new_resource_is_blocked_until_the_player_has_it()
        {
            var d = Data.ReadAll(); Data.AddResource(d, "uranium", 0);
            var id = Data.AddUnits(d, 1, "uranium")[0];
            var c = Data.Build(d);
            var unit = c.Unit(id);                                      // 10 uranium + 5 coal
            var world = WorldWith("assembly", "heavy_foundry", "enlistment_office");
            var poor = new Budget(c.NewResourceSet(), 9); poor.stock[1] = 500;
            Assert.Equal("Insufficient resources", Rules.CheckTrain(c, world, 0, poor, unit, 1));
            var rich = new Budget(c.NewResourceSet(), 9); rich.stock[1] = 500; rich.stock[c.ResourceIndex("uranium")] = 10;
            Assert.Null(Rules.CheckTrain(c, world, 0, rich, unit, 1));
            Assert.Equal("Insufficient resources", Rules.CheckTrain(c, world, 0, rich, unit, 2));
        }

        [Fact]
        public void Rules_agree_with_the_recorded_results_of_the_python_precheck()
        {
            // 36 recorded (snapshot, plan) cases (ai/tests/golden/balance_snapshot.json). The Python pre-check also covers things outside
            // Rules (zones, workers, movement); for the purchases that Rules covers, its ok/not-ok must be what the C# rules say.
            var golden = JsonNode.Parse(File.ReadAllText(Path.Combine(Data.Dir, "../../../../ai/tests/golden/balance_snapshot.json")));
            var outsideRules = new[] { "No Trudovik available to build", "Target zone has not been explored" };
            int compared = 0;
            foreach (var cs in golden["cases"].AsArray())
            {
                var snap = golden["snapshots"][(string)cs["fixture"]];
                var world = new FakeWorld { Faction = (string)snap["faction"] };
                foreach (var b in snap["own_buildings"].AsArray()) if (!(bool)b["under_construction"]) world.Buildings.Add((0, (string)b["type"]));
                foreach (var t in snap["researched_tech"].AsArray()) world.Techs.Add((0, Catalog.Tech((string)t).index));
                foreach (var r in snap["researching"].AsArray()) world.Researching.Add((0, Catalog.Tech((string)r["tech"]).index));
                var stock = Catalog.NewResourceSet();
                foreach (var e in snap["resources"].AsArray()) stock[Catalog.ResourceIndex((string)e["id"])] = (int)e["amount"];
                var budget = new Budget(stock, (int)snap["population_cap"] - (int)snap["population"]);

                var actions = cs["actions"].AsArray();
                var recorded = cs["precheck"].AsArray();
                for (int i = 0; i < actions.Count; i++)
                {
                    var a = actions[i]; string kind = (string)a["action_type"];
                    string error;
                    if (kind == "TRAIN_UNIT")
                    {
                        var unit = Catalog.Unit((string)a["unit_type"]); int n = (int)a["count"];
                        error = Rules.CheckTrain(Catalog, world, 0, budget, unit, n);
                        if (error == null) { budget.Spend(unit.CostSet.Times(n)); budget.popFree -= unit.population * n; }
                    }
                    else if (kind == "BUILD")
                    {
                        var def = Catalog.Building((string)a["building_type"]);
                        error = Rules.CheckBuild(Catalog, world, 0, budget, def);
                        if (error == null && (int)snap["workers"]["total"] < 1) continue;
                        if (error == null) budget.Spend(def.CostSet);
                    }
                    else if (kind == "RESEARCH")
                    {
                        var tech = Catalog.Tech((string)a["tech_id"]);
                        error = Rules.CheckResearch(Catalog, world, 0, budget, tech);
                        if (error == null) { budget.Spend(tech.CostSet); world.Researching.Add((0, tech.index)); }
                    }
                    else continue;                                       // MOVE_GROUP / ASSIGN_WORKERS are not Rules
                    bool recordedOk = (bool)recorded[i]["ok"];
                    string recordedReason = (string)recorded[i]["reason"];
                    if (outsideRules.Contains(recordedReason)) continue;
                    Assert.True(recordedOk == (error == null), $"{(string)cs["fixture"]}/{(string)cs["plan"]} action {i} ({kind}): python '{recordedReason}' vs C# '{error}'");
                    compared++;
                }
            }
            Assert.True(compared >= 50, "compared only " + compared);
        }
    }

    public class MatchRulesTests
    {
        [Fact]
        public void Two_players_the_survivor_wins()
        {
            Assert.Equal(1, MatchRules.Winner(new[] { true, false }));
            Assert.Equal(MatchRules.Undecided, MatchRules.Winner(new[] { false, false }));
            Assert.Equal(MatchRules.Draw, MatchRules.Winner(new[] { true, true }));
        }

        [Fact]
        public void With_eight_players_the_match_goes_on_until_one_is_left()
        {
            var defeated = new bool[GameLimits.MaxPlayers];
            for (int i = 0; i < 6; i++) { defeated[i] = true; Assert.Equal(MatchRules.Undecided, MatchRules.Winner(defeated)); }
            defeated[6] = true;
            Assert.Equal(7, MatchRules.Winner(defeated));
        }
    }
}
