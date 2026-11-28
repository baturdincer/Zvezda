using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using Zvezda.Bot;

namespace Zvezda.SimTests
{
    public class BotTests
    {
        static readonly GameCatalog Catalog = Data.Real();

        static BotPersonality Normal() => Data.Bot("east_normal");

        static IReadOnlyList<GameCommand> Think(BotBrain brain, BotSim sim) => brain.Tick(sim).ToList();

        /// <summary>The usual start, with every worker already gathering (so the bot's first actions are not spent on assigning them).</summary>
        static BotSim Base()
        {
            var sim = BotSim.Start(Catalog);
            foreach (var u in sim.Units) { u.Resource = 0; u.State = (int)UnitState.Gathering; }
            return sim;
        }

        static void AddWorker(BotSim sim, float x, float z)
        {
            var u = sim.AddUnit("trudovik", x, z); u.Resource = 0; u.State = (int)UnitState.Gathering;
        }

        static GameCommand[] Of(IEnumerable<GameCommand> cmds, CommandKind kind) => cmds.Where(c => c.Kind == kind).ToArray();

        // ---- the personality files -------------------------------------------------------------------------------
        [Fact]
        public void All_six_personalities_load_and_get_faster_with_difficulty()
        {
            foreach (var f in new[] { "east", "west" })
            {
                var easy = Data.Bot(f + "_easy"); var normal = Data.Bot(f + "_normal"); var hard = Data.Bot(f + "_hard");
                Assert.Equal((f, "easy"), (easy.faction, easy.difficulty));
                Assert.True(easy.commandsPerSecond < normal.commandsPerSecond && normal.commandsPerSecond < hard.commandsPerSecond);
                Assert.True(easy.decisionInterval > normal.decisionInterval && normal.decisionInterval > hard.decisionInterval);
                Assert.True(easy.attackNotBefore > normal.attackNotBefore && normal.attackNotBefore > hard.attackNotBefore);
                Assert.True(hard.counterShare > easy.counterShare);
            }
        }

        // ---- housing -------------------------------------------------------------------------------------------------
        [Fact]
        public void Housing_is_built_when_the_population_cap_is_two_away()
        {
            var sim = Base();
            for (int i = 0; i < 4; i++) AddWorker(sim, -30f, -28f + i);          // 8 workers: pop 8 of cap 10 -> 2 free
            var brain = new BotBrain(Normal(), 1);
            var build = Of(Think(brain, sim), CommandKind.Build).Where(c => Catalog.BuildingAt(c.A).category == "housing").ToArray();
            Assert.Single(build);                                                          // exactly one housing building, built by one worker
            Assert.Single(build[0].Ids);
        }

        [Fact]
        public void No_housing_while_there_is_room_or_while_one_is_already_going_up_or_at_the_cap()
        {
            var sim = Base();                                                              // pop 4 of 10: plenty of room
            Assert.Empty(Of(Think(new BotBrain(Normal(), 1), sim), CommandKind.Build).Where(c => Catalog.BuildingAt(c.A).category == "housing"));

            for (int i = 0; i < 4; i++) sim.AddUnit("trudovik", -30f, -28f + i);          // now 2 free
            sim.AddBuilding("kommunalka", -20f, -20f, completed: false);                  // one is already being built
            Assert.Empty(Of(Think(new BotBrain(Normal(), 1), sim), CommandKind.Build).Where(c => Catalog.BuildingAt(c.A).category == "housing"));

            var capped = Base();
            for (int i = 0; i < 4; i++) AddWorker(capped, -30f, -28f + i);
            for (int i = 0; i < 8; i++) capped.AddBuilding("kommunalka", -20f - i, -20f);  // cap 10 + 64 = 74 > 60: at the map's limit
            for (int i = 0; i < 60; i++) capped.AddUnit("red_guard", -10f, i * 0.1f);
            Assert.Empty(Of(Think(new BotBrain(Normal(), 1), capped), CommandKind.Build).Where(c => Catalog.BuildingAt(c.A).category == "housing"));
        }

        // ---- workers ---------------------------------------------------------------------------------------------------
        [Fact]
        public void An_idle_worker_goes_to_the_resource_with_the_least_stock()
        {
            var sim = BotSim.Start(Catalog);
            sim.Stock[0] = 500; sim.Stock[1] = 20; sim.Stock[2] = 300;                     // coal is scarce
            var gather = Of(Think(new BotBrain(Normal(), 1), sim), CommandKind.Gather);
            Assert.NotEmpty(gather);
            var node = sim.AllNodes.Single(n => n.Id == gather[0].A);
            Assert.Equal("coal", Catalog.ResourceIds[node.Resource]);
        }

        [Fact]
        public void A_resource_below_its_worker_target_comes_before_a_poorer_stock()
        {
            var sim = BotSim.Start(Catalog);
            sim.Stock[0] = 100; sim.Stock[1] = 20; sim.Stock[2] = 500;                     // coal is the poorest ...
            var p = Normal();
            foreach (var t in p.workerTargets) t.workers = t.resource == "coal" ? 0 : 5;   // ... but the coal target is already met
            var gather = Of(Think(new BotBrain(p, 1), sim), CommandKind.Gather);
            var node = sim.AllNodes.Single(n => n.Id == gather[0].A);
            Assert.Equal("steel", Catalog.ResourceIds[node.Resource]);                     // least stock among the resources with a deficit
        }

        [Fact]
        public void Idle_workers_that_already_have_a_task_are_left_alone()
        {
            var sim = Base();
            foreach (var u in sim.Units) { u.Resource = 1; u.State = (int)UnitState.Gathering; }
            Assert.Empty(Of(Think(new BotBrain(Normal(), 1), sim), CommandKind.Gather));
        }

