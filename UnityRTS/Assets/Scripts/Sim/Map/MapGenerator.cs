using System;
using System.Collections.Generic;

namespace Zvezda
{
    /// <summary>
    /// The deterministic map generator (pure C#, own PRNG): zones, spawn points, deposits, neutral villages and trade colonies, lakes, rocks and
    /// forests, all from a seed. The same (template, preset, seed, players) gives the same map on every machine, which is what lets two clients
    /// build the same ground without sending it.
    ///
    /// FAIRNESS BY CONSTRUCTION: everything is placed for player 0 (or as a group) and then REPEATED for every player by rotating about the centre
    /// of the map by 360/players degrees. For 2 and 4 players that rotation is exact on the grid (a point reflection and quarter turns), so every player
    /// has the same deposits at the same distances, the same villages and colonies at the same distances, and the same obstacles around. For other
    /// player counts the positions are rounded to whole units (fair to within a unit).
    /// </summary>
    public static class MapGenerator
    {
        const int Attempts = 500;

        // stages of the generator: each has its own random stream, so changing one stage never changes the others
        const int StageSpawns = 1, StageDeposits = 2, StageVillages = 3, StageColonies = 4, StageObstacles = 5;

        public static GeneratedMap Generate(MapDef template, ZoneNameDef[] zoneNames, string presetId, int seed, int players)
        {
            if (template == null || template.presets == null || template.presets.Length == 0) throw new InvalidOperationException("map.json lists no map preset");
            players = Math.Max(1, Math.Min(GameLimits.MaxPlayers, players));
            var preset = FindPreset(template, presetId);
            var map = new GeneratedMap { Seed = seed, Size = preset.size, Players = players, PresetId = preset.id };
            map.Obstacles = new byte[map.Size * map.Size];
            map.Zones = MakeZones(map.Size, zoneNames);
            float scale = map.Size / 96f;
            var reserved = new List<Disc>();

            PlaceSpawns(map, seed, reserved);
            PlaceDeposits(map, template, scale, seed, reserved);
            map.Rails = BuildRails(map);                                  // spawn spurs now; colony spurs are added with the colonies
            PlaceSettlements(map, template, preset, seed, reserved);
            PlaceObstacles(map, preset, scale, seed, reserved);
            return map;
        }

        public static MapPresetDef FindPreset(MapDef template, string id)
        {
            string want = string.IsNullOrEmpty(id) ? template.defaultPreset : id;
            foreach (var p in template.presets) if (p.id == want) return p;
            return template.presets[0];
        }

        // ---------------------------------------------------------------- zones ----------------
        /// <summary>The 5 x 5 grid of named zones for a map of this size (the names come from zones.json; without them the zones are numbered).</summary>
        public static ZoneDef[] MakeZones(int size, ZoneNameDef[] names)
        {
            const int n = 5;
            float cell = size / (float)n, half = size * 0.5f;
            var zones = new ZoneDef[n * n];
            for (int row = 0; row < n; row++)
                for (int col = 0; col < n; col++)
                {
                    ZoneNameDef nm = null;
                    if (names != null) foreach (var z in names) if (z.col == col && z.row == row) { nm = z; break; }
                    zones[row * n + col] = new ZoneDef
                    {
                        id = nm != null ? nm.id : "zone_" + col + "_" + row, name = nm != null ? nm.name : "Zone " + col + "," + row,
                        centerX = (float)Math.Round(-half + cell * (col + 0.5f), 1), centerZ = (float)Math.Round(-half + cell * (row + 0.5f), 1), halfSize = (float)Math.Round(cell * 0.5f, 1)
                    };
                }
            return zones;
        }

        static string ZoneAt(GeneratedMap map, float x, float z)
        {
            ZoneDef best = null; float bestD = float.MaxValue;
            foreach (var zone in map.Zones)
            {
                float d = Math.Max(Math.Abs(x - zone.centerX), Math.Abs(z - zone.centerZ));
                if (d < bestD) { bestD = d; best = zone; }
            }
            return best.id;
        }

