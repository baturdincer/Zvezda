using System.Collections.Generic;
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// Occupancy grid of the map (1 world unit per cell) plus A* pathfinding.
    /// Buildings and resource deposits block cells; units do not (they use soft separation).
    /// The grid is rebuilt lazily from the replicated entities, so host and clients agree.
    /// </summary>
    public static class GridMap
    {
        public static int Size { get; private set; }
        static bool[] blocked;
        static bool[] terrain;                       // lakes, rocks and forests of the map in use: the same on every machine (integer grid from the seed)
        static bool dirty = true;
        static int mapVersion = -1;

        public static void MarkDirty() { dirty = true; }

        /// <summary>Forgets the grid and the search arrays (another map, hence maybe another size, is in use).</summary>
        public static void Reset() { blocked = null; terrain = null; gScore = null; mapVersion = -1; dirty = true; }

        static void EnsureBuilt()
        {
            GameDatabase.EnsureLoaded();
            if (blocked == null || mapVersion != GameDatabase.Catalog.MapVersion)
            {
                mapVersion = GameDatabase.Catalog.MapVersion;
                Size = GameDatabase.Map.mapSize; blocked = new bool[Size * Size]; terrain = new bool[Size * Size]; gScore = null; dirty = true;
                var obstacles = GameDatabase.Catalog.Generated.Obstacles;
                for (int i = 0; i < terrain.Length; i++) terrain[i] = obstacles[i] != GeneratedMap.None;
            }
            if (!dirty) return;
            dirty = false;
            System.Array.Copy(terrain, blocked, blocked.Length);
            foreach (var b in World.Buildings) if (b != null) Stamp(b.transform.position, b.Def.size, true);
            foreach (var n in World.Nodes) if (n != null) Stamp(n.transform.position, 2, true);
            foreach (var v in World.Villages) if (v != null) Stamp(v.transform.position, 3, true);
            foreach (var c in World.Colonies) if (c != null) Stamp(c.transform.position, 3, true);
        }

        static void Stamp(Vector3 center, int size, bool value)
        {
            ToCell(center, out int cx, out int cz);
            int h = size / 2;
            for (int x = cx - h; x < cx - h + size; x++)
                for (int z = cz - h; z < cz - h + size; z++)
                    if (InBounds(x, z)) blocked[z * Size + x] = value;
        }

        public static bool InBounds(int x, int z) => x >= 0 && z >= 0 && x < Size && z < Size;

        public static void ToCell(Vector3 world, out int x, out int z)
        {
            float half = GameDatabase.HalfMap;
            x = Mathf.FloorToInt(world.x + half);
            z = Mathf.FloorToInt(world.z + half);
        }

        public static Vector3 ToWorld(int x, int z)
        {
            float half = GameDatabase.HalfMap;
            return new Vector3(x - half + 0.5f, 0f, z - half + 0.5f);
        }

        /// <summary>Snaps a world position to the centre of its cell (building placement).</summary>
        public static Vector3 ToWorldSnap(Vector3 world)
        {
            ToCell(world, out int x, out int z);
            return ToWorld(x, z);
        }

        public static bool IsFree(int x, int z)
        {
            EnsureBuilt();
            return InBounds(x, z) && !blocked[z * Size + x];
        }

        public static bool IsFree(Vector3 world)
        {
            ToCell(world, out int x, out int z);
            return IsFree(x, z);
        }

        /// <summary>True when a size x size footprint centred on the position is inside the map and unblocked.</summary>
        public static bool IsAreaFree(Vector3 center, int size, int margin = 1)
        {
            EnsureBuilt();
            ToCell(center, out int cx, out int cz);
            int h = size / 2;
            for (int x = cx - h - margin; x < cx - h + size + margin; x++)
                for (int z = cz - h - margin; z < cz - h + size + margin; z++)
                    if (!InBounds(x, z) || blocked[z * Size + x]) return false;
            return true;
        }

        /// <summary>Spirals outward from `near` and returns the first spot where the footprint fits.</summary>
        public static bool FindBuildSpot(Vector3 near, int size, out Vector3 spot, int maxRadius = 18)
        {
            ToCell(near, out int cx, out int cz);
            for (int r = 0; r <= maxRadius; r++)
                for (int dx = -r; dx <= r; dx++)
                    for (int dz = -r; dz <= r; dz++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != r) continue;
                        var p = ToWorld(cx + dx, cz + dz);
                        if (IsAreaFree(p, size, 2)) { spot = p; return true; }
                    }
            spot = near;
            return false;
        }

        public static Vector3 NearestFree(Vector3 world, int maxRadius = 8)
        {
            ToCell(world, out int cx, out int cz);
            if (IsFree(cx, cz)) return Clamp(world);
            float best = float.MaxValue; Vector3 bestPos = Clamp(world);
            for (int r = 1; r <= maxRadius && best == float.MaxValue; r++)
                for (int dx = -r; dx <= r; dx++)
                    for (int dz = -r; dz <= r; dz++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != r || !IsFree(cx + dx, cz + dz)) continue;
                        var p = ToWorld(cx + dx, cz + dz);
                        float d = (p - world).sqrMagnitude;
                        if (d < best) { best = d; bestPos = p; }
                    }
            return bestPos;
        }

        public static Vector3 Clamp(Vector3 p)
        {
            float lim = GameDatabase.HalfMap - 0.6f;
            return new Vector3(Mathf.Clamp(p.x, -lim, lim), 0f, Mathf.Clamp(p.z, -lim, lim));
        }

        // ---------------------------------------------------------------- A* ----------------
        static int[] gScore, cameFrom, stamp;
        static int searchId;
        static readonly List<int> heap = new List<int>();
        static float[] fScore;
        static readonly int[] DX = { 1, -1, 0, 0, 1, 1, -1, -1 };
        static readonly int[] DZ = { 0, 0, 1, -1, 1, -1, 1, -1 };

        /// <summary>
        /// Returns waypoints from `from` to (the nearest free cell to) `to`. Falls back to a straight
        /// line if no path is found within the node budget.
        /// </summary>
        public static List<Vector3> FindPath(Vector3 from, Vector3 to)
        {
            EnsureBuilt();
            var result = new List<Vector3>();
            Vector3 goalWorld = NearestFree(to);
            Vector3 startWorld = NearestFree(from, 4);
            if (LineFree(startWorld, goalWorld)) { result.Add(goalWorld); return result; }

            int n = Size * Size;
            if (gScore == null) { gScore = new int[n]; cameFrom = new int[n]; stamp = new int[n]; fScore = new float[n]; }
            searchId++;
            ToCell(startWorld, out int sx, out int sz);
            ToCell(goalWorld, out int gx, out int gz);
            int start = sz * Size + sx, goal = gz * Size + gx;
            heap.Clear();
            gScore[start] = 0; cameFrom[start] = -1; stamp[start] = searchId;
            fScore[start] = Heuristic(sx, sz, gx, gz);
            HeapPush(start);
            // 6000 nodes were plenty on the 96 map; a long route round a lake on the 192 map needs a bigger budget (half the cells at most)
            int budget = Mathf.Max(6000, Size * Size / 2); bool found = false;
            while (heap.Count > 0 && budget-- > 0)
            {
                int cur = HeapPop();
                if (cur == goal) { found = true; break; }
                int cx = cur % Size, cz = cur / Size;
                for (int i = 0; i < 8; i++)
                {
                    int nx = cx + DX[i], nz = cz + DZ[i];
                    if (!InBounds(nx, nz) || blocked[nz * Size + nx]) continue;
                    // no cutting across the corner of an obstacle
                    if (i >= 4 && (blocked[cz * Size + nx] || blocked[nz * Size + cx])) continue;
                    int next = nz * Size + nx;
                    int g = gScore[cur] + (i < 4 ? 10 : 14);
                    if (stamp[next] == searchId && g >= gScore[next]) continue;
                    stamp[next] = searchId; gScore[next] = g; cameFrom[next] = cur;
                    fScore[next] = g + Heuristic(nx, nz, gx, gz);
                    HeapPush(next);
                }
            }
            if (!found) { result.Add(goalWorld); return result; }

            var cells = new List<Vector3>();
            for (int c = goal; c != -1; c = cameFrom[c]) cells.Add(ToWorld(c % Size, c / Size));
            cells.Reverse();
            cells[cells.Count - 1] = goalWorld;
            // String pulling: keep only the waypoints that are needed to stay clear of obstacles.
            Vector3 anchor = startWorld;
            for (int i = 1; i < cells.Count; i++)
            {
                if (!LineFree(anchor, cells[i])) { anchor = cells[i - 1]; result.Add(anchor); }
            }
            result.Add(goalWorld);
            return result;
        }

        static float Heuristic(int x, int z, int gx, int gz)
        {
            int dx = Mathf.Abs(x - gx), dz = Mathf.Abs(z - gz);
            return 10 * (dx + dz) - 6 * Mathf.Min(dx, dz);
        }

        static bool LineFree(Vector3 a, Vector3 b)
        {
            float dist = Vector3.Distance(a, b);
            int steps = Mathf.CeilToInt(dist / 0.4f);
            Vector3 side = dist > 0.001f ? Vector3.Cross(Vector3.up, (b - a) / dist) * 0.35f : Vector3.zero;
            for (int i = 0; i <= steps; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, steps == 0 ? 0f : (float)i / steps);
                if (!IsFree(p) || !IsFree(p + side) || !IsFree(p - side)) return false;
            }
            return true;
        }

        static void HeapPush(int node)
        {
            heap.Add(node);
            int i = heap.Count - 1;
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (fScore[heap[parent]] <= fScore[heap[i]]) break;
                int t = heap[parent]; heap[parent] = heap[i]; heap[i] = t; i = parent;
            }
        }

        static int HeapPop()
        {
            int top = heap[0];
            int last = heap.Count - 1;
            heap[0] = heap[last]; heap.RemoveAt(last);
            int i = 0;
            while (true)
            {
                int l = 2 * i + 1, r = l + 1, m = i;
                if (l < heap.Count && fScore[heap[l]] < fScore[heap[m]]) m = l;
                if (r < heap.Count && fScore[heap[r]] < fScore[heap[m]]) m = r;
                if (m == i) break;
                int t = heap[m]; heap[m] = heap[i]; heap[i] = t; i = m;
            }
            return top;
        }
    }
}