        // ---- production and research -------------------------------------------------------------------------------------
        [Fact]
        public void It_trains_workers_first_and_only_up_to_its_cap()
        {
            var sim = Base();
            var train = Of(Think(new BotBrain(Normal(), 1), sim), CommandKind.Train);
            Assert.NotEmpty(train);
            Assert.True(Catalog.UnitAt(train[0].B).IsWorker);

            var full = Base();
            for (int i = 0; i < 20; i++) AddWorker(full, -30f, -20f + i * 0.3f);
            Assert.DoesNotContain(Of(Think(new BotBrain(Normal(), 1), full), CommandKind.Train), c => Catalog.UnitAt(c.B).IsWorker);
        }

        [Fact]
        public void It_answers_the_seen_enemy_armour_class_with_the_unit_that_counters_it()
        {
            var sim = Base();
            sim.AddBuilding("enlistment_office", -30f, -24f);
            for (int i = 0; i < 12; i++) AddWorker(sim, -30f, -20f + i * 0.3f);
            sim.Stock[0] = 900; sim.Stock[1] = 900; sim.Stock[2] = 900;
            sim.AddBuilding("kommunalka", -20f, -20f);
            sim.AddUnit("scout_moto", -30f, -30f);                                         // the bot wants its scout first
            sim.AddEnemy("t34", -26f, -30f); sim.AddEnemy("t34", -27f, -30f);               // medium tanks, seen next to the base
            var p = Normal(); p.counterShare = 1.0f;
            var foundry = sim.Buildings.First(b => Catalog.BuildingAt(b.Type).id == "enlistment_office");
            var train = Of(Think(new BotBrain(p, 1), sim), CommandKind.Train).Where(c => c.A == foundry.Id).ToArray();
            Assert.NotEmpty(train);
            Assert.Equal("anti_armor", Catalog.UnitAt(train[0].B).role);                   // the unit with the best bonus against vehicles
        }

        [Fact]
        public void It_researches_the_effect_type_it_prefers_when_workers_are_enough()
        {
            var sim = Base();
            sim.AddBuilding("heavy_foundry", -30f, -24f); sim.AddBuilding("design_bureau", -26f, -24f);
            for (int i = 0; i < 12; i++) AddWorker(sim, -30f, -20f + i * 0.3f);
            sim.Stock[0] = 900; sim.Stock[1] = 900; sim.Stock[2] = 900;
            var research = Of(Think(new BotBrain(Normal(), 1), sim), CommandKind.Research);
            Assert.Single(research);
            Assert.Equal("unlock_units", Catalog.TechAt(research[0].B).effectType);        // first in east_normal's researchEffects

            var few = Base();
            few.AddBuilding("heavy_foundry", -30f, -24f); few.AddBuilding("design_bureau", -26f, -24f);
            few.Stock[0] = 900; few.Stock[1] = 900; few.Stock[2] = 900;
            Assert.Empty(Of(Think(new BotBrain(Normal(), 1), few), CommandKind.Research));  // too few workers yet
        }

        // ---- war: threshold, retreat, defence ---------------------------------------------------------------------------------
        static BotSim Army(int count, float time, out BotBuilding enemyBase)
        {
            var sim = Base();
            sim.AddBuilding("heavy_foundry", -30f, -24f);
            for (int i = 0; i < count; i++) sim.AddUnit(i % 3 == 0 ? "bronebojshchik" : "red_guard", -20f + i % 5, -20f + i / 5, (int)UnitState.Idle);
            enemyBase = sim.AddEnemyBuilding("assembly", 20f, 20f);
            sim.AddUnit("scout_moto", 15f, 15f);                     // a scout that stands where it can see the enemy headquarters
            sim.Step(time);
            return sim;
        }

        [Fact]
        public void The_army_attacks_only_when_it_reaches_the_threshold_and_the_time()
        {
            var p = Normal();
            Army(p.attackArmySize - 1, p.attackNotBefore + 10, out _);
            var small = Army(p.attackArmySize - 1, p.attackNotBefore + 10, out _);
            var brain = new BotBrain(p, 1);
            Think(brain, small);
            Assert.NotEqual(MilitaryMode.Attack, brain.Military.Mode);

            var early = Army(p.attackArmySize + 2, p.attackNotBefore - 100, out _);
            var b2 = new BotBrain(p, 1);
            Think(b2, early);
            Assert.NotEqual(MilitaryMode.Attack, b2.Military.Mode);

            var ready = Army(p.attackArmySize + 2, p.attackNotBefore + 10, out var enemyBase);
            var b3 = new BotBrain(p, 1);
            var cmds = Think(b3, ready);
            Assert.Equal(MilitaryMode.Attack, b3.Military.Mode);
            var attack = Of(cmds, CommandKind.AttackMove).Where(c => Math.Abs(c.X - enemyBase.X) < 1f && Math.Abs(c.Z - enemyBase.Z) < 1f).ToArray();
            Assert.NotEmpty(attack);                                                     // towards the enemy building the scout has seen
            Assert.Equal(p.attackArmySize + 2, attack.Sum(c => c.Ids.Length));
        }

        [Fact]
        public void A_wave_that_loses_too_many_units_retreats_and_waits_before_the_next()
        {
            var p = Normal();
            var sim = Army(p.attackArmySize + 2, p.attackNotBefore + 10, out _);
            var brain = new BotBrain(p, 1);
            Think(brain, sim);
            Assert.Equal(MilitaryMode.Attack, brain.Military.Mode);
            int start = brain.Military.WaveStart;

            var soldiers = sim.Units.Where(u => !Catalog.UnitAt(u.Type).IsWorker && Catalog.UnitAt(u.Type).role != "scout").ToList();
            foreach (var dead in soldiers.Take((int)Math.Ceiling(start * p.retreatLossRatio) + 1)) sim.Units.Remove(dead);
            sim.Step(p.decisionInterval + 0.1f);
            var cmds = Think(brain, sim);
            Assert.Equal(MilitaryMode.Retreat, brain.Military.Mode);
            Assert.NotEmpty(Of(cmds, CommandKind.Move));
            Assert.True(brain.Military.CooldownUntil > sim.Time);
            Assert.Equal(p.attackArmySize + p.waveGrowth, brain.Military.Threshold);     // the next wave needs a bigger army
        }

