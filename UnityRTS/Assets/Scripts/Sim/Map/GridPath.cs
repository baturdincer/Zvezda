using System;
using System.Collections.Generic;

namespace Zvezda
{
    /// <summary>
    /// The A* search over a square grid of blocked cells (8 directions, no cutting across the corner of an obstacle), pure C# so that it can be tested on
    /// generated maps. GridMap (Unity) calls it for the cell route and then smooths the route with its own line-of-sight test. Search buffers are reused.
    /// </summary>
    public static class GridPath
    {
        // The search buffers are reused between searches and belong to the calling thread: the game searches on one thread, but the tests run in parallel (found by the clean-clone run of
        // phase 12: shared static buffers made PathTests and PerformanceTests crash each other at random).
        [ThreadStatic] static int[] gScore, cameFrom, stamp;
        [ThreadStatic] static float[] fScore;
        [ThreadStatic] static int searchId, capacity;
        [ThreadStatic] static List<int> heapList;
        static List<int> heap => heapList ?? (heapList = new List<int>());
        static readonly int[] DX = { 1, -1, 0, 0, 1, 1, -1, -1 };
        static readonly int[] DZ = { 0, 0, 1, -1, 1, -1, 1, -1 };

        /// <summary>How many cells a search may expand: the 6000 of the 96 map, and up to half of all cells on a big one.</summary>
        public static int BudgetFor(int size) => Math.Max(6000, size * size / 2);

        /// <summary>The cells from `start` to `goal` (both included), or null when the goal is not reached within `budget` expansions. `expanded` reports the work done.</summary>
        public static List<int> Find(bool[] blocked, int size, int start, int goal, int budget, out int expanded)
        {
            int n = size * size;
            if (gScore == null || capacity != n) { gScore = new int[n]; cameFrom = new int[n]; stamp = new int[n]; fScore = new float[n]; capacity = n; searchId = 0; }
            searchId++;
            heap.Clear();
            int sx = start % size, sz = start / size, gx = goal % size, gz = goal / size;
            gScore[start] = 0; cameFrom[start] = -1; stamp[start] = searchId;
            fScore[start] = Heuristic(sx, sz, gx, gz);
            Push(start);
            expanded = 0; bool found = false;
            while (heap.Count > 0 && expanded < budget)
            {
                int cur = Pop(); expanded++;
                if (cur == goal) { found = true; break; }
                int cx = cur % size, cz = cur / size;
                for (int i = 0; i < 8; i++)
                {
                    int nx = cx + DX[i], nz = cz + DZ[i];
                    if (nx < 0 || nz < 0 || nx >= size || nz >= size || blocked[nz * size + nx]) continue;
                    if (i >= 4 && (blocked[cz * size + nx] || blocked[nz * size + cx])) continue;       // no cutting across the corner of an obstacle
                    int next = nz * size + nx;
                    int g = gScore[cur] + (i < 4 ? 10 : 14);
                    if (stamp[next] == searchId && g >= gScore[next]) continue;
                    stamp[next] = searchId; gScore[next] = g; cameFrom[next] = cur;
                    fScore[next] = g + Heuristic(nx, nz, gx, gz);
                    Push(next);
                }
            }
            if (!found) return null;
            var cells = new List<int>();
            for (int c = goal; c != -1; c = cameFrom[c]) cells.Add(c);
            cells.Reverse();
            return cells;
        }

        static float Heuristic(int x, int z, int gx, int gz)
        {
            int dx = Math.Abs(x - gx), dz = Math.Abs(z - gz);
            return 10 * (dx + dz) - 6 * Math.Min(dx, dz);
        }

        static void Push(int node)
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

        static int Pop()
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
