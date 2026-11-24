using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Zvezda.SimTests
{
    /// <summary>Phase 9: the deterministic map generator (Sim/Map): same seed same map, fairness, connectivity, no overlaps, minimum distances.</summary>
    public class MapTests
    {
        static readonly Data.Docs Docs = Data.ReadAll();
        static readonly MapDef Template = Data.Build(Docs).Map;
        static readonly ZoneNameDef[] Names = Data.Build(Docs).ZoneNames;

        static GeneratedMap Make(int seed, string preset = "large", int players = 2) => MapGenerator.Generate(Template, Names, preset, seed, players);

        static float D(float ax, float az, float bx, float bz) => (float)Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

        // ---- the random numbers -----------------------------------------------------------------------------
        [Fact]
        public void The_random_number_sequence_is_fixed_so_a_map_is_the_same_in_every_runtime()
        {
            var r = new Prng(123);
            Assert.Equal(new[] { 1020130592, 682321720, 163655296, 1379785544, 172906821 }, Enumerable.Range(0, 5).Select(_ => r.Next()).ToArray());
            var f = new Prng(7);
            for (int i = 0; i < 1000; i++) { float x = f.Float(); Assert.InRange(x, 0f, 0.99999994f); }
            Assert.Equal(new Prng(5).Next(1000), new Prng(5).Next(1000));
        }

        [Fact]
        public void Stages_have_independent_streams()
        {
            Assert.NotEqual(Prng.Stage(9, 1).Next(), Prng.Stage(9, 2).Next());
            Assert.Equal(Prng.Stage(9, 3).Next(), Prng.Stage(9, 3).Next());
        }

        // ---- determinism ------------------------------------------------------------------------------------
        [Theory]
        [InlineData(1)] [InlineData(42)] [InlineData(123456)] [InlineData(999999)]
        public void The_same_seed_gives_the_same_map_down_to_every_cell(int seed)
        {
            var a = Make(seed); var b = Make(seed);
            Assert.Equal(a.Obstacles, b.Obstacles);
            Assert.Equal(a.Nodes.Select(n => (n.type, n.x, n.z, n.amount)), b.Nodes.Select(n => (n.type, n.x, n.z, n.amount)));
            Assert.Equal(a.Spawns.Select(s => (s.x, s.z)), b.Spawns.Select(s => (s.x, s.z)));
            Assert.Equal(a.Villages.Select(v => (v.X, v.Z)), b.Villages.Select(v => (v.X, v.Z)));
            Assert.Equal(a.Colonies.Select(v => (v.X, v.Z)), b.Colonies.Select(v => (v.X, v.Z)));
            Assert.Equal(a.Rails.Select(r => (r.X0, r.Z0, r.X1, r.Z1)), b.Rails.Select(r => (r.X0, r.Z0, r.X1, r.Z1)));
        }

        [Fact]
        public void Different_seeds_give_different_maps()
        {
            var maps = Enumerable.Range(1, 12).Select(s => Make(s)).ToList();
            for (int i = 0; i < maps.Count; i++)
                for (int j = i + 1; j < maps.Count; j++)
                {
                    Assert.NotEqual(maps[i].Obstacles, maps[j].Obstacles);
                    Assert.NotEqual(maps[i].Villages.Select(v => (v.X, v.Z)), maps[j].Villages.Select(v => (v.X, v.Z)));
                }
        }

        [Fact]
        public void A_generated_map_does_not_depend_on_what_was_generated_before()
        {
            var first = Make(77);
            Make(1); Make(2, "small"); Make(3, "standard", 4);
            Assert.Equal(first.Obstacles, Make(77).Obstacles);
        }

        // ---- sizes, zones, spawns ---------------------------------------------------------------------------
        [Theory]
        [InlineData("small", 96)] [InlineData("standard", 144)] [InlineData("large", 192)]
        public void The_presets_have_their_size_and_the_zone_grid_covers_the_map(string preset, int size)
        {
            var m = Make(5, preset);
            Assert.Equal(size, m.Size); Assert.Equal(size * size, m.Obstacles.Length);
            Assert.Equal(25, m.Zones.Length);
            Assert.Equal(25, m.Zones.Select(z => z.id).Distinct().Count());
            Assert.Contains(m.Zones, z => z.id == "central_junction" && Math.Abs(z.centerX) < 0.01f && Math.Abs(z.centerZ) < 0.01f);
            Assert.All(m.Zones, z => Assert.Equal(size / 10f, z.halfSize, 1));
            foreach (var s in m.Spawns) Assert.Contains(m.Zones, z => z.id == s.zone);
        }

        [Fact]
        public void The_default_map_of_the_catalog_is_the_large_one()
        {
            var c = Data.Build(Docs);
            Assert.Equal(192, c.Map.mapSize);
            Assert.Equal(2, c.Map.spawns.Length);
            Assert.True(c.Map.resourceNodes.Length >= 20);
            Assert.NotNull(c.Generated);
            int v = c.MapVersion;
            c.UseMap("small", 9, 2);
            Assert.Equal(96, c.Map.mapSize); Assert.Equal(v + 1, c.MapVersion);
            Assert.Equal("central_junction", c.ZoneAt(0f, 0f).id);
        }

        [Theory]
        [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)] [InlineData(6)] [InlineData(7)] [InlineData(8)]
        public void Every_player_count_gets_its_spawn_points_at_the_same_distance_from_the_centre(int players)
        {
            var m = Make(11, "large", players);
            Assert.Equal(players, m.Spawns.Length);
            float d0 = D(0, 0, m.Spawns[0].x, m.Spawns[0].z);
            foreach (var s in m.Spawns) Assert.InRange(D(0, 0, s.x, s.z), d0 - 1.5f, d0 + 1.5f);
            for (int i = 0; i < players; i++) for (int j = i + 1; j < players; j++) Assert.True(D(m.Spawns[i].x, m.Spawns[i].z, m.Spawns[j].x, m.Spawns[j].z) > 40f);
        }

        // ---- fairness ---------------------------------------------------------------------------------------
        static List<float> SortedDistances(SpawnDef s, IEnumerable<(float x, float z)> points) => points.Select(p => D(s.x, s.z, p.x, p.z)).OrderBy(x => x).ToList();

        [Theory]
        [InlineData(2)] [InlineData(4)]
        public void Every_player_has_the_same_deposits_at_the_same_distances_and_the_same_totals(int players)
        {
            for (int seed = 1; seed <= 20; seed++)
                foreach (var preset in new[] { "small", "standard", "large" })
                {
                    var m = Make(seed, preset, players);
                    foreach (var type in m.Nodes.Select(n => n.type).Distinct())
                    {
                        var mine = m.Nodes.Where(n => n.type == type).ToList();
                        var d0 = SortedDistances(m.Spawns[0], mine.Select(n => (n.x, n.z)));
                        var total0 = mine.Where(n => D(m.Spawns[0].x, m.Spawns[0].z, n.x, n.z) < m.Size * 0.6f).Sum(n => n.amount);
                        for (int k = 1; k < players; k++)
                        {
                            var dk = SortedDistances(m.Spawns[k], mine.Select(n => (n.x, n.z)));
                            for (int i = 0; i < d0.Count; i++) Assert.InRange(dk[i], d0[i] - 0.01f, d0[i] + 0.01f);
                            var totalK = mine.Where(n => D(m.Spawns[k].x, m.Spawns[k].z, n.x, n.z) < m.Size * 0.6f).Sum(n => n.amount);
                            Assert.InRange(totalK, total0 * 0.95, total0 * 1.05);                       // the brief asks for +-5%; by construction it is exact
                        }
                    }
                }
        }

        [Theory]
        [InlineData(2)] [InlineData(4)]
        public void Every_player_is_equally_close_to_the_villages_and_to_the_trade_colonies(int players)
        {
            for (int seed = 1; seed <= 20; seed++)
                foreach (var preset in new[] { "small", "standard", "large" })
                {
                    var m = Make(seed, preset, players);
                    foreach (var set in new[] { m.Villages, m.Colonies })
                    {
                        var d0 = SortedDistances(m.Spawns[0], set.Select(v => (v.X, v.Z)));
                        for (int k = 1; k < players; k++)
                        {
                            var dk = SortedDistances(m.Spawns[k], set.Select(v => (v.X, v.Z)));
                            for (int i = 0; i < d0.Count; i++) Assert.InRange(dk[i], d0[i] - 0.01f, d0[i] + 0.01f);
                        }
                    }
                }
        }

        [Fact]
        public void Other_player_counts_are_fair_to_within_the_rounding_of_whole_units()
        {
            foreach (int players in new[] { 3, 5, 6 })
            {
                var m = Make(8, "large", players);
                var d0 = SortedDistances(m.Spawns[0], m.Nodes.Select(n => (n.x, n.z)));
                for (int k = 1; k < players; k++)
                {
                    var dk = SortedDistances(m.Spawns[k], m.Nodes.Select(n => (n.x, n.z)));
                    for (int i = 0; i < d0.Count; i++) Assert.InRange(dk[i], d0[i] - 2.5f, d0[i] + 2.5f);
                }
            }
        }

        [Fact]
        public void Obstacles_are_symmetric_too_so_the_routes_are_as_long_for_everyone()
        {
            foreach (int players in new[] { 2, 4 })
                for (int seed = 1; seed <= 15; seed++)
                {
                    var m = Make(seed, "large", players);
                    for (int x = 0; x < m.Size; x += 3)
                        for (int z = 0; z < m.Size; z += 3)
                        {
                            MapGenerator.Rotate(players, 1, m.CenterOf(x), m.CenterOf(z), out float rx, out float rz);
                            Assert.Equal(m.ObstacleAt(x, z), m.ObstacleAt(m.CellOf(rx), m.CellOf(rz)));
                        }
                }
        }

        // ---- connectivity -----------------------------------------------------------------------------------
        [Fact]
        public void Every_spawn_village_colony_and_deposit_can_be_reached_on_every_map()
        {
            for (int seed = 1; seed <= 80; seed++)
                foreach (var preset in new[] { "small", "standard", "large" })
                    foreach (int players in new[] { 2, 3, 4 })
                        Assert.True(MapGenerator.Reachable(Make(seed, preset, players)), "seed " + seed + " " + preset + " x" + players);
        }

        [Fact]
        public void Reachability_is_checked_with_an_independent_flood_fill_that_may_also_cut_corners()
        {
            for (int seed = 1; seed <= 20; seed++)
            {
                var m = Make(seed);
                int n = m.Size; var seen = new bool[n * n]; var q = new Queue<int>();
                int s = m.CellOf(m.Spawns[0].z) * n + m.CellOf(m.Spawns[0].x); seen[s] = true; q.Enqueue(s);
                while (q.Count > 0)
                {
                    int c = q.Dequeue();
                    for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++)
                    {
                        int nx = c % n + dx, nz = c / n + dz;
                        if (!m.InBounds(nx, nz) || seen[nz * n + nx] || m.Blocked(nx, nz)) continue;
                        seen[nz * n + nx] = true; q.Enqueue(nz * n + nx);
                    }
                }
                foreach (var p in m.Villages) Assert.True(seen[m.CellOf(p.Z) * n + m.CellOf(p.X)]);
                foreach (var p in m.Colonies) Assert.True(seen[m.CellOf(p.Z) * n + m.CellOf(p.X)]);
                foreach (var sp in m.Spawns) Assert.True(seen[m.CellOf(sp.z) * n + m.CellOf(sp.x)]);
            }
        }

        [Fact]
        public void The_generator_places_everything_it_was_asked_to_without_dropping_anything()
        {
            for (int seed = 1; seed <= 30; seed++)
                foreach (var preset in new[] { "small", "standard", "large" })
                {
                    var m = Make(seed, preset);
                    var p = Template.presets.First(x => x.id == preset);
                    Assert.True(m.Warnings.Count == 0, preset + " seed " + seed + ": " + string.Join("; ", m.Warnings));
                    Assert.Equal(p.villages / 2 * 2, m.Villages.Length);
                    Assert.Equal(p.colonies / 2 * 2, m.Colonies.Length);
                    var expected = Template.resourcePlan.Sum(plan => (plan.home?.Sum(h => h.count) ?? 0) * 2 + (plan.shared?.Sum(h => h.count) ?? 0) * 2);
                    Assert.Equal(expected, m.Nodes.Length);
                }
        }

        // ---- no overlaps, minimum distances ----------------------------------------------------------------
        [Fact]
        public void Nothing_overlaps_and_the_minimum_distances_hold()
        {
            for (int seed = 1; seed <= 30; seed++)
                foreach (var preset in new[] { "small", "standard", "large" })
                {
                    var m = Make(seed, preset);
                    var points = new List<(string what, float x, float z)>();
                    points.AddRange(m.Spawns.Select(s => ("spawn", s.x, s.z)));
                    points.AddRange(m.Nodes.Select(n => ("node", n.x, n.z)));
                    points.AddRange(m.Villages.Select(v => ("village", v.X, v.Z)));
                    points.AddRange(m.Colonies.Select(v => ("colony", v.X, v.Z)));
                    for (int i = 0; i < points.Count; i++)
                    {
                        Assert.True(Math.Abs(points[i].x) <= m.Half - 5f && Math.Abs(points[i].z) <= m.Half - 5f, points[i].what + " too close to the edge");
                        for (int j = i + 1; j < points.Count; j++)
                            Assert.True(D(points[i].x, points[i].z, points[j].x, points[j].z) >= 6f, points[i].what + " overlaps " + points[j].what + " (seed " + seed + ")");
                    }
                    // villages and colonies keep their distance from every spawn point, and from each other
                    foreach (var s in m.Spawns)
                    {
                        foreach (var v in m.Villages) Assert.True(D(s.x, s.z, v.X, v.Z) >= m.Size * 0.26f - 0.01f, "village too close to a spawn");
                        foreach (var c in m.Colonies) Assert.True(D(s.x, s.z, c.X, c.Z) >= m.Size * 0.30f - 0.01f, "colony too close to a spawn");
                        foreach (var n in m.Nodes) Assert.True(D(s.x, s.z, n.x, n.z) >= 10f - 0.01f, "deposit on the base");
                    }
                    foreach (var a in m.Villages) foreach (var b in m.Villages) if (a != b) Assert.True(D(a.X, a.Z, b.X, b.Z) >= m.Size * 0.16f - 0.01f);
                    foreach (var a in m.Colonies) foreach (var b in m.Colonies) if (a != b) Assert.True(D(a.X, a.Z, b.X, b.Z) >= m.Size * 0.20f - 0.01f);
                    foreach (var a in m.Villages) foreach (var b in m.Colonies) Assert.True(D(a.X, a.Z, b.X, b.Z) >= m.Size * 0.10f);
                    // nothing stands on an obstacle: deposits (2 x 2), settlements (3 x 3) and the base (a 14 radius)
                    foreach (var n in m.Nodes)
                        for (int x = -2; x <= 1; x++) for (int z = -2; z <= 1; z++) Assert.False(m.Blocked(m.CellOf(n.x + x), m.CellOf(n.z + z)) , "obstacle on a deposit");
                    foreach (var v in m.Villages.Concat(m.Colonies))
                        for (int x = -2; x <= 2; x++) for (int z = -2; z <= 2; z++) Assert.False(m.Blocked(m.CellOf(v.X + x), m.CellOf(v.Z + z)), "obstacle on a settlement");
                    foreach (var s in m.Spawns)
                        for (int x = -14; x <= 14; x++) for (int z = -14; z <= 14; z++) if (x * x + z * z <= 14 * 14) Assert.False(m.Blocked(m.CellOf(s.x + x), m.CellOf(s.z + z)), "obstacle on a base");
                }
        }

        [Fact]
        public void Large_maps_have_all_three_kinds_of_obstacle_and_leave_most_of_the_ground_free()
        {
            int lakes = 0, rocks = 0, forests = 0;
            for (int seed = 1; seed <= 20; seed++)
            {
                var m = Make(seed);
                int l = m.CountObstacleCells(GeneratedMap.Lake), r = m.CountObstacleCells(GeneratedMap.Rock), f = m.CountObstacleCells(GeneratedMap.Forest);
                lakes += l > 0 ? 1 : 0; rocks += r > 0 ? 1 : 0; forests += f > 0 ? 1 : 0;
                Assert.True(l + r + f < m.Size * m.Size * 0.25, "too much of the map is blocked");
            }
            Assert.Equal(20, lakes); Assert.True(rocks >= 18 && forests >= 18);
        }

        [Fact]
        public void A_trade_colony_has_a_coastal_lake_close_by_on_its_outer_side()
        {
            for (int seed = 1; seed <= 20; seed++)
            {
                var m = Make(seed);
                foreach (var c in m.Colonies)
                {
                    bool lake = false;
                    for (int x = -20; x <= 20 && !lake; x++) for (int z = -20; z <= 20 && !lake; z++) lake = m.ObstacleAt(m.CellOf(c.X + x), m.CellOf(c.Z + z)) == GeneratedMap.Lake;
                    Assert.True(lake, "no lake near colony (seed " + seed + ")");
                }
            }
        }

        [Fact]
        public void Villages_and_colonies_are_given_zones_that_exist()
        {
            var m = Make(3);
            foreach (var v in m.Villages.Concat(m.Colonies)) Assert.Contains(m.Zones, z => z.id == v.Zone);
            Assert.Equal(m.Villages.Length, m.Villages.Select(v => v.Id).Distinct().Count());
        }

        [Fact]
        public void The_generated_map_def_is_a_full_replacement_of_the_old_hand_written_one()
        {
            var m = Make(4); var def = m.ToMapDef(Template);
            Assert.Equal(192, def.mapSize); Assert.Equal(25, def.zones.Length); Assert.Equal(Template.gatherAmount, def.gatherAmount);
            Assert.Equal(m.Nodes.Length, def.resourceNodes.Length); Assert.Equal(2, def.spawns.Length);
            Assert.Contains(def.resourceNodes, n => n.type == "rare_metals");
            Assert.All(new[] { "steel", "coal", "oil", "rare_metals" }, t => Assert.Contains(def.resourceNodes, n => n.type == t));
        }
    }
}