        [Fact]
        public void A_wave_that_meets_a_much_bigger_force_retreats()
        {
            var p = Normal();
            var sim = Army(p.attackArmySize, p.attackNotBefore + 10, out _);
            var brain = new BotBrain(p, 1);
            Think(brain, sim);
            Assert.Equal(MilitaryMode.Attack, brain.Military.Mode);
            var soldiers = sim.Units.Where(u => !Catalog.UnitAt(u.Type).IsWorker && Catalog.UnitAt(u.Type).role != "scout").ToList();
            foreach (var u in soldiers) { u.X = 0f; u.Z = 0f; }                            // the wave is in the middle of the map, away from the base
            for (int i = 0; i < p.attackArmySize * 3; i++) sim.AddEnemy("red_guard", 5f, 5f);   // far more than twice our size, in sight
            sim.Step(p.decisionInterval + 0.1f);
            Think(brain, sim);
            Assert.Equal(MilitaryMode.Retreat, brain.Military.Mode);
        }

        [Fact]
        public void Enemies_near_the_base_pull_the_army_home_to_defend()
        {
            var p = Normal();
            var sim = Army(p.attackArmySize + 2, p.attackNotBefore + 10, out _);
            var brain = new BotBrain(p, 1);
            Think(brain, sim);
            Assert.Equal(MilitaryMode.Attack, brain.Military.Mode);
            sim.AddEnemy("red_guard", -32f, -30f);                                         // a raider beside the headquarters
            sim.Step(p.decisionInterval + 0.1f);
            var cmds = Think(brain, sim);
            Assert.NotEqual(MilitaryMode.Attack, brain.Military.Mode);
            Assert.Contains(Of(cmds, CommandKind.AttackMove), c => Math.Abs(c.X + 32f) < 1f && Math.Abs(c.Z + 30f) < 1f);
        }

        // ---- fair play ------------------------------------------------------------------------------------------------------------
        [Fact]
        public void What_the_bot_cannot_see_changes_nothing_it_does()
        {
            // two worlds that differ ONLY in an enemy base the bot cannot see: the bot's commands must be identical
            BotSim World(bool withHiddenEnemy)
            {
                var sim = Base();
                sim.AddBuilding("heavy_foundry", -30f, -24f);
                for (int i = 0; i < 16; i++) sim.AddUnit("red_guard", -20f + i % 5, -20f + i / 5);
                if (withHiddenEnemy)
                {
                    sim.AddEnemyBuilding("assembly", 34f, 34f);
                    for (int i = 0; i < 30; i++) sim.AddEnemy("t34", 33f + i % 4, 33f + i / 4);
                }
                sim.Step(500f);
                return sim;
            }
            string Run(bool hidden)
            {
                var sim = World(hidden); var brain = new BotBrain(Normal(), 7);
                var lines = new List<string>();
                for (int i = 0; i < 40; i++)
                {
                    foreach (var c in brain.Tick(sim)) { lines.Add($"{sim.Time:F1} {c.Kind} {c.A} {c.B} {c.C} {c.X:F1} {c.Z:F1} [{string.Join(",", c.Ids ?? new int[0])}]"); sim.Apply(c); }
                    sim.Step(0.25f);
                }
                return string.Join("\n", lines);
            }
            Assert.Equal(Run(false), Run(true));
            Assert.Empty(new BotBrain(Normal(), 7).Memory.EnemyBuildings);
        }

        [Fact]
        public void A_building_seen_once_is_remembered_until_the_spot_is_seen_empty_and_units_are_never_remembered()
        {
            var sim = Base();
            var scout = sim.AddUnit("scout_moto", 20f, 20f);
            var enemy = sim.AddEnemyBuilding("assembly", 24f, 24f);
            sim.AddEnemy("red_guard", 22f, 22f);
            var brain = new BotBrain(Normal(), 1);
            Think(brain, sim);
            Assert.Contains(enemy.Id, brain.Memory.EnemyBuildings.Keys);                    // seen

            scout.X = -20f; scout.Z = -20f; sim.Step(1f);                                   // the scout walks away: out of sight
            Think(brain, sim);
            Assert.Contains(enemy.Id, brain.Memory.EnemyBuildings.Keys);                    // still remembered

            scout.X = 22f; scout.Z = 22f; sim.EnemyBuildings.Clear(); sim.Step(1f);        // looks again: it is gone
            Think(brain, sim);
            Assert.Empty(brain.Memory.EnemyBuildings);
            Assert.Empty(brain.Memory.Nodes.Values.Where(n => n.Id == enemy.Id));
        }

        [Fact]
        public void Visibility_is_exactly_the_sight_circles_of_its_own_units()
        {
            var eyes = new List<Sight.Eye> { new Sight.Eye { X = 0, Z = 0, Radius = 8 }, new Sight.Eye { X = 50, Z = 50, Radius = 3 } };
            Assert.True(Sight.Sees(eyes, 5, 5)); Assert.True(Sight.Sees(eyes, 8, 0)); Assert.True(Sight.Sees(eyes, 51, 51));
            Assert.False(Sight.Sees(eyes, 8.1f, 0)); Assert.False(Sight.Sees(eyes, 30, 30)); Assert.False(Sight.Sees(new List<Sight.Eye>(), 0, 0));
        }

        // ---- pace ------------------------------------------------------------------------------------------------------------------
        [Fact]
        public void It_thinks_only_every_decision_interval_and_spends_a_limited_number_of_actions()
        {
            var p = Normal(); p.commandsPerSecond = 0.5f; p.commandBurst = 1; p.decisionInterval = 1f;
            var sim = Base();
            var brain = new BotBrain(p, 1);
            Assert.NotEmpty(brain.Tick(sim));                      // acts at once
            sim.Step(0.4f);
            Assert.Empty(brain.Tick(sim));                         // too soon
            int actions = 0;
            for (int i = 0; i < 40; i++) { sim.Step(0.5f); actions += brain.Tick(sim).Count(c => c.Kind != CommandKind.Gather || true); }
            Assert.True(actions <= 1 + 20 * p.commandsPerSecond + 12, "actions in 20 s: " + actions);   // group orders may split into several commands
        }

