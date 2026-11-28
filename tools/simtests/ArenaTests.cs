using System.Linq;
using Xunit;

namespace Zvezda.SimTests
{
    public class ArenaTests
    {
        static readonly GameCatalog Catalog = Data.Real();

        [Fact]
        public void The_counters_count_each_event_for_its_own_player_only_and_ignore_nonsense()
        {
            var s = new MatchStats(2, Catalog.ResourceCount);
            int steel = Catalog.ResourceIndex("steel");
            s.Gather(0, steel, 10); s.Gather(0, steel, 5); s.Gather(1, steel, 7);
            s.Gather(0, steel, -3); s.Gather(5, steel, 9); s.Gather(0, 99, 9); s.Gather(-1, steel, 9);
            s.Train(0); s.Train(1); s.Train(1); s.Kill(0); s.Build(1); s.Village(0); s.Profit(1, 40); s.Profit(1, -5); s.Claim(0);
            Assert.Equal((15L, 7L), (s.Gathered[0, steel], s.Gathered[1, steel]));
            Assert.Equal((1, 2), (s.Trained[0], s.Trained[1]));
            Assert.Equal((1, 0, 0, 1), (s.Kills[0], s.Kills[1], s.Built[0], s.Built[1]));
            Assert.Equal((1, 0, 40L, 1), (s.Villages[0], s.Villages[1], s.TradeProfit[1], s.Claimed[0]));
        }

        [Fact]
        public void The_csv_line_has_as_many_cells_as_the_header_and_names_the_winning_bloc()
        {
            var ids = Catalog.ResourceIds;
            var stats = new MatchStats(2, ids.Length);
            stats.Gather(0, 0, 1234); stats.Gather(1, 1, 99); stats.Kill(1); stats.Profit(0, 77);
            var row = new ArenaRow(stats, new long[ids.Length], new long[ids.Length] ) { Run = 3, Seed = 42, Difficulty0 = "normal", Difficulty1 = "normal", Bloc0 = "east", Bloc1 = "west", WinnerSlot = 1, EndReason = "hq_destroyed", DurationS = 842.37, WallS = 61.2 };
            var header = ArenaCsv.Header(ids); var line = ArenaCsv.Line(row, ids.Length).Split(',');
            Assert.Equal(header.Length, line.Length);
            Assert.Equal("west", line[Enumerable.Range(0, header.Length).First(i => header[i] == "winner_bloc")]);
            Assert.Equal("1234", line[System.Array.IndexOf(header, "s0_gathered_steel")]);
            Assert.Equal("77", line[System.Array.IndexOf(header, "s0_trade_profit")]);
            Assert.Equal("842.4", line[System.Array.IndexOf(header, "duration_s")]);
            row.WinnerSlot = -1; row.EndReason = "timeout";
            Assert.Equal("", ArenaCsv.Line(row, ids.Length).Split(',')[System.Array.IndexOf(header, "winner_bloc")]);
        }

        [Fact]
        public void The_csv_header_equals_the_golden_header_the_python_summary_script_is_tested_against()
        {
            var golden = System.IO.File.ReadAllText(System.IO.Path.Combine(Data.Dir, "../../../../ai/tests/golden/arena_header.txt")).Trim().Split(',');
            Assert.Equal(golden, ArenaCsv.Header(Catalog.ResourceIds));
        }

        [Fact]
        public void The_plan_covers_every_difficulty_on_both_sides_with_the_same_seed_for_the_swapped_pair()
        {
            var plan = ArenaCsv.Plan(0, 1, new[] { "easy", "normal", "hard" }, 2, 100);
            Assert.Equal(12, plan.Count);
            Assert.Equal(Enumerable.Range(1, 12), plan.Select(m => m.Run));
            foreach (var d in new[] { "easy", "normal", "hard" })
            {
                Assert.Equal(4, plan.Count(m => m.Difficulty0 == d));
                Assert.Equal(2, plan.Count(m => m.Difficulty0 == d && m.Bloc0 == 0));
            }
            for (int i = 0; i < plan.Count; i += 2) { Assert.Equal(plan[i].Seed, plan[i + 1].Seed); Assert.Equal(plan[i].Bloc0, plan[i + 1].Bloc1); }
        }
    }
}