namespace Zvezda.SimTests
{
    /// <summary>The ground, lakes, rocks, trees and railway are drawn from the generated map by pure C# (TerrainMesh).</summary>
    public class TerrainTests
    {
        static readonly Data.Docs Docs = Data.ReadAll();
        static GeneratedMap Make(int seed, string preset = "large") { var c = Data.Build(Docs); return MapGenerator.Generate(c.Map, c.ZoneNames, preset, seed, 2); }

        static string Fingerprint(MeshData m)
        {
            ulong h = 1469598103934665603UL;
            foreach (float f in m.Pos) h = (h ^ (uint)BitConverter.SingleToInt32Bits(f)) * 1099511628211UL;
            foreach (byte b in m.Rgba) h = (h ^ b) * 1099511628211UL;
            foreach (int t in m.Tri) h = (h ^ (uint)t) * 1099511628211UL;
            return h.ToString("x");
        }

        [Fact]
        public void The_same_map_gives_the_same_terrain_and_another_seed_a_different_one()
        {
            var a = TerrainMesh.Build(Make(5)); var b = TerrainMesh.Build(Make(5)); var c = TerrainMesh.Build(Make(6));
            Assert.Equal(Fingerprint(a.Ground), Fingerprint(b.Ground)); Assert.Equal(Fingerprint(a.Obstacles), Fingerprint(b.Obstacles)); Assert.Equal(Fingerprint(a.Rails), Fingerprint(b.Rails));
            Assert.NotEqual(Fingerprint(a.Ground), Fingerprint(c.Ground)); Assert.NotEqual(Fingerprint(a.Obstacles), Fingerprint(c.Obstacles));
        }