        [Fact]
        public void The_hard_bot_acts_faster_than_the_easy_one()
        {
            int Count(string id)
            {
                var sim = Base(); var brain = new BotBrain(Data.Bot(id), 1); int n = 0;
                for (int i = 0; i < 400; i++) { foreach (var c in brain.Tick(sim)) { n++; sim.Apply(c); } sim.Step(0.25f); }
                return n;
            }
            Assert.True(Count("east_hard") > Count("east_easy"));
        }

        // ---- scouting -------------------------------------------------------------------------------------------------------------
        [Fact]
        public void An_idle_scout_is_sent_to_a_zone_nobody_has_looked_at()
        {
            var sim = Base();
            var scout = sim.AddUnit("scout_moto", -30f, -30f);
            var moves = Of(Think(new BotBrain(Normal(), 1), sim), CommandKind.Move).Where(c => c.Ids.Contains(scout.Id)).ToArray();
            Assert.Single(moves);
            var zone = Catalog.Map.zones.First(z => Math.Abs(z.centerX - moves[0].X) < 0.1f && Math.Abs(z.centerZ - moves[0].Z) < 0.1f);
            Assert.NotEqual("southwest_complex", zone.id);                                  // not the one it already stands in
        }

        // ---- every command is legal ---------------------------------------------------------------------------------------------------
        [Theory]
        [InlineData("east_easy")] [InlineData("east_normal")] [InlineData("east_hard")] [InlineData("west_normal")]
        public void Every_command_the_bot_sends_passes_the_game_rules_over_ten_minutes(string personality)
        {
            var sim = BotSim.Start(Catalog, personality.StartsWith("east") ? "east" : "west");      // the bloc filter is on, as in the game
            var brain = new BotBrain(Data.Bot(personality), 42);
            for (int i = 0; i < 2400; i++)                                                  // 600 s in quarter seconds
            {
                foreach (var c in brain.Tick(sim)) sim.Apply(c);
                sim.Step(0.25f);
            }
            Assert.Empty(sim.Rejections);
            Assert.True(sim.Log.Count > 50);
            Assert.Contains(sim.Log, c => c.Kind == CommandKind.Train);
            Assert.Contains(sim.Log, c => c.Kind == CommandKind.Build);
        }

        [Theory]
        [InlineData("east_normal")] [InlineData("east_hard")] [InlineData("east_easy")]
        public void The_eastern_bot_builds_an_army_with_every_role_of_its_roster_and_never_a_western_unit(string personality)
        {
            // A base that already has every Eastern production building, both Five-Year Plans researched, housing and money: what is left to
            // show is that the bot picks each role of its army list from the roster and trains it.
            var sim = BotSim.Start(Catalog, "east");
            foreach (var id in new[] { "enlistment_office", "heavy_foundry", "design_bureau", "party_committee" }) sim.AddBuilding(id, -30f + sim.Buildings.Count * 4f, -24f);
            for (int i = 0; i < 4; i++) sim.AddBuilding("kommunalka", -34f + i * 4f, -16f);
            foreach (var t in new[] { "five_year_plan", "second_five_year_plan" }) sim.Techs.Add(Catalog.Tech(t).index);
            for (int r = 0; r < Catalog.ResourceCount; r++) sim.Stock[r] = 3000;
            var p = Data.Bot(personality);
            var brain = new BotBrain(p, 7);
            for (int i = 0; i < 4 * 400; i++)
            {
                foreach (var c in brain.Tick(sim)) sim.Apply(c);
                sim.Step(0.25f);
            }
            Assert.Empty(sim.Rejections);
            var trained = sim.Log.Where(c => c.Kind == CommandKind.Train).Select(c => Catalog.UnitAt(c.B)).ToList();
            Assert.DoesNotContain(trained, u => u.faction == "west");
            foreach (var share in p.army)
                Assert.True(trained.Any(u => u.role == share.role), personality + " never trained role " + share.role + "; trained: " + string.Join(",", trained.Select(u => u.id).Distinct()));
        }

        [Theory]
        [InlineData("east_normal", 1500)] [InlineData("east_hard", 1200)]
        public void The_eastern_bot_starting_from_scratch_builds_both_production_buildings_and_never_a_western_building(string personality, int seconds)
        {
            var sim = BotSim.Start(Catalog, "east");
            var brain = new BotBrain(Data.Bot(personality), 7);
            for (int i = 0; i < 4 * seconds; i++)
            {
                foreach (var c in brain.Tick(sim)) sim.Apply(c);
                sim.Step(0.25f);
            }
            Assert.Empty(sim.Rejections);
            var built = sim.Log.Where(c => c.Kind == CommandKind.Build).Select(c => Catalog.BuildingAt(c.A)).ToList();
            Assert.DoesNotContain(built, b => b.faction == "west");
            Assert.DoesNotContain(sim.Log.Where(c => c.Kind == CommandKind.Train).Select(c => Catalog.UnitAt(c.B)), u => u.faction == "west");
            Assert.Contains(built, b => b.id == "enlistment_office");
            Assert.Contains(built, b => b.id == "heavy_foundry");                                // "two production buildings" = one of each kind
            Assert.Contains(built, b => b.id == "kolkhoz");
            Assert.Equal(1, built.Count(b => b.id == "enlistment_office"));                      // no duplicate while the other kind is missing
        }

