using System;
using System.Linq;
using Xunit;

namespace Zvezda.SimTests
{
    /// <summary>Phase 8a: the shared support mechanics (repair, heal, aura, capture, demolish), their commands and the bloc filter - pure logic.</summary>
    public class SupportTests
    {
        static readonly GameCatalog Catalog = Data.Real();

        static UnitDef Unit(params AbilityDef[] abilities) => new UnitDef { id = "x", armorClass = "infantry", abilities = abilities };
        static AbilityDef Repair(params string[] targets) => new AbilityDef { kind = AbilityKinds.Repair, rate = 10, range = 2, targets = targets };
        static AbilityDef Heal() => new AbilityDef { kind = AbilityKinds.Heal, rate = 5, range = 3, targets = new[] { "infantry", "at_infantry" } };
        static AbilityDef Capture() => new AbilityDef { kind = AbilityKinds.Capture, rate = 4, range = 2 };
        static AbilityDef Aura(string stat, float value, float range = 8, params string[] targets) => new AbilityDef { kind = AbilityKinds.Aura, stat = stat, value = value, range = range, targets = targets };

        static SupportTarget Building(int owner, float hp, float maxHp = 100, bool completed = true, bool hq = false) =>
            new SupportTarget { exists = true, isBuilding = true, completed = completed, isHq = hq, owner = owner, armorClass = "building", hp = hp, maxHp = maxHp, cost = Catalog.NewResourceSet() };
        static SupportTarget Soldier(int owner, float hp, float maxHp = 100, string cls = "infantry") =>
            new SupportTarget { exists = true, owner = owner, armorClass = cls, hp = hp, maxHp = maxHp, cost = Catalog.NewResourceSet() };

        // ---- commands -------------------------------------------------------------------------------
        [Theory]
        [InlineData(CommandKind.Repair)] [InlineData(CommandKind.Heal)] [InlineData(CommandKind.Capture)] [InlineData(CommandKind.Demolish)]
        public void New_commands_survive_the_wire(CommandKind kind)
        {
            var c = new GameCommand { Kind = kind, A = 42, Ids = new[] { 3, 4 } };
            Assert.True(GameCommand.TryDecode(c.Encode(), out var back));
            Assert.Equal(kind, back.Kind);
            Assert.Equal(42, back.A);
            Assert.Equal(new[] { 3, 4 }, back.Ids);
        }

        [Fact]
        public void A_kind_past_the_last_command_is_still_rejected()
        {
            Assert.False(GameCommand.TryDecode("14|1|0|0|0.0|0.0|", out _));
            Assert.False(GameCommand.TryDecode("0|1|0|0|0.0|0.0|", out _));
        }

        // ---- repair / heal ---------------------------------------------------------------------------
        [Fact]
        public void Repair_needs_the_ability_an_own_hurt_finished_target_of_a_class_it_handles()
        {
            var engineer = Unit(Repair("building", "vehicle"));
            Assert.Null(SupportRules.CheckRepair(engineer, 0, Building(0, 50)));
            Assert.NotNull(SupportRules.CheckRepair(Unit(), 0, Building(0, 50)));                  // no ability
            Assert.NotNull(SupportRules.CheckRepair(engineer, 0, Building(1, 50)));                // not yours
            Assert.NotNull(SupportRules.CheckRepair(engineer, 0, Building(0, 100)));               // full health
            Assert.NotNull(SupportRules.CheckRepair(engineer, 0, Building(0, 50, completed: false)));
            Assert.NotNull(SupportRules.CheckRepair(engineer, 0, Soldier(0, 50)));                 // infantry is not a vehicle
            Assert.NotNull(SupportRules.CheckRepair(engineer, 0, default));                        // nothing there
        }

        [Fact]
        public void Heal_works_on_own_infantry_only_and_not_on_buildings()
        {
            var medic = Unit(Heal());
            Assert.Null(SupportRules.CheckHeal(medic, 0, Soldier(0, 10)));
            Assert.NotNull(SupportRules.CheckHeal(medic, 0, Soldier(1, 10)));
            Assert.NotNull(SupportRules.CheckHeal(medic, 0, Soldier(0, 100)));
            Assert.NotNull(SupportRules.CheckHeal(medic, 0, Soldier(0, 10, cls: "vehicle")));
            Assert.NotNull(SupportRules.CheckHeal(medic, 0, Building(0, 10)));
        }

        [Fact]
        public void An_empty_target_list_means_everything()
        {
            var open = Unit(new AbilityDef { kind = AbilityKinds.Repair, rate = 1, range = 1 });
            Assert.Null(SupportRules.CheckRepair(open, 0, Soldier(0, 1, cls: "vehicle")));
        }