        [Theory]
        [InlineData("small", 96)] [InlineData("standard", 144)] [InlineData("large", 192)]
        public void The_ground_has_a_vertex_every_unit_covering_the_whole_map(string preset, int size)
        {
            var g = TerrainMesh.Build(Make(2, preset)).Ground;
            Assert.Equal((size + 1) * (size + 1), g.VertexCount);
            Assert.Equal(size * size * 6, g.Tri.Count);
            Assert.Equal(-size / 2f, g.Pos[0]); Assert.Equal(size / 2f, g.Pos[g.Pos.Count - 3]);
            Assert.All(g.Tri, i => Assert.InRange(i, 0, g.VertexCount - 1));
        }

        [Fact]
        public void Every_ground_triangle_faces_up_and_every_normal_has_unit_length()
        {
            var t = TerrainMesh.Build(Make(3));
            var g = t.Ground;
            for (int k = 0; k < g.Tri.Count; k += 3)
            {
                int a = g.Tri[k], b = g.Tri[k + 1], c = g.Tri[k + 2];
                float ux = g.Pos[b * 3] - g.Pos[a * 3], uz = g.Pos[b * 3 + 2] - g.Pos[a * 3 + 2], vx = g.Pos[c * 3] - g.Pos[a * 3], vz = g.Pos[c * 3 + 2] - g.Pos[a * 3 + 2];
                Assert.True(uz * vx - ux * vz > 0f, "a ground triangle faces down");        // y component of u x v for (x, z) -> up is positive uz*vx-ux*vz
            }
            foreach (var m in new[] { t.Ground, t.Obstacles, t.Rails })
                for (int i = 0; i < m.VertexCount; i++)
                    Assert.InRange(Math.Sqrt(m.Nrm[i * 3] * m.Nrm[i * 3] + m.Nrm[i * 3 + 1] * m.Nrm[i * 3 + 1] + m.Nrm[i * 3 + 2] * m.Nrm[i * 3 + 2]), 0.98, 1.02);
        }

