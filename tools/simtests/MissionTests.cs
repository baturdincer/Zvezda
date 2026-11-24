using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Zvezda.SimTests
{
    /// <summary>A match that does just what the missions ask of it, so a test can script what happens.</summary>
    sealed class FakeMissionWorld : IMissionWorld
    {
        public readonly GameCatalog C;
        public readonly Dictionary<(int, int), int> Stocks = new Dictionary<(int, int), int>();
        public readonly HashSet<(int, string)> Centres = new HashSet<(int, string)>();
        public readonly List<(int player, string type, string text)> Notes = new List<(int, string, string)>();
        public readonly List<(int player, int tech)> Techs = new List<(int, int)>();
        public readonly Dictionary<(int, string), int> OwnedNow = new Dictionary<(int, string), int>();
        public readonly HashSet<(int, string)> Holding = new HashSet<(int, string)>();
        public FakeMissionWorld(GameCatalog c) { C = c; }
        public bool CentreReady(int p, string b) => Centres.Contains((p, b));
        public void AddResource(int p, int r, int a) { Stocks[(p, r)] = Math.Max(0, Stock(p, r) + a); }
        public int Stock(int p, int r) => Stocks.TryGetValue((p, r), out int v) ? v : 0;
        public void GrantTech(int p, int t) => Techs.Add((p, t));
        public void Notify(int p, string type, string text) => Notes.Add((p, type, text));
        public int Owned(int p, string t) => OwnedNow.TryGetValue((p, t), out int v) ? v : 0;
        public bool HoldingZone(int p, string z) => Holding.Contains((p, z));
    }

    public class MissionDataTests
    {
        static readonly GameCatalog Catalog = Data.Real();

        [Fact]
        public void Each_bloc_has_its_own_tree_of_sixteen_to_twenty_missions_in_four_branches()
        {
            Assert.Equal(2, Catalog.MissionTrees.Length);
            foreach (var t in Catalog.MissionTrees)
            {
                Assert.InRange(t.Count, 16, 20);
                Assert.Equal(4, t.Def.branches.Length);
                Assert.Equal(t.Def.branches.Length, t.Missions.Select(m => m.branch).Distinct().Count());
                Assert.True(t.Missions.Any(m => m.exclusiveIdx.Length > 0), "some missions exclude each other");
                Assert.Equal(t.FactionId, Catalog.Building(t.Def.centerBuilding).faction);
            }
            Assert.Equal("party_committee", Catalog.MissionTreeOf("east").Def.centerBuilding);
            Assert.Equal("press_office", Catalog.MissionTreeOf("west").Def.centerBuilding);
        }

        [Fact]
        public void The_East_has_time_limits_and_penalties_the_West_has_neither()
        {
            var east = Catalog.MissionTreeOf("east"); var west = Catalog.MissionTreeOf("west");
            Assert.All(east.Missions, m => { Assert.True(m.objective.timeLimit > 0); Assert.False(m.PenaltySet.IsFree); });
            Assert.All(west.Missions, m => { Assert.Equal(0, m.objective.timeLimit); Assert.True(m.PenaltySet.IsFree); });
        }

        [Fact]
        public void Exclusion_is_mutual_and_no_mission_needs_two_that_exclude_each_other_so_every_mission_can_be_completed()
        {
            foreach (var t in Catalog.MissionTrees)
            {
                foreach (var m in t.Missions)
                    foreach (int x in m.exclusiveIdx) Assert.Contains(m.index, t.Missions[x].exclusiveIdx);
                foreach (var m in t.Missions)
                {
                    var need = new HashSet<int>(); void Add(int i) { if (need.Add(i)) foreach (int r in t.Missions[i].requiresIdx) Add(r); }
                    Add(m.index);
                    foreach (int a in need) foreach (int b in t.Missions[a].exclusiveIdx) Assert.DoesNotContain(b, need);
                }
            }
        }

        [Fact]
        public void A_new_state_offers_only_the_missions_without_requirements()
        {
            foreach (var t in Catalog.MissionTrees)
            {
                var s = new MissionEngine(t).NewState();
                foreach (var m in t.Missions) Assert.Equal(m.requiresIdx.Length == 0 ? MissionStatus.Available : MissionStatus.Locked, s.Status[m.index]);
            }
        }

        [Fact]
        public void A_tree_with_a_cycle_or_an_unknown_reference_is_refused_when_it_loads()
        {
            var d = Data.ReadAll();
            var east = d.Missions.First(m => (string)m["tree"]["faction"] == "east");
            east["missions"].AsArray().First(m => (string)m["id"] == "e_ind_2")["requires"] = new System.Text.Json.Nodes.JsonArray("e_ind_5");
            Assert.Throws<InvalidOperationException>(() => Data.Build(d));
            var d2 = Data.ReadAll();
            d2.Missions.First(m => (string)m["tree"]["faction"] == "west")["missions"].AsArray().First(m => (string)m["id"] == "w_ecn_1")["requires"] = new System.Text.Json.Nodes.JsonArray("w_nothing");
            Assert.Throws<InvalidOperationException>(() => Data.Build(d2));
        }
    }

    public class MissionEngineTests
    {
        static readonly GameCatalog Catalog = Data.Real();
        static int Idx(MissionTree t, string id) => t.Get(id).index;

        static (MissionHub hub, FakeMissionWorld w) Match(int players = 2)
        {
            var w = new FakeMissionWorld(Catalog);
            w.Centres.Add((0, "party_committee")); w.Centres.Add((1, "press_office"));
            return (new MissionHub(Catalog, w, players, p => p == 0 ? "east" : "west"), w);
        }

        static MissionEvent Built(int p, string id, int n = 1) => new MissionEvent(p, "build", n, id, Catalog.Building(id).category);

        [Fact]
        public void A_mission_runs_available_active_completed_claimed_and_pays_its_reward_without_costing_anything()
        {
            var (hub, w) = Match();
            var t = hub.EngineOf(0).Tree; var s = hub.StateOf(0);
            int m = Idx(t, "e_ind_1"), next = Idx(t, "e_ind_2");
            Assert.Equal(MissionStatus.Available, s.Status[m]);
            Assert.Equal(MissionStatus.Locked, s.Status[next]);
            Assert.Null(hub.Activate(0, m, 10f));
            Assert.Equal(MissionStatus.Active, s.Status[m]);
            hub.Emit(Built(0, "kommunalka")); hub.Emit(Built(0, "kommunalka"));
            Assert.Equal(2, s.Progress[m]); Assert.Equal(MissionStatus.Active, s.Status[m]);
            hub.Emit(Built(0, "kommunalka"));
            Assert.Equal(MissionStatus.Completed, s.Status[m]);
            Assert.Contains(w.Notes, n => n.type == "MISSION_COMPLETED");
            Assert.Equal(MissionStatus.Locked, s.Status[next]);                         // not before the reward is taken
            int steel = Catalog.ResourceIndex("steel"), coal = Catalog.ResourceIndex("coal");
            Assert.Null(hub.Claim(0, m));
            Assert.Equal((100, 100), (w.Stock(0, steel), w.Stock(0, coal)));
            Assert.Equal(MissionStatus.Claimed, s.Status[m]);
            Assert.Equal(MissionStatus.Available, s.Status[next]);
            Assert.NotNull(hub.Claim(0, m));                                           // twice is refused
        }

        [Fact]
        public void Only_active_missions_count_and_an_event_counts_once_for_its_own_player()
        {
            var (hub, w) = Match();
            var t = hub.EngineOf(0).Tree; var s = hub.StateOf(0);
            hub.Emit(Built(0, "kommunalka", 3));                                       // not active yet: counts for nothing
            Assert.Equal(0, s.Progress[Idx(t, "e_ind_1")]);
            hub.Activate(0, Idx(t, "e_ind_1"), 0f);
            hub.Emit(Built(1, "kommunalka", 3));                                       // the other player's building: not mine
            Assert.Equal(0, s.Progress[Idx(t, "e_ind_1")]);
            hub.Emit(Built(0, "kolkhoz"));                                             // a different building
            Assert.Equal(0, s.Progress[Idx(t, "e_ind_1")]);
            hub.Emit(Built(0, "kommunalka", 9));
            Assert.Equal(3, s.Progress[Idx(t, "e_ind_1")]);                            // capped at the count, not 9
            hub.Emit(Built(0, "kommunalka", 4));
            Assert.Equal(3, s.Progress[Idx(t, "e_ind_1")]);                            // a completed mission does not count more
            Assert.Equal(MissionStatus.Locked, hub.StateOf(1).Status[Idx(hub.EngineOf(1).Tree, "w_ecn_2a")]);
        }

        [Fact]
        public void A_requirement_must_be_claimed_not_just_completed_and_at_most_max_active_run_at_once()
        {
            var (hub, w) = Match();
            var t = hub.EngineOf(0).Tree;
            Assert.Contains("locked", hub.Activate(0, Idx(t, "e_ind_2"), 0f));
            Assert.Null(hub.Activate(0, Idx(t, "e_ind_1"), 0f));
            Assert.Null(hub.Activate(0, Idx(t, "e_col_1"), 0f));
            hub.Emit(Built(0, "kommunalka", 3));
            Assert.Contains("locked", hub.Activate(0, Idx(t, "e_arm_1"), 0f));         // e_ind_1 is completed, not claimed
            hub.Claim(0, Idx(t, "e_ind_1"));
            Assert.Null(hub.Activate(0, Idx(t, "e_arm_1"), 0f));
            Assert.Null(hub.Activate(0, Idx(t, "e_ind_2"), 0f));
            Assert.Equal(3, hub.StateOf(0).CountIn(MissionStatus.Active));              // e_col_1, e_arm_1 and e_ind_2
            hub.StateOf(0).Status[Idx(t, "e_col_1")] = MissionStatus.Claimed; hub.EngineOf(0).Refresh(hub.StateOf(0));      // pretend it was finished: e_col_2 and e_trd_1 open up
            Assert.Null(hub.Activate(0, Idx(t, "e_col_2"), 0f));                         // three running again
            Assert.Contains("At most 3", hub.Activate(0, Idx(t, "e_trd_1"), 0f));
        }

        [Fact]
        public void The_building_that_shows_the_tree_is_needed_to_start_and_to_claim()
        {
            var (hub, w) = Match();
            w.Centres.Remove((0, "party_committee"));
            var t = hub.EngineOf(0).Tree;
            Assert.Equal("Required building missing: party_committee", hub.Activate(0, Idx(t, "e_ind_1"), 0f));
            w.Centres.Add((0, "party_committee"));
            hub.Activate(0, Idx(t, "e_ind_1"), 0f); hub.Emit(Built(0, "kommunalka", 3));
            w.Centres.Remove((0, "party_committee"));
            Assert.Equal("Required building missing: party_committee", hub.Claim(0, Idx(t, "e_ind_1")));
        }

        [Fact]
        public void Missing_the_time_limit_fails_the_mission_takes_a_small_penalty_and_it_can_be_tried_again()
        {
            var (hub, w) = Match();
            var t = hub.EngineOf(0).Tree; var s = hub.StateOf(0);
            int m = Idx(t, "e_col_1"), grain = Catalog.ResourceIndex("grain");        // limit 420 s, penalty 40 grain
            w.Stocks[(0, grain)] = 100;
            hub.Activate(0, m, 100f);
            hub.Tick(519f, 1f);
            Assert.Equal(MissionStatus.Active, s.Status[m]);
            Assert.True(hub.EngineOf(0).TimeLeft(s, m, 519f) > 0f);
            hub.Tick(520.5f, 1f);
            Assert.Equal(MissionStatus.Failed, s.Status[m]);
            Assert.Equal(60, w.Stock(0, grain));
            Assert.Contains(w.Notes, n => n.type == "MISSION_FAILED");
            Assert.Equal(MissionStatus.Locked, s.Status[Idx(t, "e_col_2")]);          // a failed mission does not unlock its follower
            Assert.Null(hub.Activate(0, m, 600f));                                      // a second try, a new deadline
            Assert.Equal(MissionStatus.Active, s.Status[m]);
            hub.Tick(900f, 1f);
            Assert.Equal(MissionStatus.Active, s.Status[m]);
            hub.Emit(Built(0, "kolkhoz", 2));
            Assert.Equal(MissionStatus.Completed, s.Status[m]);
            hub.Tick(5000f, 1f);
            Assert.Equal(MissionStatus.Completed, s.Status[m]);                        // done in time: nothing fails it later
        }

        [Fact]
        public void A_penalty_never_takes_more_than_the_player_has()
        {
            var (hub, w) = Match();
            var t = hub.EngineOf(0).Tree;
            int grain = Catalog.ResourceIndex("grain");
            w.Stocks[(0, grain)] = 10;
            hub.Activate(0, Idx(t, "e_col_1"), 0f); hub.Tick(1000f, 1f);
            Assert.Equal(0, w.Stock(0, grain));
        }

        [Fact]
        public void The_West_has_no_limits_and_a_choice_closes_the_other_path_for_good()
        {
            var (hub, w) = Match();
            var t = hub.EngineOf(1).Tree; var s = hub.StateOf(1);
            hub.Activate(1, Idx(t, "w_ecn_1"), 0f); hub.Emit(Built(1, "stock_exchange")); hub.Claim(1, Idx(t, "w_ecn_1"));
            int a = Idx(t, "w_ecn_2a"), b = Idx(t, "w_ecn_2b");
            Assert.Equal((MissionStatus.Available, MissionStatus.Available), (s.Status[a], s.Status[b]));
            Assert.Null(hub.Activate(1, a, 0f));
            Assert.Equal(MissionStatus.Excluded, s.Status[b]);
            Assert.Contains("other path", hub.Activate(1, b, 0f));
            hub.Tick(100000f, 1f);
            Assert.Equal(MissionStatus.Active, s.Status[a]);                           // no time limit
            hub.Emit(Built(1, "suburban_housing", 3)); hub.Claim(1, a);
            Assert.Equal(MissionStatus.Excluded, s.Status[b]);
            Assert.Equal(MissionStatus.Available, s.Status[Idx(t, "w_ecn_3a")]);
            Assert.Equal(MissionStatus.Locked, s.Status[Idx(t, "w_ecn_3b")]);          // behind the closed path
        }

        [Fact]
        public void Owning_things_is_measured_not_counted_and_holding_a_zone_counts_seconds_while_held()
        {
            var (hub, w) = Match();
            var t = hub.EngineOf(1).Tree; var s = hub.StateOf(1);
            // walk the Mobile Army branch to the two measured missions
            foreach (var (id, ev) in new (string, MissionEvent)[] { ("w_mob_1", Built(1, "motor_pool")), ("w_mob_2", new MissionEvent(1, "train", 2, "jeep", "scout", "light_vehicle")) })
            { hub.Activate(1, Idx(t, id), 0f); hub.Emit(ev); hub.Claim(1, Idx(t, id)); }
            int own = Idx(t, "w_mob_3"), hold = Idx(t, "w_mob_4b");
            w.OwnedNow[(1, "army")] = 12;                                              // already enough when it starts
            hub.Activate(1, own, 0f);
            Assert.Equal(MissionStatus.Completed, s.Status[own]);
            hub.Claim(1, own);
            hub.Activate(1, hold, 0f);
            for (int i = 0; i < 100; i++) hub.Tick(i, 1f);                             // not held: no progress
            Assert.Equal(0, s.Progress[hold]);
            w.Holding.Add((1, "central_junction"));
            for (int i = 0; i < 149; i++) hub.Tick(i, 1f);
            Assert.Equal(149, s.Progress[hold]); Assert.Equal(MissionStatus.Active, s.Status[hold]);
            hub.Tick(0f, 1f);
            Assert.Equal(MissionStatus.Completed, s.Status[hold]);
        }

        [Fact]
        public void Rewards_grant_resources_free_technologies_and_permanent_modifiers_that_count_like_technology_effects()
        {
            var (hub, w) = Match();
            var t = hub.EngineOf(0).Tree; var s = hub.StateOf(0);
            Assert.Equal(0f, hub.Modifier(0, "hp_bonus", "t34", "medium_tank"));
            // e_ind_4 unlocks the Stakhanovite movement for free
            foreach (var id in new[] { "e_ind_1", "e_ind_2", "e_ind_3", "e_ind_4" }) { s.Status[Idx(t, id)] = MissionStatus.Completed; }
            hub.Claim(0, Idx(t, "e_ind_4"));
            Assert.Contains((0, Catalog.Tech("stakhanovite_movement").index), w.Techs);
            // e_arm_3: +10% hit points to medium and heavy tanks
            s.Status[Idx(t, "e_arm_3")] = MissionStatus.Completed;
            hub.Claim(0, Idx(t, "e_arm_3"));
            Assert.Equal(0.1f, hub.Modifier(0, "hp_bonus", "t34", "medium_tank"), 4);
            Assert.Equal(0.1f, hub.Modifier(0, "hp_bonus", "is2", "heavy_tank"), 4);
            Assert.Equal(0f, hub.Modifier(0, "hp_bonus", "red_guard", "infantry"));
            Assert.Equal(0f, hub.Modifier(0, "damage_bonus", "t34", "medium_tank"));
            Assert.Equal(0f, hub.Modifier(1, "hp_bonus", "sherman", "medium_tank"));      // the other player's modifiers are his own
            // a trade bonus applies to every caravan
            s.Status[Idx(t, "e_trd_3")] = MissionStatus.Completed; hub.Claim(0, Idx(t, "e_trd_3"));
            Assert.Equal(0.1f, hub.Modifier(0, "trade_bonus", "supply_truck", "light_vehicle"), 4);
        }

        [Fact]
        public void The_same_scripted_events_give_the_same_state_every_time()
        {
            string Run()
            {
                var (hub, w) = Match();
                var t = hub.EngineOf(0).Tree;
                hub.Activate(0, Idx(t, "e_ind_1"), 5f); hub.Activate(0, Idx(t, "e_col_1"), 5f);
                hub.Emit(Built(0, "kommunalka", 2)); hub.Emit(Built(0, "kolkhoz", 1)); hub.Emit(Built(0, "kommunalka"));
                hub.Claim(0, Idx(t, "e_ind_1")); hub.Tick(500f, 1f);
                return string.Join(",", hub.StateOf(0).Status) + "|" + string.Join(",", hub.StateOf(0).Progress);
            }
            Assert.Equal(Run(), Run());
        }

        [Fact]
        public void Objective_targets_match_ids_roles_classes_and_categories()
        {
            var (hub, w) = Match();
            var t = hub.EngineOf(0).Tree; var s = hub.StateOf(0);
            s.Status[Idx(t, "e_arm_1")] = MissionStatus.Active;                         // train 8 red_guard
            hub.Emit(new MissionEvent(0, "train", 3, "opolchenets", "militia", "infantry"));
            Assert.Equal(0, s.Progress[Idx(t, "e_arm_1")]);
            hub.Emit(new MissionEvent(0, "train", 8, "red_guard", "line_infantry", "infantry"));
            Assert.Equal(MissionStatus.Completed, s.Status[Idx(t, "e_arm_1")]);
            s.Status[Idx(t, "e_arm_3")] = MissionStatus.Active;                         // train 4 medium_tank (an armour class)
            hub.Emit(new MissionEvent(0, "train", 4, "t34", "armor", "medium_tank"));
            Assert.Equal(MissionStatus.Completed, s.Status[Idx(t, "e_arm_3")]);
            s.Status[Idx(t, "e_arm_4")] = MissionStatus.Active;                         // kill any
            hub.Emit(new MissionEvent(0, "kill", 15, "t34", "medium_tank", "unit", "any"));
            Assert.Equal(MissionStatus.Completed, s.Status[Idx(t, "e_arm_4")]);
        }
    }
}