        [Fact]
        public void The_repair_bill_totals_the_repair_share_of_the_price_and_loses_nothing_to_rounding()
        {
            var price = Catalog.NewResourceSet(); price[0] = 120; price[2] = 80;
            var bill = new RepairBill();
            var paid = Catalog.NewResourceSet();
            for (int i = 0; i < 200; i++) paid.Add(bill.Add(price, 0.5f, 100f));       // 200 x 0.5 = 100 of 100 hp: a full repair
            Assert.Equal((int)Math.Floor(120 * SupportRules.RepairCostFraction + 1e-6), paid[0]);
            Assert.Equal((int)Math.Floor(80 * SupportRules.RepairCostFraction + 1e-6), paid[2]);
            Assert.Equal(0, paid[1]);
        }

        [Fact]
        public void A_small_repair_step_often_costs_nothing_yet_but_never_goes_negative()
        {
            var price = Catalog.NewResourceSet(); price[0] = 100;
            var step = new RepairBill().Add(price, 1f, 100f);
            Assert.True(step[0] >= 0 && step[0] <= 1);
        }

        // ---- capture ---------------------------------------------------------------------------------
        [Fact]
        public void Only_a_finished_enemy_building_below_half_health_that_is_not_a_headquarters_can_be_captured()
        {
            var squad = Unit(Capture());
            Assert.Null(SupportRules.CheckCapture(squad, 0, Building(1, 40)));
            Assert.Null(SupportRules.CheckCapture(squad, 0, Building(-1, 40)));                    // neutral too
            Assert.NotNull(SupportRules.CheckCapture(squad, 0, Building(1, 60)));                  // too healthy
            Assert.NotNull(SupportRules.CheckCapture(squad, 0, Building(0, 40)));                  // already yours
            Assert.NotNull(SupportRules.CheckCapture(squad, 0, Building(1, 40, completed: false)));
            Assert.NotNull(SupportRules.CheckCapture(squad, 0, Building(1, 40, hq: true)));
            Assert.NotNull(SupportRules.CheckCapture(squad, 0, Soldier(1, 10)));
            Assert.NotNull(SupportRules.CheckCapture(Unit(), 0, Building(1, 40)));
        }

        [Fact]
        public void Capture_progress_grows_with_more_capturers_and_falls_back_when_they_leave()
        {
            float one = 0f, three = 0f;
            for (int i = 0; i < 20; i++) { one = SupportRules.CaptureStep(one, 500, 4, 0.1f); three = SupportRules.CaptureStep(three, 500, 12, 0.1f); }
            Assert.True(three > one * 2.9f && one > 0f);
            Assert.True(SupportRules.CaptureStep(0.5f, 500, 0, 1f) < 0.5f);
            Assert.Equal(0f, SupportRules.CaptureStep(0.01f, 500, 0, 10f));
            Assert.Equal(1f, SupportRules.CaptureStep(0.99f, 500, 1000, 10f));
        }

        [Fact]
        public void A_sturdier_building_takes_longer_to_capture()
        {
            Assert.True(SupportRules.CapturePoints(2000) > SupportRules.CapturePoints(400));
        }

        // ---- demolish --------------------------------------------------------------------------------
        [Fact]
        public void Demolish_is_for_the_owner_and_never_for_the_headquarters()
        {
            Assert.Null(SupportRules.CheckDemolish(0, Building(0, 100)));
            Assert.Null(SupportRules.CheckDemolish(0, Building(0, 10, completed: false)));
            Assert.NotNull(SupportRules.CheckDemolish(0, Building(1, 100)));
            Assert.NotNull(SupportRules.CheckDemolish(0, Building(0, 100, hq: true)));
            Assert.NotNull(SupportRules.CheckDemolish(0, Soldier(0, 100)));
            Assert.NotNull(SupportRules.CheckDemolish(0, default));
        }

        [Fact]
        public void The_demolish_refund_is_a_part_of_the_price_and_a_cancelled_site_returns_more()
        {
            var cost = Catalog.NewResourceSet(); cost[0] = 100; cost[1] = 55; cost[2] = 1;
            var done = SupportRules.DemolishRefundFor(cost, true);
            var site = SupportRules.DemolishRefundFor(cost, false);
            Assert.Equal(40, done[0]);
            Assert.Equal(22, done[1]);
            Assert.Equal(0, done[2]);                       // whole units, rounded down
            Assert.Equal(75, site[0]);
            Assert.True(site[1] > done[1]);
        }

        // ---- aura ------------------------------------------------------------------------------------
        [Fact]
        public void Aura_bonuses_of_one_stat_take_the_best_and_do_not_stack()
        {
            var sources = new[] { Unit(Aura("damage", 0.10f)), Unit(Aura("damage", 0.15f)), Unit(Aura("speed", 0.50f)) };
            var near = new[] { 1f, 2f, 3f };
            Assert.Equal(0.15f, SupportRules.AuraValue(sources, near, "damage", "infantry"));
            Assert.Equal(0.50f, SupportRules.AuraValue(sources, near, "speed", "infantry"));
            Assert.Equal(0f, SupportRules.AuraValue(sources, near, "armor", "infantry"));
        }