        [Fact]
        public void Decoration_triangles_are_wound_to_agree_with_their_normals_and_stay_on_the_map()
        {
            var t = TerrainMesh.Build(Make(4));
            foreach (var m in new[] { t.Obstacles, t.Rails })
            {
                Assert.True(m.Tri.Count > 0);
                for (int k = 0; k < m.Tri.Count; k += 3)
                {
                    int a = m.Tri[k], b = m.Tri[k + 1], c = m.Tri[k + 2];
                    float ux = m.Pos[b * 3] - m.Pos[a * 3], uy = m.Pos[b * 3 + 1] - m.Pos[a * 3 + 1], uz = m.Pos[b * 3 + 2] - m.Pos[a * 3 + 2];
                    float vx = m.Pos[c * 3] - m.Pos[a * 3], vy = m.Pos[c * 3 + 1] - m.Pos[a * 3 + 1], vz = m.Pos[c * 3 + 2] - m.Pos[a * 3 + 2];
                    float nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
                    Assert.True(nx * m.Nrm[a * 3] + ny * m.Nrm[a * 3 + 1] + nz * m.Nrm[a * 3 + 2] > 0f, "a triangle is wound against its normal");
                }
                for (int i = 0; i < m.VertexCount; i++)
                {
                    Assert.InRange(m.Pos[i * 3], -97f, 97f); Assert.InRange(m.Pos[i * 3 + 2], -97f, 97f); Assert.InRange(m.Pos[i * 3 + 1], -0.01f, 6f);
                }
            }
        }