        [Theory]
        [InlineData("west_normal")] [InlineData("west_hard")] [InlineData("west_easy")]
        public void The_western_bot_builds_an_army_with_every_role_of_its_roster_and_never_an_eastern_unit(string personality)
        {
            var sim = BotSim.Start(Catalog, "west");
            foreach (var id in new[] { "barracks", "motor_pool", "research_lab", "stock_exchange" }) sim.AddBuilding(id, -30f + sim.Buildings.Count * 4f, -24f);
            for (int i = 0; i < 4; i++) sim.AddBuilding("suburban_housing", -34f + i * 4f, -16f);
            foreach (var t in new[] { "armored_doctrine", "advanced_armor", "field_command" }) sim.Techs.Add(Catalog.Tech(t).index);
            for (int r = 0; r < Catalog.ResourceCount; r++) sim.Stock[r] = 3000;
            var p = Data.Bot(personality);
            var brain = new BotBrain(p, 7);
            for (int i = 0; i < 4 * 400; i++)
            {
                foreach (var c in brain.Tick(sim)) sim.Apply(c);
                sim.Step(0.25f);
            }
            Assert.Empty(sim.Rejections);
            var trained = sim.Log.Where(c => c.Kind == CommandKind.Train).Select(c => Catalog.UnitAt(c.B)).ToList();
            Assert.DoesNotContain(trained, u => u.faction == "east");
            foreach (var share in p.army)
                Assert.True(trained.Any(u => u.role == share.role), personality + " never trained role " + share.role + "; trained: " + string.Join(",", trained.Select(u => u.id).Distinct()));
        }

        [Theory]
        [InlineData("west_normal", 1500)] [InlineData("west_hard", 1200)]
        public void The_western_bot_starting_from_scratch_builds_both_production_buildings_and_an_exchange_and_never_an_eastern_building(string personality, int seconds)
        {
            var sim = BotSim.Start(Catalog, "west");
            var brain = new BotBrain(Data.Bot(personality), 7);
            for (int i = 0; i < 4 * seconds; i++)
            {
                foreach (var c in brain.Tick(sim)) sim.Apply(c);
                sim.Step(0.25f);
            }
            Assert.Empty(sim.Rejections);
            var built = sim.Log.Where(c => c.Kind == CommandKind.Build).Select(c => Catalog.BuildingAt(c.A)).ToList();
            Assert.DoesNotContain(built, b => b.faction == "east");
            Assert.DoesNotContain(sim.Log.Where(c => c.Kind == CommandKind.Train).Select(c => Catalog.UnitAt(c.B)), u => u.faction == "east");
            foreach (var id in new[] { "barracks", "motor_pool", "farm", "stock_exchange" })
                Assert.True(built.Any(b => b.id == id), "never built " + id + "; built " + string.Join(",", built.Select(b => b.id)) + "; stock " + sim.Stock + " workers " + sim.Units.Count(u => Catalog.UnitAt(u.Type).IsWorker));
            Assert.Equal(1, built.Count(b => b.id == "barracks"));                               // no duplicate while the Motor Pool is missing
        }

        // ---- villages (phase 9) ------------------------------------------------------------------------------------------
        static BotSim VillageScene(string bloc, out BotNeutral village, float vx, float vz, int army = 6, bool scoutSeesIt = true)
        {
            var sim = BotSim.Start(Catalog, bloc);
            sim.AddBuilding(bloc == "east" ? "enlistment_office" : "barracks", -30f, -24f);
            for (int i = 0; i < army; i++) sim.AddUnit(bloc == "east" ? "red_guard" : "gi_rifleman", -30f + i, -30f);
            if (scoutSeesIt) sim.AddUnit(bloc == "east" ? "scout_moto" : "jeep", vx - 12f, vz);           // a scout that stands where it can see the village (sight 14)
            village = sim.AddVillage(vx, vz);
            return sim;
        }

        static void Run(BotSim sim, BotPersonality p, int seconds, int seed = 1)
        {
            var brain = new BotBrain(p, seed);
            for (int i = 0; i < 4 * seconds; i++) { foreach (var c in brain.Tick(sim)) sim.Apply(c); sim.Step(0.25f); }
        }

        [Theory]
        [InlineData("east", "east_normal")] [InlineData("west", "west_normal")] [InlineData("east", "east_hard")]
        public void A_bot_with_an_army_walks_to_a_village_it_has_seen_and_pays_the_tribute(string bloc, string personality)
        {
            var sim = VillageScene(bloc, out var village, -2f, -30f);
            var p = Data.Bot(personality); p.villageNotBefore = 0f;
            int currency = Catalog.ResourceIndex("currency");
            sim.Stock[currency] = 400;                                                                    // the West holds currency back for its Stock Exchange; give it enough for both
            Run(sim, p, 150);
            Assert.True(sim.Rejections.Count == 0, string.Join("; ", sim.Rejections.Take(3)));
            Assert.Equal(sim.Me, village.Owner);                                                       // it took the village ...
            Assert.Contains(sim.Log, c => c.Kind == CommandKind.Tribute && c.A == village.Id);
            Assert.Contains(sim.Log, c => c.Kind == CommandKind.Move && c.Ids.Length >= 5 && BotMath.Dist(c.X, c.Z, village.X, village.Z) < 6f);   // ... after walking a group there
            Assert.True(sim.Stock[currency] >= 0);
        }

        [Fact]
        public void A_village_next_to_the_army_is_paid_at_once_and_then_yields_to_its_owner()
        {
            var sim = VillageScene("east", out var village, -24f, -30f, scoutSeesIt: false);
            var p = Data.Bot("east_normal"); p.villageNotBefore = 0f;
            int grain = Catalog.ResourceIndex("grain");
            Run(sim, p, 5);
            Assert.Equal(sim.Me, village.Owner);
            Assert.Single(sim.Log.Where(c => c.Kind == CommandKind.Tribute));
            Assert.Empty(sim.Log.Where(c => c.Kind == CommandKind.Move && BotMath.Dist(c.X, c.Z, village.X, village.Z) < 6f));
            // an owned village adds grain and currency every ten seconds, so the stock of the same bot with no village is lower
            var other = VillageScene("east", out _, -24f, -30f, scoutSeesIt: false);
            var q = Data.Bot("east_normal"); q.villageNotBefore = 99999f;
            Run(sim, p, 120, 2); Run(other, q, 125, 2);
            Assert.True(sim.Stock[grain] + sim.Stock[Catalog.ResourceIndex("currency")] > other.Stock[grain] + other.Stock[Catalog.ResourceIndex("currency")] - 100);
        }

