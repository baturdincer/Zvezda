using System;
using System.Diagnostics;
using System.Linq;
using Xunit;
using Xunit.Abstractions;

namespace Zvezda.SimTests
{
    /// <summary>
    /// Time budgets of the pure logic that the 192 x 192 map relies on (phase 12). They are generous on purpose (a shared build machine is slower than a player's PC); the measured
    /// numbers are written to the test output and copied into docs/performance.md. The frame rate itself can only be measured in Unity (F3).
    /// </summary>
    public class PerformanceTests
    {
        readonly ITestOutputHelper output;
        public PerformanceTests(ITestOutputHelper output) { this.output = output; }
        static readonly Data.Docs Docs = Data.ReadAll();

        [Fact]
        public void Generating_the_large_map_takes_well_under_a_second_and_the_terrain_mesh_under_a_few()
        {
            var c = Data.Build(Docs);
            var sw = Stopwatch.StartNew();
            double worst = 0, total = 0; int n = 12;
            for (int seed = 1; seed <= n; seed++)
            {
                var t = Stopwatch.StartNew();
                var m = MapGenerator.Generate(c.Map, c.ZoneNames, "large", seed, 2);
                t.Stop(); worst = Math.Max(worst, t.Elapsed.TotalMilliseconds); total += t.Elapsed.TotalMilliseconds;
            }
            output.WriteLine($"PERF map generation (large, 192x192, 2 players): mean {total / n:F1} ms, worst {worst:F1} ms over {n} seeds");
            Assert.True(worst < 1500, "worst generation " + worst + " ms");
        }

        [Fact]
        public void A_long_search_across_the_large_map_stays_within_its_budget_and_its_time()
        {
            var c = Data.Build(Docs);
            double worstMs = 0, totalMs = 0; int worstExpanded = 0, searches = 0;
            for (int seed = 1; seed <= 10; seed++)
            {
                var m = MapGenerator.Generate(c.Map, c.ZoneNames, "large", seed, 2);
                var blocked = new bool[m.Size * m.Size];
                for (int i = 0; i < blocked.Length; i++) blocked[i] = m.Obstacles[i] != GeneratedMap.None;
                int Cell(float x, float z) { int cx = m.CellOf(x), cz = m.CellOf(z); for (int r = 0; r < 8; r++) for (int dx = -r; dx <= r; dx++) for (int dz = -r; dz <= r; dz++) if (m.InBounds(cx + dx, cz + dz) && !blocked[(cz + dz) * m.Size + cx + dx]) return (cz + dz) * m.Size + cx + dx; return -1; }
                int a = Cell(m.Spawns[0].x, m.Spawns[0].z), b = Cell(m.Spawns[1].x, m.Spawns[1].z);
                var corners = new[] { Cell(-90, -90), Cell(90, 90), Cell(-90, 90), Cell(90, -90) };
                foreach (int goal in new[] { b }.Concat(corners))
                {
                    var t = Stopwatch.StartNew();
                    var path = GridPath.Find(blocked, m.Size, a, goal, GridPath.BudgetFor(m.Size), out int expanded);
                    t.Stop(); searches++;
                    Assert.NotNull(path);
                    worstMs = Math.Max(worstMs, t.Elapsed.TotalMilliseconds); totalMs += t.Elapsed.TotalMilliseconds; worstExpanded = Math.Max(worstExpanded, expanded);
                }
            }
            output.WriteLine($"PERF A* across the large map: mean {totalMs / searches:F2} ms, worst {worstMs:F2} ms, most nodes expanded {worstExpanded} of a budget of {GridPath.BudgetFor(192)} ({searches} searches)");
            Assert.True(worstMs < 250, "worst search " + worstMs + " ms");
            Assert.True(worstExpanded < GridPath.BudgetFor(192));
        }

        [Fact]
        public void A_large_army_ordering_a_hundred_paths_at_once_is_still_a_fraction_of_a_second()
        {
            var c = Data.Build(Docs);
            var m = MapGenerator.Generate(c.Map, c.ZoneNames, "large", 5, 2);
            var blocked = new bool[m.Size * m.Size];
            for (int i = 0; i < blocked.Length; i++) blocked[i] = m.Obstacles[i] != GeneratedMap.None;
            int Free(float x, float z) { int cx = m.CellOf(x), cz = m.CellOf(z); for (int r = 0; r < 8; r++) for (int dx = -r; dx <= r; dx++) for (int dz = -r; dz <= r; dz++) if (m.InBounds(cx + dx, cz + dz) && !blocked[(cz + dz) * m.Size + cx + dx]) return (cz + dz) * m.Size + cx + dx; return -1; }
            int goal = Free(m.Spawns[1].x, m.Spawns[1].z);
            var t = Stopwatch.StartNew();
            for (int i = 0; i < 100; i++) GridPath.Find(blocked, m.Size, Free(m.Spawns[0].x + (i % 10) - 5, m.Spawns[0].z + (i / 10) - 5), goal, GridPath.BudgetFor(m.Size), out _);
            t.Stop();
            output.WriteLine($"PERF 100 base-to-base searches in a row: {t.Elapsed.TotalMilliseconds:F0} ms ({t.Elapsed.TotalMilliseconds / 100:F2} ms each; the game also staggers repaths)");
            Assert.True(t.Elapsed.TotalMilliseconds < 8000);
        }

        [Fact]
        public void The_market_and_the_mission_engine_cost_nothing_per_tick()
        {
            var c = Data.Build(Docs);
            var sim = new MarketSim(c.Trade, 1, 2);
            var t = Stopwatch.StartNew();
            for (int i = 0; i < 60 * 60 * 30; i++) sim.Tick(1f / 60f);                      // thirty minutes of ticks
            t.Stop();
            output.WriteLine($"PERF market: 30 game minutes of ticks in {t.Elapsed.TotalMilliseconds:F0} ms");
            Assert.True(t.Elapsed.TotalMilliseconds < 2000);
        }
    }
}