        [Fact]
        public void The_mesh_sizes_stay_within_a_budget_a_phone_class_gpu_could_draw()
        {
            for (int seed = 1; seed <= 10; seed++)
            {
                var t = TerrainMesh.Build(Make(seed));
                Assert.True(t.Ground.Tri.Count / 3 < 80000 && t.Obstacles.Tri.Count / 3 < 120000 && t.Rails.Tri.Count / 3 < 40000,
                            $"seed {seed}: ground {t.Ground.Tri.Count / 3} obstacles {t.Obstacles.Tri.Count / 3} rails {t.Rails.Tri.Count / 3}");
            }
        }

        [Fact]
        public void Lakes_are_drawn_where_the_obstacle_grid_has_water_and_nowhere_else()
        {
            var map = Make(7); var t = TerrainMesh.Build(map);
            int lakeCells = map.CountObstacleCells(GeneratedMap.Lake);
            int bluish = 0;
            for (int i = 0; i < t.Obstacles.VertexCount; i++) if (t.Obstacles.Rgba[i * 4 + 2] > t.Obstacles.Rgba[i * 4] * 2 && t.Obstacles.Pos[i * 3 + 1] < 0.1f) bluish++;
            Assert.Equal(lakeCells * 6, bluish);                           // two triangles of three vertices per water cell
        }
    }
}