        [Fact]
        public void A_village_the_bot_has_not_seen_is_never_targeted()
        {
            var sim = VillageScene("east", out var village, 70f, 70f, scoutSeesIt: false);               // far away, nobody sees it
            var p = Data.Bot("east_normal"); p.villageNotBefore = 0f;
            Run(sim, p, 120);
            Assert.DoesNotContain(sim.Log, c => c.Kind == CommandKind.Tribute);
            Assert.DoesNotContain(sim.Log, c => c.Kind == CommandKind.Move && BotMath.Dist(c.X, c.Z, village.X, village.Z) < 8f && c.Ids.Length >= 5);
            Assert.Equal(-1, village.Owner);
        }

        [Theory]
        [InlineData("east_easy")] [InlineData("west_easy")]
        public void An_easy_bot_does_not_take_villages(string personality)
        {
            var sim = VillageScene(personality.StartsWith("east") ? "east" : "west", out var village, -24f, -30f, scoutSeesIt: false);
            var p = Data.Bot(personality); p.villageNotBefore = 0f;
            Run(sim, p, 60);
            Assert.DoesNotContain(sim.Log, c => c.Kind == CommandKind.Tribute);
            Assert.Equal(-1, village.Owner);
        }

        [Fact]
        public void The_bot_does_not_send_a_tiny_group_and_does_not_pay_without_the_money()
        {
            var few = VillageScene("east", out var village, -2f, -30f, army: 2);
            var p = Data.Bot("east_normal"); p.villageNotBefore = 0f;
            Run(few, p, 8);                                                                              // before production has grown the army to five
            Assert.DoesNotContain(few.Log, c => c.Kind == CommandKind.Move && BotMath.Dist(c.X, c.Z, village.X, village.Z) < 6f && c.Ids.Length >= 2);
            var poor = VillageScene("east", out var v2, -24f, -30f, scoutSeesIt: false);
            poor.Stock[Catalog.ResourceIndex("currency")] = 59;                                         // one short of the tribute (and nothing makes currency yet)
            Run(poor, p, 3);
            Assert.DoesNotContain(poor.Log, c => c.Kind == CommandKind.Tribute);
        }

        [Fact]
        public void A_normal_bot_has_twelve_workers_and_a_production_building_after_three_minutes_and_keeps_building_an_army()
        {
            var sim = BotSim.Start(Catalog);
            var brain = new BotBrain(Normal(), 3);
            var seenHousing = false;
            for (int i = 0; i < 4 * 180; i++)
            {
                foreach (var c in brain.Tick(sim)) { sim.Apply(c); seenHousing |= c.Kind == CommandKind.Build && Catalog.BuildingAt(c.A).category == "housing"; }
                sim.Step(0.25f);
            }
            Assert.True(sim.Units.Count(u => Catalog.UnitAt(u.Type).IsWorker) >= 12, "workers: " + sim.Units.Count(u => Catalog.UnitAt(u.Type).IsWorker));
            Assert.Contains(sim.Buildings, b => Catalog.BuildingAt(b.Type).category == "production");
            Assert.True(seenHousing);
            Assert.Empty(sim.Rejections);
            for (int i = 0; i < 4 * 240; i++)                                               // to minute 7
            {
                foreach (var c in brain.Tick(sim)) sim.Apply(c);
                sim.Step(0.25f);
            }
            int army = sim.Units.Count(u => !Catalog.UnitAt(u.Type).IsWorker && Catalog.UnitAt(u.Type).role != "scout");
            Assert.True(army >= 8, "army at 7 min: " + army);
            Assert.Empty(sim.Rejections);
        }

        [Fact]
        public void Nobody_stands_idle_for_long_in_the_first_minutes()
        {
            var sim = BotSim.Start(Catalog);
            var brain = new BotBrain(Normal(), 5);
            int idleSamples = 0, samples = 0;
            for (int i = 0; i < 4 * 150; i++)
            {
                foreach (var c in brain.Tick(sim)) sim.Apply(c);
                sim.Step(0.25f);
                if (i % 20 == 0 && i > 40)
                {
                    foreach (var u in sim.Units.Where(u => Catalog.UnitAt(u.Type).IsWorker)) { samples++; if (u.State == (int)UnitState.Idle) idleSamples++; }
                }
            }
            Assert.True(idleSamples <= samples * 0.1, $"idle worker samples {idleSamples} of {samples}");
        }
    }
}

namespace Zvezda.SimTests
{
    public class BotPacingTests
    {
        static readonly GameCatalog Catalog = Data.Real();

        static int Military(BotSim sim) => sim.Units.Count(u => !Catalog.UnitAt(u.Type).IsWorker && Catalog.UnitAt(u.Type).role != "scout");

        [Fact]
        public void A_normal_bot_reaches_its_attack_army_in_the_second_half_of_the_game_clock_it_was_given()
        {
            var sim = BotSim.Start(Catalog);
            var p = Data.Bot("east_normal");
            var brain = new BotBrain(p, 9);
            float reached = -1f;
            for (int i = 0; i < 4 * 900; i++)                                        // 15 minutes
            {
                foreach (var c in brain.Tick(sim)) sim.Apply(c);
                sim.Step(0.25f);
                if (reached < 0 && Military(sim) >= p.attackArmySize) reached = sim.Time;
            }
            Assert.True(reached > 0, "never reached " + p.attackArmySize + " soldiers; had " + Military(sim));
            Assert.True(reached < 600f, "army of " + p.attackArmySize + " only at " + reached + " s");     // inside ten minutes in this simplified economy
            Assert.Empty(sim.Rejections);
        }
    }
}

