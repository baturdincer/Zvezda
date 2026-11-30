using Zvezda.AI;
using System.Collections.Generic;
using Xunit;

namespace Zvezda.SimTests
{
    /// <summary>Phase 14: plans in two steps. An action that needs a building which an earlier action of the plan builds is legal and waits for it.</summary>
    public class PlanSequenceTests
    {
        static readonly GameCatalog Catalog = Data.Real();

        static AiAction Act(string type, string unit = null, string building = null, string tech = null, string resource = null, int count = 1)
            => new AiAction { action_type = type, unit_type = unit, building_type = building, tech_id = tech, resource = resource, count = count, reason = "test" };

        static Budget Plenty() { var s = Catalog.NewResourceSet(); for (int i = 0; i < s.Count; i++) s[i] = 9999; return new Budget(s, 99); }

        [Fact]
        public void Training_waits_for_a_production_building_that_an_earlier_action_builds()
        {
            var live = new FakeWorld { Faction = "east" };
            var planned = new HashSet<string> { "enlistment_office" };
            Assert.Equal("enlistment_office", PlanSequence.WaitsFor(Catalog, live, 0, planned, Act("TRAIN_UNIT", unit: "red_guard", count: 2)));
        }

        [Fact]
        public void Nothing_to_wait_for_when_the_building_stands_or_no_earlier_action_builds_it()
        {
            var live = new FakeWorld { Faction = "east" };
            var train = Act("TRAIN_UNIT", unit: "red_guard", count: 2);
            Assert.Null(PlanSequence.WaitsFor(Catalog, live, 0, new HashSet<string>(), train));                       // not planned: the normal rules refuse it
            Assert.Null(PlanSequence.WaitsFor(Catalog, live, 0, new HashSet<string> { "kolkhoz" }, train));            // a different building is planned
            live.Buildings.Add((0, "enlistment_office"));
            Assert.Null(PlanSequence.WaitsFor(Catalog, live, 0, new HashSet<string> { "enlistment_office" }, train)); // already finished
        }

        [Fact]
        public void The_rules_accept_the_waiting_action_through_a_planned_world_and_refuse_it_without()
        {
            var live = new FakeWorld { Faction = "east" };
            live.Buildings.Add((0, "assembly"));
            var red = Catalog.Unit("red_guard");
            Assert.Equal("Required building missing: enlistment_office", Rules.CheckTrain(Catalog, live, 0, Plenty(), red, 2));
            var plan = new PlannedWorld(live);
            plan.Planned.Add("enlistment_office");
            Assert.Null(Rules.CheckTrain(Catalog, plan, 0, Plenty(), red, 2));
        }

        [Fact]
        public void Research_and_a_building_that_requires_another_building_wait_too()
        {
            var live = new FakeWorld { Faction = "east" };
            var planned = new HashSet<string> { "design_bureau", "heavy_foundry" };
            Assert.Equal("design_bureau", PlanSequence.WaitsFor(Catalog, live, 0, planned, Act("RESEARCH", tech: "five_year_plan")));
            Assert.Equal("heavy_foundry", PlanSequence.WaitsFor(Catalog, live, 0, planned, Act("BUILD", building: "design_bureau")));
        }

        [Fact]
        public void Workers_for_grain_wait_for_a_planned_producer_of_their_own_bloc_only()
        {
            var east = new FakeWorld { Faction = "east" };
            var assign = Act("ASSIGN_WORKERS", resource: "grain", count: 2);
            Assert.Equal("kolkhoz", PlanSequence.WaitsFor(Catalog, east, 0, new HashSet<string> { "kolkhoz" }, assign));
            Assert.Null(PlanSequence.WaitsFor(Catalog, east, 0, new HashSet<string> { "farm" }, assign));               // a Western farm is not available to an Eastern player
            var west = new FakeWorld { Faction = "west" };
            Assert.Equal("farm", PlanSequence.WaitsFor(Catalog, west, 0, new HashSet<string> { "farm" }, assign));
            east.Buildings.Add((0, "kolkhoz"));
            Assert.Null(PlanSequence.WaitsFor(Catalog, east, 0, new HashSet<string> { "kolkhoz" }, assign));           // one stands already
        }

        [Fact]
        public void Gathering_a_deposit_resource_never_waits()
        {
            var live = new FakeWorld { Faction = "east" };
            Assert.Null(PlanSequence.WaitsFor(Catalog, live, 0, new HashSet<string> { "kolkhoz" }, Act("ASSIGN_WORKERS", resource: "steel", count: 2)));
        }

        [Fact]
        public void Idle_workers_are_shared_out_over_the_buildings_of_a_plan_earlier_buildings_first()
        {
            Assert.Equal(new[] { 2, 1, 1 }, PlanSequence.BuilderShares(4, 3, 3));        // the Kolkhoz (first) gets the extra worker
            Assert.Equal(new[] { 1, 1 }, PlanSequence.BuilderShares(0, 2, 3));           // nobody idle: one (busy) worker each
            Assert.Equal(new[] { 1, 1, 1 }, PlanSequence.BuilderShares(2, 3, 3));        // fewer idle workers than buildings: at least one each
            Assert.Equal(new[] { 3, 3 }, PlanSequence.BuilderShares(10, 2, 3));          // never more than the cap
            Assert.Equal(new[] { 4 }, PlanSequence.BuilderShares(4, 1, 4));
            Assert.Empty(PlanSequence.BuilderShares(5, 0, 3));
        }

        [Fact]
        public void The_grain_step_takes_the_free_workers_and_waits_for_the_builders_of_the_other_buildings()
        {
            Assert.Equal(4, PlanSequence.AssignNow(4, 4, true));      // enough are free: all of them
            Assert.Equal(4, PlanSequence.AssignNow(4, 6, false));
            Assert.Equal(0, PlanSequence.AssignNow(4, 2, true));      // two are free, two still raise the Kommunalka: wait for them
            Assert.Equal(0, PlanSequence.AssignNow(4, 0, true));
            Assert.Equal(2, PlanSequence.AssignNow(4, 2, false));     // nobody is building any more: take what there is
            Assert.Equal(-1, PlanSequence.AssignNow(4, 0, false));    // nobody free and nobody will be
        }

        [Fact]
        public void The_planned_world_forwards_everything_else_to_the_live_world()
        {
            var live = new FakeWorld { Faction = "west" };
            live.Techs.Add((0, 3));
            var plan = new PlannedWorld(live);
            Assert.Equal("west", plan.FactionOf(0));
            Assert.True(plan.HasTech(0, 3));
            Assert.False(plan.HasTech(0, 4));
            Assert.False(plan.HasCompletedBuilding(0, "kolkhoz"));
            plan.Planned.Add("kolkhoz");
            Assert.True(plan.HasCompletedBuilding(0, "kolkhoz"));
            Assert.False(live.HasCompletedBuilding(0, "kolkhoz"));       // the live world is never changed
        }
    }
}