namespace Zvezda.SimTests
{
    /// <summary>Phase 9 security: what the AI may be told about neutral settlements, and the village tribute rules.</summary>
    public class NeutralTests
    {
        static NeutralSighting S(string kind, string zone, int owner = -1, bool explored = true, bool visible = false, bool mine = false) =>
            new NeutralSighting { Kind = kind, Zone = zone, Owner = owner, Explored = explored, Visible = visible, Mine = mine };

        [Fact]
        public void A_settlement_the_player_has_never_seen_is_not_mentioned_at_all()
        {
            var lines = NeutralReport.Build(new[] { S("village", "east_mine", explored: false), S("trade_colony", "north_rail", explored: false), S("village", "west_mine", explored: true) });
            Assert.Single(lines);
            Assert.Equal("west_mine", lines[0].Zone);
            Assert.DoesNotContain(lines, l => l.Zone == "east_mine" || l.Zone == "north_rail");
        }

        [Fact]
        public void The_owner_is_only_told_while_the_settlement_is_in_sight_and_an_enemy_is_never_named()
        {
            Assert.Equal("neutral", NeutralReport.OwnerLabel(S("village", "z", -1, visible: true)));
            Assert.Equal("enemy", NeutralReport.OwnerLabel(S("village", "z", 1, visible: true)));
            Assert.Equal("unknown", NeutralReport.OwnerLabel(S("village", "z", 1, visible: false)));             // seen earlier, out of sight now
            Assert.Equal("unknown", NeutralReport.OwnerLabel(S("village", "z", -1, visible: false)));            // it may have been bought since
            Assert.Equal("yours", NeutralReport.OwnerLabel(S("village", "z", 0, visible: false, mine: true)));
            // whichever enemy it is and whichever bloc, the label is the same word
            Assert.Equal(NeutralReport.OwnerLabel(S("village", "z", 1, visible: true)), NeutralReport.OwnerLabel(S("village", "z", 5, visible: true)));
        }

        [Fact]
        public void Settlements_are_grouped_by_kind_zone_and_owner_in_a_stable_order()
        {
            var lines = NeutralReport.Build(new[] { S("village", "b", visible: true), S("village", "a", visible: true), S("village", "a", visible: true), S("trade_colony", "c") });
            Assert.Equal(new[] { "trade_colony c unknown 1", "village a neutral 2", "village b neutral 1" }, lines.Select(l => $"{l.Kind} {l.Zone} {l.Owner} {l.Count}").ToArray());
        }