        // ---------------------------------------------------------------- symmetry ----------------
        /// <summary>The image of a point for player k: a rotation about the map centre by k * 360 / players degrees (exact for 1, 2 and 4 players).</summary>
        public static void Rotate(int players, int k, float x, float z, out float rx, out float rz)
        {
            k %= players;
            if (k == 0) { rx = x; rz = z; return; }
            if (players == 2) { rx = -x; rz = -z; return; }                        // point reflection
            if (players == 4)
            {
                if (k == 1) { rx = -z; rz = x; } else if (k == 2) { rx = -x; rz = -z; } else { rx = z; rz = -x; }
                return;
            }
            double a = 2.0 * Math.PI * k / players, c = Math.Cos(a), s = Math.Sin(a);
            rx = (float)Math.Round(x * c - z * s); rz = (float)Math.Round(x * s + z * c);
        }

        struct Disc { public float X, Z, R; public bool Soft; public Disc(float x, float z, float r, bool soft = false) { X = x; Z = z; R = r; Soft = soft; } }

        static bool Clear(List<Disc> discs, float x, float z, float r)
        {
            foreach (var d in discs)
            {
                float dx = x - d.X, dz = z - d.Z, rr = d.R + r;
                if (dx * dx + dz * dz < rr * rr) return false;
            }
            return true;
        }

        static bool Inside(GeneratedMap map, float x, float z, float margin) => Math.Abs(x) <= map.Half - margin && Math.Abs(z) <= map.Half - margin;

        // ---------------------------------------------------------------- spawns ----------------
        static void PlaceSpawns(GeneratedMap map, int seed, List<Disc> reserved)
        {
            var rng = Prng.Stage(seed, StageSpawns);
            double ang = (225.0 + rng.Range(-25f, 25f)) * Math.PI / 180.0;
            double cx = Math.Cos(ang), cz = Math.Sin(ang), m = Math.Max(Math.Abs(cx), Math.Abs(cz));
            float reach = map.Size * 0.34f;
            float px = (float)Math.Round(cx / m * reach), pz = (float)Math.Round(cz / m * reach);
            map.Spawns = new SpawnDef[map.Players];
            for (int k = 0; k < map.Players; k++)
            {
                Rotate(map.Players, k, px, pz, out float x, out float z);
                map.Spawns[k] = new SpawnDef { playerIndex = k, x = x, z = z, zone = ZoneAt(map, x, z) };
                reserved.Add(new Disc(x, z, 16f));
            }
        }

        // ---------------------------------------------------------------- deposits ----------------
        static void PlaceDeposits(GeneratedMap map, MapDef template, float scale, int seed, List<Disc> reserved)
        {
            var rng = Prng.Stage(seed, StageDeposits);
            var nodes = new List<ResourceNodeDef>();
            var taken = new List<Disc>();                                               // deposits keep 6 units from each other
            foreach (var sp in map.Spawns) taken.Add(new Disc(sp.x, sp.z, 7f));         // and 7 from every spawn point (room for the base)
            if (template.resourcePlan == null) { map.Nodes = nodes.ToArray(); return; }
            foreach (var plan in template.resourcePlan)
            {
                if (plan.home != null)
                    foreach (var slot in plan.home)
                        for (int i = 0; i < slot.count; i++)
                        {
                            float k = slot.scales ? scale : 1f;
                            if (!PlaceGroup(map, rng, taken, delegate
                            {
                                double a = rng.Float() * 2.0 * Math.PI, d = rng.Range(slot.minDist * k, slot.maxDist * k);
                                return new float[] { (float)Math.Round(map.Spawns[0].x + Math.Cos(a) * d), (float)Math.Round(map.Spawns[0].z + Math.Sin(a) * d) };
                            }, 6f, 6f, nodes, plan.type, slot.amount))
                                map.Warnings.Add("could not place a home " + plan.type + " deposit");
                        }
                if (plan.shared != null)
                    foreach (var slot in plan.shared)
                        for (int i = 0; i < slot.count; i++)
                        {
                            if (!PlaceGroup(map, rng, taken, delegate
                            {
                                double a = rng.Float() * 2.0 * Math.PI, r = rng.Range(slot.minRing, slot.maxRing) * map.Half;
                                return new float[] { (float)Math.Round(Math.Cos(a) * r), (float)Math.Round(Math.Sin(a) * r) };
                            }, 6f, 6f, nodes, plan.type, slot.amount))
                                map.Warnings.Add("could not place a shared " + plan.type + " deposit");
                        }
            }
            map.Nodes = nodes.ToArray();
            foreach (var n in nodes) reserved.Add(new Disc(n.x, n.z, 4f));
        }