namespace Zvezda.SimTests
{
    public class MissionTextTests
    {
        static readonly GameCatalog Catalog = Data.Real();

        [Fact]
        public void Every_mission_of_both_blocs_can_be_described_in_words()
        {
            foreach (var t in Catalog.MissionTrees)
            {
                var faction = Catalog.Faction(t.FactionId);
                foreach (var m in t.Missions)
                {
                    Assert.False(string.IsNullOrWhiteSpace(MissionText.Objective(Catalog, m, faction)), m.id);
                    Assert.False(string.IsNullOrWhiteSpace(MissionText.Reward(Catalog, m, faction)), m.id);
                }
            }
            var east = Catalog.MissionTreeOf("east");
            Assert.StartsWith("Build 3 x Kommunalka", MissionText.Objective(Catalog, east.Get("e_ind_1"), Catalog.Faction("east")));
            Assert.Contains("+10% hit points to", MissionText.Reward(Catalog, east.Get("e_arm_3"), Catalog.Faction("east")));
            Assert.Equal("40 coal", MissionText.Penalty(Catalog, east.Get("e_ind_1"), Catalog.Faction("east")));
            Assert.Equal("", MissionText.Penalty(Catalog, Catalog.MissionTreeOf("west").Get("w_ecn_1"), Catalog.Faction("west")));
        }
    }
}