        [Fact]
        public void The_report_never_carries_coordinates()
        {
            var props = typeof(NeutralLine).GetFields().Select(f => f.Name.ToLowerInvariant()).ToArray();
            Assert.DoesNotContain(props, p => p == "x" || p == "z" || p.Contains("pos") || p.Contains("coord"));
        }

        // ---- tribute --------------------------------------------------------------------------------------
        static Budget Rich(GameCatalog c, int currency)
        {
            var s = c.NewResourceSet(); s[c.ResourceIndex("currency")] = currency; return new Budget(s, 10);
        }

        [Fact]
        public void The_tribute_needs_a_unit_next_to_the_village_the_money_and_no_defending_owner()
        {
            var c = Data.Build(Data.ReadAll());
            var cost = VillageRules.TributeCost(c.Map.village, c);
            Assert.Equal(60, cost[c.ResourceIndex("currency")]);
            Assert.Null(VillageRules.CheckTribute(0, -1, true, false, cost, Rich(c, 100)));                    // a neutral village
            Assert.Null(VillageRules.CheckTribute(0, 1, true, false, cost, Rich(c, 100)));                     // from an owner who has nobody there
            Assert.NotNull(VillageRules.CheckTribute(0, 1, true, true, cost, Rich(c, 100)));                   // defended
            Assert.NotNull(VillageRules.CheckTribute(0, -1, false, false, cost, Rich(c, 100)));                // nobody next to it
            Assert.Equal("Insufficient resources", VillageRules.CheckTribute(0, -1, true, false, cost, Rich(c, 59)));
            Assert.NotNull(VillageRules.CheckTribute(0, 0, true, false, cost, Rich(c, 100)));                  // already yours
            Assert.NotNull(VillageRules.CheckTribute(-1, -1, true, false, cost, Rich(c, 100)));
        }

        [Fact]
        public void A_village_yields_grain_and_currency_that_pay_the_tribute_back_in_a_few_minutes()
        {
            var c = Data.Build(Data.ReadAll());
            var give = VillageRules.Yield(c.Map.village, c);
            float perMinute = 60f / c.Map.village.interval;
            Assert.Equal(6, give[c.ResourceIndex("grain")]); Assert.Equal(2, give[c.ResourceIndex("currency")]);
            float payback = 60f / (give[c.ResourceIndex("currency")] * perMinute);
            Assert.InRange(payback, 3f, 8f);
        }

        [Fact]
        public void A_unit_that_may_pay_the_tribute_can_also_see_the_village()
        {
            // the host refuses an order at a place the payer cannot see, so the tribute range must lie inside the sight of every unit
            var c = Data.Build(Data.ReadAll());
            var v = c.Map.village;
            float reach = v.tributeRange + v.size * 0.5f + 0.4f;
            foreach (var u in c.Units) Assert.True(reach <= u.sight, u.id + " sees " + u.sight + " but the tribute reaches " + reach);
        }

        [Fact]
        public void The_tribute_command_survives_the_wire()
        {
            var cmd = new GameCommand { Kind = CommandKind.Tribute, A = 77, Ids = new[] { 5, 6 } };
            Assert.True(GameCommand.TryDecode(cmd.Encode(), out var back));
            Assert.Equal(CommandKind.Tribute, back.Kind); Assert.Equal(77, back.A);
            Assert.False(GameCommand.TryDecode("17|1|0|0|0.0|0.0|", out _));
        }

        [Fact]
        public void The_trade_commands_survive_the_wire()
        {
            var trade = new GameCommand { Kind = CommandKind.MarketTrade, A = 2, B = 1, C = 5 };
            Assert.True(GameCommand.TryDecode(trade.Encode(), out var t));
            Assert.Equal(CommandKind.MarketTrade, t.Kind); Assert.Equal((2, 1, 5), (t.A, t.B, t.C));
            var route = new GameCommand { Kind = CommandKind.StartRoute, A = 90, B = 3, C = 4, X = 1f, Ids = new[] { 8, 9 } };
            Assert.True(GameCommand.TryDecode(route.Encode(), out var r));
            Assert.Equal(CommandKind.StartRoute, r.Kind); Assert.Equal((90, 3, 4), (r.A, r.B, r.C)); Assert.Equal(1f, r.X); Assert.Equal(new[] { 8, 9 }, r.Ids);
        }
    }
}

namespace Zvezda.SimTests
{
    /// <summary>Long routes on the 192 map: the grid search must reach every place of every generated map within its budget.</summary>
    public class PathTests
    {
        static readonly Data.Docs Docs = Data.ReadAll();
        static GeneratedMap Make(int seed, string preset = "large") { var c = Data.Build(Docs); return MapGenerator.Generate(c.Map, c.ZoneNames, preset, seed, 2); }

