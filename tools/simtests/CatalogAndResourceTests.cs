using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Xunit;

namespace Zvezda.SimTests
{
    public class ResourceSetTests
    {
        [Fact]
        public void Times_CanAfford_Spend_and_Describe_work_for_any_number_of_resources()
        {
            var cost = new ResourceSet(4); cost[0] = 20; cost[3] = 5;
            var stock = new ResourceSet(4); stock[0] = 60; stock[1] = 9; stock[3] = 14;
            Assert.True(stock.CanAfford(cost.Times(2)));          // 40 / 10
            Assert.False(stock.CanAfford(cost.Times(3)));         // 60 / 15 : the fourth resource is short
            stock.Spend(cost.Times(2));
            Assert.Equal("20 steel, 9 coal, 4 grain", stock.Describe(new[] { "steel", "coal", "oil", "grain" }));
            Assert.Equal("free", new ResourceSet(4).Describe(new[] { "a", "b", "c", "d" }));
        }

        [Fact]
        public void A_cost_naming_an_unknown_resource_is_an_error_not_free()
        {
            var list = new[] { new ResourceAmount { id = "uranium", amount = 5 } };
            var ex = Assert.Throws<InvalidOperationException>(() => ResourceSet.From(list, 3, id => Array.IndexOf(new[] { "steel", "coal", "oil" }, id), "unit x"));
            Assert.Contains("uranium", ex.Message);
        }

        [Fact]
        public void Clone_is_independent()
        {
            var a = new ResourceSet(3); a[1] = 7;
            var b = a.Clone(); b[1] = 1;
            Assert.Equal(7, a[1]);
            Assert.True(a.SameAs(a.Clone()));
        }
    }

    public class CatalogTests
    {
        [Fact]
        public void The_real_data_loads_with_the_shipped_content()
        {
            var c = Data.Real();
            Assert.Equal(new[] { "steel", "coal", "oil", "grain", "rare_metals", "currency" }, c.ResourceIds);
            Assert.Equal(24, c.Units.Length); Assert.Equal(21, c.Buildings.Length); Assert.Equal(10, c.Techs.Length);
            Assert.Equal("assembly", c.StartingBuilding().id);
            Assert.Equal("trudovik", c.StartingWorker().id);
            Assert.Equal("250/250/50/150/0/100", c.StartingResources().ToString());
        }

        [Fact]
        public void Every_cost_equals_the_recorded_balance_snapshot()
        {
            // tests/golden/balance_snapshot.json: recorded from the data by `python tests/golden/make_balance_snapshot.py`; a balance change is deliberate
            var golden = JsonNode.Parse(File.ReadAllText(Path.Combine(Data.Dir, "../../../../ai/tests/golden/balance_snapshot.json")))["costs"].AsObject();
            var c = Data.Real();
            Assert.Equal(55, golden.Count);
            foreach (var kv in golden)
            {
                var parts = kv.Key.Split(':');
                ResourceSet set = parts[0] == "unit" ? c.Unit(parts[1]).CostSet : parts[0] == "building" ? c.Building(parts[1]).CostSet : c.Tech(parts[1]).CostSet;
                foreach (var r in c.Resources)
                    Assert.True((int)kv.Value[r.id] == set[r.index], kv.Key + " " + r.id);
            }
        }

        [Fact]
        public void Roles_and_categories_are_present_and_drive_the_start()
        {
            var c = Data.Real();
            Assert.Equal(new[] { "worker", "militia", "line_infantry", "anti_armor", "engineer", "support", "scout", "armor", "tank_destroyer", "heavy_armor", "siege", "worker", "line_infantry", "anti_armor", "engineer", "healer", "support", "scout", "armor", "tank_destroyer", "heavy_armor", "siege", "trader", "trader" }, c.Units.Select(u => u.role).ToArray());
            Assert.Equal(new[] { "hq", "housing", "farming", "production", "production", "tech", "storage", "treasury", "vision", "defense", "hq", "housing", "farming", "production", "production", "tech", "market", "storage", "vision", "defense", "political" }, c.Buildings.Select(b => b.category).ToArray());
            Assert.True(c.Unit("trudovik").IsWorker && !c.Unit("t34").IsWorker);
            Assert.True(c.Unit("t34").HasTag("tank"));
        }

        [Fact]
        public void A_seventh_resource_and_eighteen_new_units_need_no_code()
        {
            var d = Data.ReadAll();
            Data.AddResource(d, "uranium", 75);
            var ids = Data.AddUnits(d, 18, "uranium");
            var c = Data.Build(d);
            Assert.Equal(7, c.ResourceCount);
            Assert.Equal(42, c.Units.Length);
            Assert.Equal("250/250/50/150/0/100/75", c.StartingResources().ToString());
            var unit = c.Unit(ids[17]);
            Assert.Equal(27, unit.CostSet[c.ResourceIndex("uranium")]);
            Assert.Equal(5, unit.CostSet[c.ResourceIndex("coal")]);
            Assert.Equal("5 coal, 27 uranium", c.Describe(unit.CostSet));
            Assert.Equal(41, unit.index);                                  // beyond the old limit of 15 unit types
        }

        [Fact]
        public void Data_that_outgrows_the_network_state_is_refused_loudly()
        {
            var d = Data.ReadAll();
            for (int i = 0; i < GameLimits.MaxResources; i++) Data.AddResource(d, "extra" + i, 1);   // 6 + 8 > MaxResources
            Assert.Contains("resources", Assert.Throws<InvalidOperationException>(() => Data.Build(d)).Message);

            d = Data.ReadAll();
            Data.AddTechs(d, GameLimits.MaxTechnologies);                                            // 4 + 256 > 256
            Assert.Contains("technologies", Assert.Throws<InvalidOperationException>(() => Data.Build(d)).Message);
        }

        [Fact]
        public void Sim_sources_do_not_reference_UnityEngine()
        {
            var sim = Path.GetFullPath(Path.Combine(Data.Dir, "../../Scripts/Sim"));
            foreach (var file in Directory.GetFiles(sim, "*.cs"))
                Assert.DoesNotContain("UnityEngine", File.ReadAllText(file));
            Assert.Contains("\"noEngineReferences\": true", File.ReadAllText(Path.Combine(sim, "Zvezda.Sim.asmdef")));
        }
    }
}