        /// <summary>Tries to place one deposit for player 0 together with its images for the other players; true when it fit.</summary>
        static bool PlaceGroup(GeneratedMap map, Prng rng, List<Disc> taken, Func<float[]> propose, float spacing, float margin,
                               List<ResourceNodeDef> nodes, string type, int amount)
        {
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                var p = propose();
                var images = new List<float[]>();
                bool ok = true;
                for (int k = 0; k < map.Players && ok; k++)
                {
                    Rotate(map.Players, k, p[0], p[1], out float x, out float z);
                    if (!Inside(map, x, z, margin) || !Clear(taken, x, z, spacing * 0.5f)) { ok = false; break; }
                    foreach (var im in images) if ((im[0] - x) * (im[0] - x) + (im[1] - z) * (im[1] - z) < spacing * spacing) ok = false;
                    images.Add(new[] { x, z });
                }
                if (!ok) continue;
                foreach (var im in images)
                {
                    nodes.Add(new ResourceNodeDef { type = type, x = im[0], z = im[1], amount = amount });
                    taken.Add(new Disc(im[0], im[1], spacing * 0.5f));
                }
                return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- rails ----------------
        static RailSegment[] BuildRails(GeneratedMap map)
        {
            var list = new List<RailSegment>();
            foreach (var sp in map.Spawns) list.Add(new RailSegment { X0 = 0f, Z0 = 0f, X1 = sp.x, Z1 = sp.z });
            return list.ToArray();
        }

        // ---------------------------------------------------------------- villages and colonies ----------------
        static void PlaceSettlements(GeneratedMap map, MapDef template, MapPresetDef preset, int seed, List<Disc> reserved)
        {
            int players = map.Players;
            const int tries = 3000;
            var all = new List<Disc>();                                                  // every settlement keeps its distance from the others

            // the trade colonies first (near the rim, the most constrained), then the villages in what is left
            var rc = Prng.Stage(seed, StageColonies);
            var colonies = new List<SettlementSpot>();
            int corbits = Math.Max(0, preset.colonies / players);
            float cMin = map.Size * 0.30f, cBetween = map.Size * 0.20f;
            var rails = new List<RailSegment>(map.Rails);
            for (int o = 0; o < corbits; o++)
            {
                bool placed = false;
                for (int attempt = 0; attempt < tries && !placed; attempt++)
                {
                    double a = rc.Float() * 2.0 * Math.PI, r = rc.Range(0.36f, 0.46f) * map.Size;
                    float x = (float)Math.Round(Math.Cos(a) * r), z = (float)Math.Round(Math.Sin(a) * r);
                    placed = TryOrbit(map, x, z, cMin, cBetween, 11f, all, reserved, colonies, o, rc, soft: true);
                }
                if (!placed) map.Warnings.Add("could not place a trade colony");
            }
            map.Colonies = colonies.ToArray();
            foreach (var c in colonies) rails.Add(new RailSegment { X0 = 0f, Z0 = 0f, X1 = c.X, Z1 = c.Z });   // the colony is a railway halt
            map.Rails = rails.ToArray();

            var rv = Prng.Stage(seed, StageVillages);
            var villages = new List<SettlementSpot>();
            int orbits = Math.Max(0, preset.villages / players);
            float minSpawn = map.Size * 0.26f, between = map.Size * 0.16f;
            for (int o = 0; o < orbits; o++)
            {
                bool placed = false;
                for (int attempt = 0; attempt < tries && !placed; attempt++)
                {
                    double a = rv.Float() * 2.0 * Math.PI, r = rv.Range(0.08f, 0.40f) * map.Size;
                    float x = (float)Math.Round(Math.Cos(a) * r), z = (float)Math.Round(Math.Sin(a) * r);
                    placed = TryOrbit(map, x, z, minSpawn, between, 9f, all, reserved, villages, o, rv);
                }
                if (!placed) map.Warnings.Add("could not place a village");
            }
            map.Villages = villages.ToArray();
        }

        static bool TryOrbit(GeneratedMap map, float x, float z, float minSpawn, float between, float margin, List<Disc> all, List<Disc> reserved,
                             List<SettlementSpot> into, int orbit, Prng rng, bool soft = false)
        {
            var images = new List<float[]>();
            for (int k = 0; k < map.Players; k++)
            {
                Rotate(map.Players, k, x, z, out float ix, out float iz);
                if (!Inside(map, ix, iz, margin)) return false;
                foreach (var sp in map.Spawns) if (Dist(ix, iz, sp.x, sp.z) < minSpawn) return false;
                foreach (var n in map.Nodes) if (Dist(ix, iz, n.x, n.z) < 10f) return false;
                foreach (var d in all) if (Dist(ix, iz, d.X, d.Z) < between) return false;
                foreach (var im in images) if (Dist(ix, iz, im[0], im[1]) < between) return false;
                images.Add(new[] { ix, iz });
            }
            int id = into.Count;
            for (int k = 0; k < images.Count; k++)
            {
                into.Add(new SettlementSpot { Id = id + k, Orbit = orbit, Owner = k, X = images[k][0], Z = images[k][1], Zone = ZoneAt(map, images[k][0], images[k][1]) });
                all.Add(new Disc(images[k][0], images[k][1], 0f));
                reserved.Add(new Disc(images[k][0], images[k][1], 8f, soft));
            }
            return true;
        }

        static float Dist(float ax, float az, float bx, float bz) { float dx = ax - bx, dz = az - bz; return (float)Math.Sqrt(dx * dx + dz * dz); }

        // ---------------------------------------------------------------- obstacles ----------------
        sealed class Group { public List<int> Cells = new List<int>(); public byte Kind; }

        static void PlaceObstacles(GeneratedMap map, MapPresetDef preset, float scale, int seed, List<Disc> reserved)
        {
            var rng = Prng.Stage(seed, StageObstacles);
            // the railway lines keep a corridor free
            foreach (var r in map.Rails)
            {
                float len = Dist(r.X0, r.Z0, r.X1, r.Z1);
                for (float t = 0f; t <= len; t += 2f) reserved.Add(new Disc(r.X0 + (r.X1 - r.X0) * t / len, r.Z0 + (r.Z1 - r.Z0) * t / len, 3f));
            }
            var groups = new List<Group>();
            // a coastal lake beside every trade colony (on its outer side), then the free-standing groups
            foreach (var c in map.Colonies)
            {
                float len = Math.Max(1f, Dist(c.X, c.Z, 0f, 0f));
                float lx = c.X + c.X / len * 13f, lz = c.Z + c.Z / len * 13f;
                AddGroupForColony(map, groups, reserved, lx, lz, rng, scale, c);
            }
            for (int i = 0; i < preset.lakes; i++) AddFree(map, groups, reserved, GeneratedMap.Lake, rng, scale);
            for (int i = 0; i < preset.rocks; i++) AddFree(map, groups, reserved, GeneratedMap.Rock, rng, scale);
            for (int i = 0; i < preset.forests; i++) AddFree(map, groups, reserved, GeneratedMap.Forest, rng, scale);

            // write the groups in order, then make sure every important place can still be reached; if not, drop groups from the end
            for (int keep = groups.Count; keep >= 0; keep--)
            {
                Array.Clear(map.Obstacles, 0, map.Obstacles.Length);
                for (int g = 0; g < keep; g++) foreach (int cell in groups[g].Cells) map.Obstacles[cell] = groups[g].Kind;
                if (Reachable(map)) { if (keep < groups.Count) map.Warnings.Add("dropped " + (groups.Count - keep) + " obstacle group(s) to keep the map connected"); return; }
            }
            throw new InvalidOperationException("the map is not connected even without obstacles");
        }

        static void AddGroupForColony(GeneratedMap map, List<Group> groups, List<Disc> reserved, float lx, float lz, Prng rng, float scale, SettlementSpot colony)
        {
            // only player 0's colony creates the group: Stamp adds every image itself (the others would repeat it)
            if (colony.Owner != 0) return;
            float len = Math.Max(1f, Dist(colony.X, colony.Z, 0f, 0f));
            double outward = Math.Atan2(colony.Z, colony.X);
            double[] turns = { 0, 0.5, -0.5, 1.0, -1.0, 1.5, -1.5, 3.14159 };           // outwards first, then round the colony
            foreach (float off in new[] { 13f, 11f, 9f })
                foreach (double turn in turns)
                {
                    float cx = (float)Math.Round(colony.X + Math.Cos(outward + turn) * off), cz = (float)Math.Round(colony.Z + Math.Sin(outward + turn) * off);
                    for (int attempt = 0; attempt < 4; attempt++)
                    {
                        var shape = Shape(GeneratedMap.Lake, cx, cz, rng, scale * 0.75f);
                        var g = Stamp(map, shape, GeneratedMap.Lake, reserved, relax: 2f);
                        if (g != null) { groups.Add(g); return; }
                    }
                }
            // no room (only happens on the small map): the colony simply has no lake
        }

        static void AddFree(GeneratedMap map, List<Group> groups, List<Disc> reserved, byte kind, Prng rng, float scale)
        {
            for (int attempt = 0; attempt < 60; attempt++)
            {
                float x = (float)Math.Round(rng.Range(-map.Half + 8f, map.Half - 8f)), z = (float)Math.Round(rng.Range(-map.Half + 8f, map.Half - 8f));
                var shape = Shape(kind, x, z, rng, scale);
                var g = Stamp(map, shape, kind, reserved, 0f);
                if (g != null) { groups.Add(g); return; }
            }
        }

        /// <summary>The cells (world centres, as x/z pairs) of one obstacle blob around (x, z).</summary>
        static List<float> Shape(byte kind, float x, float z, Prng rng, float scale)
        {
            var cells = new List<float>();
            float s = Math.Max(1f, scale);
            if (kind == GeneratedMap.Lake)
            {
                float rx = rng.Range(4f, 7.5f) * (0.6f + 0.4f * s), rz = rng.Range(3.5f, 6.5f) * (0.6f + 0.4f * s);
                double rot = rng.Float() * Math.PI, c = Math.Cos(rot), sn = Math.Sin(rot);
                int ext = (int)Math.Ceiling(Math.Max(rx, rz)) + 1;
                for (int dx = -ext; dx <= ext; dx++)
                    for (int dz = -ext; dz <= ext; dz++)
                    {
                        double u = dx * c + dz * sn, v = -dx * sn + dz * c;
                        if ((u * u) / (rx * rx) + (v * v) / (rz * rz) <= 1.0) { cells.Add(x + dx + 0.5f); cells.Add(z + dz + 0.5f); }
                    }
            }
            else if (kind == GeneratedMap.Rock)
            {
                int blobs = rng.Range(4, 8);
                for (int b = 0; b < blobs; b++)
                {
                    float bx = x + rng.Range(-4f, 4f) * (0.6f + 0.4f * s), bz = z + rng.Range(-4f, 4f) * (0.6f + 0.4f * s), br = rng.Range(1.2f, 2.4f);
                    int ext = (int)Math.Ceiling(br);
                    for (int dx = -ext; dx <= ext; dx++)
                        for (int dz = -ext; dz <= ext; dz++)
                            if (dx * dx + dz * dz <= br * br) { cells.Add((float)Math.Floor(bx) + dx + 0.5f); cells.Add((float)Math.Floor(bz) + dz + 0.5f); }
                }
            }
            else
            {
                float r = rng.Range(5f, 9f) * (0.6f + 0.4f * s);
                int ext = (int)Math.Ceiling(r);
                for (int dx = -ext; dx <= ext; dx++)
                    for (int dz = -ext; dz <= ext; dz++)
                    {
                        float d2 = dx * dx + dz * dz;
                        if (d2 > r * r) continue;
                        if (d2 > r * r * 0.35f && rng.Next(100) < 28) continue;       // ragged edge: trees thin out towards the rim
                        cells.Add(x + dx + 0.5f); cells.Add(z + dz + 0.5f);
                    }
            }
            return cells;
        }

        /// <summary>Turns a blob into grid cells for every player's image; null when any cell is out of bounds or inside a reserved place.</summary>
        static Group Stamp(GeneratedMap map, List<float> shape, byte kind, List<Disc> reserved, float relax)
        {
            var g = new Group { Kind = kind };
            var seen = new HashSet<int>();
            for (int k = 0; k < map.Players; k++)
                for (int i = 0; i < shape.Count; i += 2)
                {
                    Rotate(map.Players, k, shape[i], shape[i + 1], out float rx, out float rz);
                    int cx = map.CellOf(rx), cz = map.CellOf(rz);
                    if (!map.InBounds(cx, cz) || cx < 3 || cz < 3 || cx >= map.Size - 3 || cz >= map.Size - 3) return null;
                    if (!Clear(reserved, rx, rz, 0f) && relax <= 0f) return null;
                    if (relax > 0f && !ClearRelaxed(reserved, rx, rz, relax)) return null;
                    int cell = cz * map.Size + cx;
                    if (seen.Add(cell)) g.Cells.Add(cell);
                }
            return g;
        }

        // a coastal lake may come closer to its colony than other obstacles (the colony's own reservation is 8; the lake must still stay 3 away)
        static bool ClearRelaxed(List<Disc> discs, float x, float z, float relax)
        {
            foreach (var d in discs)
            {
                float dx = x - d.X, dz = z - d.Z, rr = d.Soft ? Math.Max(2f, d.R - 4f - relax) : d.R;   // only a colony lets its own lake come close
                if (dx * dx + dz * dz < rr * rr) return false;
            }
            return true;
        }

        // ---------------------------------------------------------------- connectivity ----------------
        /// <summary>
        /// True when every spawn point, village, trade colony and deposit can be reached from the first spawn point over free cells
        /// (4-connected, so any 8-connected path planner finds a route too). Deposits block their own 2 x 2 cells.
        /// </summary>
        public static bool Reachable(GeneratedMap map)
        {
            int n = map.Size;
            var nodeCells = new bool[n * n];
            foreach (var d in map.Nodes)
            {
                int cx = map.CellOf(d.x), cz = map.CellOf(d.z);
                for (int x = cx - 1; x <= cx; x++) for (int z = cz - 1; z <= cz; z++) if (map.InBounds(x, z)) nodeCells[z * n + x] = true;
            }
            var seen = new bool[n * n];
            var queue = new Queue<int>();
            int start = map.CellOf(map.Spawns[0].z) * n + map.CellOf(map.Spawns[0].x);
            if (map.Obstacles[start] != GeneratedMap.None) return false;
            seen[start] = true; queue.Enqueue(start);
            int[] dx = { 1, -1, 0, 0 }, dz = { 0, 0, 1, -1 };
            while (queue.Count > 0)
            {
                int c = queue.Dequeue(); int cx = c % n, cz = c / n;
                for (int i = 0; i < 4; i++)
                {
                    int nx = cx + dx[i], nz = cz + dz[i];
                    if (!map.InBounds(nx, nz)) continue;
                    int nc = nz * n + nx;
                    if (seen[nc] || map.Obstacles[nc] != GeneratedMap.None || nodeCells[nc]) continue;
                    seen[nc] = true; queue.Enqueue(nc);
                }
            }
            bool Ok(float x, float z) { int cx = map.CellOf(x), cz = map.CellOf(z); return map.InBounds(cx, cz) && seen[cz * n + cx]; }
            foreach (var s in map.Spawns) if (!Ok(s.x, s.z)) return false;
            foreach (var v in map.Villages) if (!Ok(v.X, v.Z)) return false;
            foreach (var c in map.Colonies) if (!Ok(c.X, c.Z)) return false;
            foreach (var d in map.Nodes)
            {
                bool any = false;
                for (int ox = -2; ox <= 1 && !any; ox++) for (int oz = -2; oz <= 1 && !any; oz++) any = Ok(d.x + ox, d.z + oz);
                if (!any) return false;
            }
            return true;
        }
    }
}