        static bool[] Grid(GeneratedMap m)
        {
            var blocked = new bool[m.Size * m.Size];
            for (int i = 0; i < blocked.Length; i++) blocked[i] = m.Obstacles[i] != GeneratedMap.None;
            foreach (var d in m.Nodes)                                                 // deposits block their 2 x 2 cells, as in GridMap
            {
                int cx = m.CellOf(d.x), cz = m.CellOf(d.z);
                for (int x = cx - 1; x <= cx; x++) for (int z = cz - 1; z <= cz; z++) if (m.InBounds(x, z)) blocked[z * m.Size + x] = true;
            }
            return blocked;
        }

        static int FreeCellNear(GeneratedMap m, bool[] blocked, float wx, float wz)
        {
            int cx = m.CellOf(wx), cz = m.CellOf(wz);
            for (int r = 0; r < 8; r++)
                for (int dx = -r; dx <= r; dx++) for (int dz = -r; dz <= r; dz++)
                    if (m.InBounds(cx + dx, cz + dz) && !blocked[(cz + dz) * m.Size + cx + dx]) return (cz + dz) * m.Size + cx + dx;
            return -1;
        }

        [Fact]
        public void The_budget_grows_with_the_map_and_never_drops_below_the_old_one()
        {
            Assert.Equal(6000, GridPath.BudgetFor(96));
            Assert.Equal(18432, GridPath.BudgetFor(192));
        }

        [Fact]
        public void Every_spawn_village_colony_and_deposit_can_be_reached_from_the_first_spawn_within_the_budget()
        {
            int worst = 0;
            for (int seed = 1; seed <= 25; seed++)
            {
                var m = Make(seed); var blocked = Grid(m);
                int start = FreeCellNear(m, blocked, m.Spawns[0].x, m.Spawns[0].z);
                var goals = m.Spawns.Skip(1).Select(s => (s.x, s.z)).Concat(m.Villages.Select(v => (v.X, v.Z))).Concat(m.Colonies.Select(c => (c.X, c.Z))).Concat(m.Nodes.Select(n => (n.x, n.z)));
                foreach (var (gx, gz) in goals)
                {
                    int goal = FreeCellNear(m, blocked, gx, gz);
                    var path = GridPath.Find(blocked, m.Size, start, goal, GridPath.BudgetFor(m.Size), out int expanded);
                    Assert.NotNull(path);
                    Assert.Equal(goal, path[path.Count - 1]); Assert.Equal(start, path[0]);
                    worst = Math.Max(worst, expanded);
                    for (int i = 1; i < path.Count; i++)                                // every step is to a neighbouring free cell
                    {
                        Assert.False(blocked[path[i]]);
                        Assert.True(Math.Abs(path[i] % m.Size - path[i - 1] % m.Size) <= 1 && Math.Abs(path[i] / m.Size - path[i - 1] / m.Size) <= 1);
                    }
                }
            }
            Assert.True(worst < GridPath.BudgetFor(192), "the worst search needed " + worst);
        }

        [Fact]
        public void A_route_between_the_two_bases_is_found_and_stays_close_to_the_shortest_possible()
        {
            for (int seed = 1; seed <= 25; seed++)
            {
                var m = Make(seed); var blocked = Grid(m);
                int a = FreeCellNear(m, blocked, m.Spawns[0].x, m.Spawns[0].z), b = FreeCellNear(m, blocked, m.Spawns[1].x, m.Spawns[1].z);
                var path = GridPath.Find(blocked, m.Size, a, b, GridPath.BudgetFor(m.Size), out int expanded);
                Assert.NotNull(path);
                // with diagonal steps a route needs at least max(|dx|, |dz|) + 1 cells; on these maps it stays well under twice that
                double cheb = Math.Max(Math.Abs(m.Spawns[0].x - m.Spawns[1].x), Math.Abs(m.Spawns[0].z - m.Spawns[1].z));
                Assert.InRange(path.Count, cheb, cheb * 1.8);
            }
        }

        [Fact]
        public void A_goal_enclosed_by_obstacles_ends_at_the_budget_and_reports_it_instead_of_hanging()
        {
            var blocked = new bool[40 * 40];
            for (int i = 0; i < 40; i++) { blocked[20 * 40 + i] = true; }                        // a wall across the whole map
            var path = GridPath.Find(blocked, 40, 5 * 40 + 5, 30 * 40 + 30, 500, out int expanded);
            Assert.Null(path); Assert.True(expanded <= 500);
        }
    }
}