        [Fact]
        public void An_aura_reaches_only_its_range_and_only_its_target_classes()
        {
            var commissar = new[] { Unit(Aura("damage", 0.2f, range: 6, targets: new[] { "infantry" })) };
            Assert.Equal(0.2f, SupportRules.AuraValue(commissar, new[] { 6f }, "damage", "infantry"));
            Assert.Equal(0f, SupportRules.AuraValue(commissar, new[] { 6.1f }, "damage", "infantry"));
            Assert.Equal(0f, SupportRules.AuraValue(commissar, new[] { 1f }, "damage", "vehicle"));
        }

        // ---- blocs -----------------------------------------------------------------------------------
        [Fact]
        public void Content_for_one_bloc_is_hidden_from_the_other_and_shared_content_is_for_everyone()
        {
            Assert.True(Rules.IsAvailable("any", "east"));
            Assert.True(Rules.IsAvailable(null, "west"));
            Assert.True(Rules.IsAvailable("east", "east"));
            Assert.False(Rules.IsAvailable("east", "west"));
            Assert.True(Rules.IsAvailable("east", null));            // unknown bloc: filter off
        }

        [Fact]
        public void Training_building_and_researching_are_refused_across_blocs()
        {
            var docs = Data.ReadAll();
            foreach (var u in docs.Units["units"].AsArray().Where(n => n["id"].ToString() == "t34")) u["faction"] = "east";
            foreach (var b in docs.Buildings["buildings"].AsArray().Where(n => n["id"].ToString() == "farm")) b["faction"] = "east";
            foreach (var t in docs.Techs["technologies"].AsArray().Where(n => n["id"].ToString() == "ap_rounds")) t["faction"] = "east";
            var catalog = Data.Build(docs);
            var rich = catalog.NewResourceSet();
            for (int i = 0; i < rich.Count; i++) rich[i] = 9999;

            var west = new FakeWorld { Faction = "west" };
            west.Buildings.Add((0, "heavy_foundry")); west.Buildings.Add((0, "enlistment_office")); west.Buildings.Add((0, "design_bureau")); west.Techs.Add((0, catalog.Tech("five_year_plan").index));
            Assert.Equal("Not available to your bloc", Rules.CheckTrain(catalog, west, 0, new Budget(rich.Clone(), 99), catalog.Unit("t34"), 1));
            Assert.Equal("Not available to your bloc", Rules.CheckBuild(catalog, west, 0, new Budget(rich.Clone(), 99), catalog.Building("farm")));
            Assert.Equal("Not available to your bloc", Rules.CheckResearch(catalog, west, 0, new Budget(rich.Clone(), 99), catalog.Tech("ap_rounds")));

            var east = new FakeWorld { Faction = "east" };
            east.Buildings.Add((0, "heavy_foundry")); east.Buildings.Add((0, "enlistment_office")); east.Buildings.Add((0, "design_bureau")); east.Techs.Add((0, catalog.Tech("five_year_plan").index));
            Assert.Null(Rules.CheckTrain(catalog, east, 0, new Budget(rich.Clone(), 99), catalog.Unit("t34"), 1));
            Assert.Null(Rules.CheckBuild(catalog, east, 0, new Budget(rich.Clone(), 99), catalog.Building("farm")));
            // shared content stays open to both
            Assert.Null(Rules.CheckTrain(catalog, west, 0, new Budget(rich.Clone(), 99), catalog.Unit("red_guard"), 1));
        }

        [Fact]
        public void Until_phase_8c_the_western_bloc_still_has_a_complete_roster_of_shared_and_legacy_content()
        {
            // 8b made the East roster; West plays what is shared ("any") plus four legacy records marked "west" that 8c replaces.
            var west = new FakeWorld { Faction = "west" };
            bool Usable(string f) => Rules.IsAvailable(f, "west");
            Assert.Contains(Catalog.Units, u => u.IsWorker && Usable(u.faction));
            foreach (var role in new[] { "line_infantry", "anti_armor", "armor", "siege", "scout" })
                Assert.Contains(Catalog.Units, u => u.role == role && Usable(u.faction));
            foreach (var u in Catalog.Units.Where(u => Usable(u.faction)))
            {
                var site = Catalog.Building(u.trainedAt);
                Assert.True(Usable(site.faction), u.id + " is trained at " + site.id + " which the West cannot build");
                if (u.requiresTech != "") Assert.True(Usable(Catalog.Tech(u.requiresTech).faction), u.id);
            }
            foreach (var b in Catalog.Buildings.Where(b => b.buildable && Usable(b.faction) && b.requiresBuilding != ""))
                Assert.True(Usable(Catalog.Building(b.requiresBuilding).faction), b.id);
            Assert.Equal("any", Catalog.StartingBuilding().faction);
            Assert.Equal("any", Catalog.StartingWorker().faction);
        }
    }
}