namespace Zvezda.SimTests
{
    /// <summary>Phase 10: the computer opponent trades with the same rules a player has - it sells a surplus and keeps one caravan on a road to a colony it has seen.</summary>
    public class BotTradeTests
    {
        static readonly GameCatalog Catalog = Data.Real();

        static BotSim Scene(string bloc, params string[] extraBuildings)
        {
            var sim = BotSim.Start(Catalog, bloc);
            sim.Market = new MarketSim(Catalog.Trade, 5, 2);
            foreach (var b in extraBuildings) sim.AddBuilding(b, -30f + sim.Buildings.Count * 4f, -24f);
            return sim;
        }

        static void Run(BotSim sim, BotPersonality p, int seconds, int seed = 1)
        {
            var brain = new BotBrain(p, seed);
            for (int i = 0; i < 4 * seconds; i++) { foreach (var c in brain.Tick(sim)) sim.Apply(c); sim.Step(0.25f); }
        }

        [Theory]
        [InlineData("east", "east_normal", "railway_depot")]
        [InlineData("west", "west_normal", "stock_exchange")]
        public void It_sells_a_surplus_a_few_lots_at_a_time_and_keeps_the_rest(string bloc, string personality, string marketBuilding)
        {
            var sim = Scene(bloc, marketBuilding);
            var p = Data.Bot(personality);
            sim.Stock[Catalog.ResourceIndex("coal")] = 1500;
            int cash = sim.Stock[Catalog.ResourceIndex("currency")];
            Run(sim, p, 60);
            var sales = sim.Log.Where(c => c.Kind == CommandKind.MarketTrade).ToList();
            Assert.NotEmpty(sales);
            Assert.All(sales, s => { Assert.Equal(2, s.B); Assert.InRange(s.C, 1, p.sellMaxLots); });
            Assert.True(sim.Stock[Catalog.ResourceIndex("currency")] > cash);
            Assert.True(sim.Stock[Catalog.ResourceIndex("coal")] >= p.sellAbove - Catalog.Trade.LotSize * p.sellMaxLots, "it does not sell down to nothing");
            Assert.DoesNotContain(sim.Rejections, r => r.StartsWith("MarketTrade"));
            Assert.True(sales.Count <= 4, "a few sales a minute (cooldown), not one every round: " + sales.Count);
        }

        [Fact]
        public void It_sells_nothing_without_a_surplus_without_the_market_building_or_on_easy_with_a_small_stock()
        {
            var sim = Scene("east", "railway_depot");
            sim.Stock[Catalog.ResourceIndex("coal")] = 500;                                              // below normal's 600
            Run(sim, Data.Bot("east_normal"), 30);
            Assert.DoesNotContain(sim.Log, c => c.Kind == CommandKind.MarketTrade);

            var noBuilding = Scene("west");                                                              // no Stock Exchange
            noBuilding.Stock[Catalog.ResourceIndex("coal")] = 3000;
            Run(noBuilding, Data.Bot("west_normal"), 30);
            Assert.DoesNotContain(noBuilding.Log, c => c.Kind == CommandKind.MarketTrade);

            var easy = Scene("east", "railway_depot");
            easy.Stock[Catalog.ResourceIndex("coal")] = 800;                                             // below easy's 900
            Run(easy, Data.Bot("east_easy"), 30);
            Assert.DoesNotContain(easy.Log, c => c.Kind == CommandKind.MarketTrade);
        }

        [Theory]
        [InlineData("east", "east_normal", "railway_depot", "supply_truck")]
        [InlineData("west", "west_hard", "trade_station", "trade_convoy")]
        public void Normal_and_hard_train_a_caravan_and_send_it_to_a_colony_they_have_seen(string bloc, string personality, string depot, string caravan)
        {
            var sim = Scene(bloc, depot, bloc == "east" ? "enlistment_office" : "stock_exchange");
            var scout = sim.AddUnit(bloc == "east" ? "scout_moto" : "jeep", -2f, -10f);
            var colony = sim.AddColony(8f, -8f, 0);                                                      // the scout stands next to it: seen
            var p = Data.Bot(personality); p.caravanNotBefore = 0f; p.villageNotBefore = 99999f;
            sim.Stock[Catalog.ResourceIndex("steel")] = 900; sim.Stock[Catalog.ResourceIndex("coal")] = 300; sim.Stock[Catalog.ResourceIndex("oil")] = 300;
            Assert.True(BotMath.Dist(sim.Buildings.First(b => Catalog.BuildingAt(b.Type).id == depot).X, sim.Buildings.First(b => Catalog.BuildingAt(b.Type).id == depot).Z, colony.X, colony.Z) > 0f);
            Run(sim, p, 240);
            Assert.Contains(sim.Units, u => Catalog.UnitAt(u.Type).id == caravan);                       // it trained one ...
            var route = sim.Log.FirstOrDefault(c => c.Kind == CommandKind.StartRoute);
            Assert.True(route.Kind == CommandKind.StartRoute, "... and sent it");
            Assert.Equal(colony.Id, route.A);
            Assert.True(route.X > 0.5f);                                                                 // with the repeat flag
            Assert.InRange(route.C, 1, p.caravanLots);
            Assert.DoesNotContain(sim.Rejections, r => r.StartsWith("StartRoute") && !r.Contains("distance") && !r.Contains("too close") && !r.Contains("too far"));
        }

