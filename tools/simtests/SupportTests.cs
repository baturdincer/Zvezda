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
            Assert.False(GameCommand.TryDecode("17|1|0|0|0.0|0.0|", out _));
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

        static Budget Rich(GameCatalog c) { var r = c.NewResourceSet(); for (int i = 0; i < r.Count; i++) r[i] = 9999; return new Budget(r, 99); }

        [Fact]
        public void Training_building_and_researching_are_refused_across_blocs_and_allowed_at_home()
        {
            var east = new FakeWorld { Faction = "east" };
            foreach (var b in new[] { "assembly", "enlistment_office", "heavy_foundry", "design_bureau" }) east.Buildings.Add((0, b));
            east.Techs.Add((0, Catalog.Tech("five_year_plan").index));
            var west = new FakeWorld { Faction = "west" };
            foreach (var b in new[] { "capitol", "barracks", "motor_pool", "research_lab", "design_bureau" }) west.Buildings.Add((0, b));
            west.Techs.Add((0, Catalog.Tech("armored_doctrine").index));

            Assert.Null(Rules.CheckTrain(Catalog, east, 0, Rich(Catalog), Catalog.Unit("t34"), 1));
            Assert.Null(Rules.CheckTrain(Catalog, west, 0, Rich(Catalog), Catalog.Unit("sherman"), 1));
            Assert.Equal("Not available to your bloc", Rules.CheckTrain(Catalog, west, 0, Rich(Catalog), Catalog.Unit("t34"), 1));
            Assert.Equal("Not available to your bloc", Rules.CheckTrain(Catalog, east, 0, Rich(Catalog), Catalog.Unit("sherman"), 1));
            Assert.Null(Rules.CheckBuild(Catalog, east, 0, Rich(Catalog), Catalog.Building("kolkhoz")));
            Assert.Equal("Not available to your bloc", Rules.CheckBuild(Catalog, west, 0, Rich(Catalog), Catalog.Building("kolkhoz")));
            Assert.Equal("Not available to your bloc", Rules.CheckBuild(Catalog, east, 0, Rich(Catalog), Catalog.Building("stock_exchange")));
            Assert.Null(Rules.CheckResearch(Catalog, east, 0, Rich(Catalog), Catalog.Tech("ap_rounds")));
            Assert.Equal("Not available to your bloc", Rules.CheckResearch(Catalog, west, 0, Rich(Catalog), Catalog.Tech("ap_rounds")));
            Assert.Null(Rules.CheckResearch(Catalog, west, 0, Rich(Catalog), Catalog.Tech("field_command")));
        }

        [Theory]
        [InlineData("east")] [InlineData("west")]
        public void Each_bloc_has_a_complete_roster_of_its_own_and_nothing_is_shared(string bloc)
        {
            bool Usable(string f) => Rules.IsAvailable(f, bloc);
            Assert.DoesNotContain(Catalog.Units, u => u.faction == "any");
            Assert.DoesNotContain(Catalog.Buildings, b => b.faction == "any");
            Assert.DoesNotContain(Catalog.Techs, t => t.faction == "any");
            var units = Catalog.Units.Where(u => Usable(u.faction)).ToList();
            Assert.True(units.Count >= 10 && Catalog.Buildings.Count(b => Usable(b.faction)) >= 10);
            Assert.Contains(units, u => u.IsWorker);
            foreach (var role in new[] { "line_infantry", "anti_armor", "engineer", "support", "scout", "armor", "tank_destroyer", "heavy_armor", "siege" })
                Assert.Contains(units, u => u.role == role);
            foreach (var u in units)
            {
                var site = Catalog.Building(u.trainedAt);
                Assert.True(Usable(site.faction), u.id + " is trained at " + site.id + " of the other bloc");
                if (u.requiresTech != "") Assert.True(Usable(Catalog.Tech(u.requiresTech).faction), u.id);
            }
            foreach (var b in Catalog.Buildings.Where(b => Usable(b.faction) && b.requiresBuilding != ""))
                Assert.True(Usable(Catalog.Building(b.requiresBuilding).faction), b.id);
            var faction = Catalog.Faction(bloc);
            var capital = Catalog.CapitalOf(faction);
            Assert.True(Usable(capital.faction) && capital.IsHeadquarters && !capital.buildable);
            Assert.Contains(faction.workerUnit, capital.trains);
        }

        [Fact]
        public void The_capital_of_an_unknown_bloc_is_the_first_starting_building()
        {
            Assert.Equal("assembly", Catalog.CapitalOf(null).id);
            Assert.Equal("assembly", Catalog.CapitalOf(Catalog.Faction("east")).id);
            Assert.Equal("capitol", Catalog.CapitalOf(Catalog.Faction("west")).id);
        }

        [Fact]
        public void A_shooting_building_uses_its_weapon_row()
        {
            var gun = Catalog.Building("gun_emplacement"); var bunker = Catalog.Building("bunker");
            Assert.True(gun.CanShoot && bunker.CanShoot && !Catalog.Building("kommunalka").CanShoot);
            Assert.Equal(1.6f, Rules.ArmorBonus(gun.bonuses, "infantry"), 3);          // tank gun vs infantry
            Assert.Equal(0.1f, Rules.ArmorBonus(bunker.bonuses, "medium_tank"), 3);    // a machine gun does nothing to a tank
            Assert.Equal(1f, Rules.ArmorBonus((DamageBonus[])null, "infantry"));
        }

        [Fact]
        public void A_technology_target_may_be_a_comma_list_of_units_and_classes()
        {
            var sloped = Catalog.Tech("sloped_armor");
            Assert.True(sloped.Targets("t34", "medium_tank") && sloped.Targets("is2", "heavy_tank") && !sloped.Targets("red_guard", "infantry"));
            Assert.True(Catalog.Tech("five_year_plan").Targets("t34", "medium_tank") && Catalog.Tech("five_year_plan").Targets("katyusha", "artillery"));
        }
    }
}