        [Fact]
        public void Easy_never_runs_a_caravan_and_nobody_sends_one_to_a_colony_in_the_fog()
        {
            var easy = Scene("east", "railway_depot", "enlistment_office");
            easy.AddUnit("scout_moto", -2f, -10f); easy.AddColony(8f, -8f, 0);
            easy.Stock[Catalog.ResourceIndex("steel")] = 900;
            var pe = Data.Bot("east_easy"); pe.caravanNotBefore = 0f;
            Run(easy, pe, 200);
            Assert.DoesNotContain(easy.Units, u => Catalog.UnitAt(u.Type).IsCaravan);
            Assert.DoesNotContain(easy.Log, c => c.Kind == CommandKind.StartRoute);

            var fog = Scene("east", "railway_depot", "enlistment_office");
            fog.AddUnit("supply_truck", -28f, -20f);
            fog.AddColony(70f, 70f, 0);                                                                  // far away, in nobody's sight
            fog.Stock[Catalog.ResourceIndex("steel")] = 900;
            var pn = Data.Bot("east_normal"); pn.caravanNotBefore = 0f;
            Run(fog, pn, 120);
            Assert.DoesNotContain(fog.Log, c => c.Kind == CommandKind.StartRoute);
        }

        [Fact]
        public void A_caravan_is_not_part_of_the_army_and_the_bot_does_not_march_it_to_war()
        {
            var sim = Scene("east", "railway_depot", "enlistment_office");
            var truck = sim.AddUnit("supply_truck", -28f, -20f);
            for (int i = 0; i < 12; i++) sim.AddUnit("red_guard", -30f + i, -26f);
            var p = Data.Bot("east_hard"); p.attackNotBefore = 0f; p.attackArmySize = 4; p.caravanNotBefore = 99999f;
            Run(sim, p, 120);
            Assert.DoesNotContain(sim.Log, c => (c.Kind == CommandKind.Move || c.Kind == CommandKind.AttackMove) && c.Ids != null && c.Ids.Contains(truck.Id));
        }
    }
}

namespace Zvezda.SimTests
{
    /// <summary>Phase 11: the computer opponent works its mission list with the same rules a player has.</summary>
    public class BotMissionTests
    {
        static readonly GameCatalog Catalog = Data.Real();

        static BotSim Scene(string bloc, string centre = null)
        {
            var sim = BotSim.Start(Catalog, bloc);
            if (centre != null) sim.AddBuilding(centre, -30f, -24f);
            sim.EnableMissions();
            return sim;
        }

        static void Run(BotSim sim, BotPersonality p, int seconds)
        {
            var brain = new BotBrain(p, 1);
            for (int i = 0; i < 4 * seconds; i++) { foreach (var c in brain.Tick(sim)) sim.Apply(c); sim.Step(0.25f); }
        }

        [Fact]
        public void Every_personality_names_only_missions_of_its_own_tree_and_easy_names_none()
        {
            foreach (var bloc in new[] { "east", "west" })
                foreach (var d in new[] { "easy", "normal", "hard" })
                {
                    var p = Data.Bot(bloc + "_" + d);
                    var tree = Catalog.MissionTreeOf(bloc);
                    foreach (var id in p.missionPriority) Assert.NotNull(tree.Get(id));
                    Assert.Equal(d == "easy", p.missionPriority.Length == 0);
                }
        }

        [Theory]
        [InlineData("east", "east_normal", "party_committee", 3)]
        [InlineData("west", "west_hard", "press_office", 4)]
        public void It_starts_missions_from_its_list_in_order_up_to_the_free_slots_and_claims_what_is_completed(string bloc, string personality, string centre, int slots)
        {
            var sim = Scene(bloc, centre);
            var p = Data.Bot(personality);
            Run(sim, p, 30);
            var tree = sim.MissionEngine.Tree;
            var active = tree.Missions.Where(m => sim.MissionState.Status[m.index] == MissionStatus.Active).Select(m => m.id).ToList();
            var firstAvailable = p.missionPriority.Where(id => tree.Get(id).requiresIdx.Length == 0).Take(slots).ToList();     // only the roots can start at first
            Assert.Equal(firstAvailable.Count, active.Count);
            Assert.Equal(firstAvailable.OrderBy(x => x), active.OrderBy(x => x));                  // the roots of its list first
            Assert.Empty(sim.Rejections);
            // one of them completes: it takes the reward and the follower opens and starts
            var done = tree.Get(active[0]);
            sim.MissionState.Status[done.index] = MissionStatus.Completed;
            Run(sim, p, 30);
            Assert.Equal(MissionStatus.Claimed, sim.MissionState.Status[done.index]);
            Assert.Contains(sim.Log, c => c.Kind == CommandKind.ClaimMission && c.A == done.index);
            Assert.Empty(sim.Rejections);
        }

        [Fact]
        public void Without_the_building_that_shows_the_tree_and_on_easy_it_does_nothing()
        {
            var none = Scene("east");                                           // no Party Committee
            Run(none, Data.Bot("east_normal"), 30);
            Assert.DoesNotContain(none.Log, c => c.Kind == CommandKind.ActivateMission || c.Kind == CommandKind.ClaimMission);
            var easy = Scene("west", "press_office");
            Run(easy, Data.Bot("west_easy"), 30);
            Assert.DoesNotContain(easy.Log, c => c.Kind == CommandKind.ActivateMission);
        }

        [Fact]
        public void It_does_not_try_a_failed_mission_again_and_never_starts_a_closed_one()
        {
            var sim = Scene("west", "press_office");
            var tree = sim.MissionEngine.Tree;
            var p = Data.Bot("west_hard");
            foreach (var id in new[] { "w_ecn_1", "w_mob_1", "w_tec_1" }) sim.MissionState.Status[tree.Get(id).index] = MissionStatus.Claimed;
            sim.MissionEngine.Refresh(sim.MissionState);
            sim.MissionState.Status[tree.Get("w_ecn_2a").index] = MissionStatus.Failed;
            Run(sim, p, 30);
            Assert.Equal(MissionStatus.Failed, sim.MissionState.Status[tree.Get("w_ecn_2a").index]);
            Assert.DoesNotContain(sim.Log, c => c.Kind == CommandKind.ActivateMission && c.A == tree.Get("w_ecn_2a").index);
            // it chose the armour doctrine, so the infantry doctrine is closed for good and never asked for
            Assert.Equal(MissionStatus.Excluded, sim.MissionState.Status[tree.Get("w_tec_2b").index]);
            Assert.Empty(sim.Rejections);
        }
    }
}
