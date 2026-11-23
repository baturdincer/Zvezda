using UnityEngine;
using UnityEngine.Rendering;

namespace Zvezda
{
    /// <summary>
    /// The ground, lakes, rocks, trees and railway of the map in use, drawn from the pure <see cref="TerrainMesh"/> builder (so that the ground
    /// comes out the same on every client and needs no model file). Also the minimap picture of the same map. Rebuilt whenever another map is put in use.
    /// </summary>
    public static class TerrainView
    {
        static GameObject root;
        static Transform parent;
        static int builtVersion = -1;
        public static Texture2D Minimap { get; private set; }

        // The obstacles (trees, rocks) are taller than the fog layer, so they would show through the fog of unexplored ground. They are therefore
        // drawn in square chunks of cells, and a chunk is only enabled once any of its cells has been explored.
        const int ChunkCells = 8;
        sealed class Chunk { public MeshRenderer Renderer; public int X0, Z0; public bool Shown; }
        static Chunk[] chunks;
        static int chunkSide;

        /// <summary>Where the terrain objects hang (the Bootstrap root); set once at start-up.</summary>
        public static void Attach(Transform p) { parent = p; }

        public static void Rebuild()
        {
            GameDatabase.EnsureLoaded();
            var catalog = GameDatabase.Catalog;
            if (builtVersion == catalog.MapVersion && root != null) return;
            builtVersion = catalog.MapVersion;
            if (root != null) Object.Destroy(root);
            root = new GameObject("Terrain");
            if (parent != null) root.transform.SetParent(parent, false);
            var data = TerrainMesh.Build(catalog.Generated);
            Part("Ground", data.Ground, -0.002f);
            BuildObstacleChunks(data.Obstacles, catalog.Generated.Size);
            Part("Rails", data.Rails, 0f);
            BuildMinimap(catalog.Generated);
        }

        static void BuildObstacleChunks(MeshData all, int size)
        {
            chunkSide = (size + ChunkCells - 1) / ChunkCells;
            var parts = new MeshData[chunkSide * chunkSide];
            float half = size * 0.5f;
            for (int t = 0; t < all.Tri.Count; t += 3)
            {
                int a = all.Tri[t];
                int cx = Mathf.Clamp(Mathf.FloorToInt((all.Pos[a * 3] + half) / ChunkCells), 0, chunkSide - 1);
                int cz = Mathf.Clamp(Mathf.FloorToInt((all.Pos[a * 3 + 2] + half) / ChunkCells), 0, chunkSide - 1);
                var m = parts[cz * chunkSide + cx] ?? (parts[cz * chunkSide + cx] = new MeshData());
                for (int k = 0; k < 3; k++)
                {
                    int v = all.Tri[t + k];
                    m.Tri.Add(m.Vertex(all.Pos[v * 3], all.Pos[v * 3 + 1], all.Pos[v * 3 + 2], all.Nrm[v * 3], all.Nrm[v * 3 + 1], all.Nrm[v * 3 + 2],
                                       all.Rgba[v * 4] / 255f, all.Rgba[v * 4 + 1] / 255f, all.Rgba[v * 4 + 2] / 255f, all.Rgba[v * 4 + 3]));
                }
            }
            var holder = new GameObject("Obstacles");
            holder.transform.SetParent(root.transform, false);
            chunks = new Chunk[chunkSide * chunkSide];
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] == null) continue;
                var go = new GameObject("chunk");
                go.transform.SetParent(holder.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = ToMesh(parts[i], "obstacles");
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = Visuals.SharedMaterial(Color.white);
                r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                r.enabled = false;                                                  // hidden until its ground has been explored
                chunks[i] = new Chunk { Renderer = r, X0 = (i % chunkSide) * ChunkCells, Z0 = (i / chunkSide) * ChunkCells };
            }
        }

        /// <summary>Hides every obstacle chunk again (the fog was reset: another player, another map).</summary>
        public static void HideObstacles()
        {
            if (chunks == null) return;
            foreach (var c in chunks) if (c != null) { c.Shown = false; c.Renderer.enabled = false; }
        }

        /// <summary>Shows the chunks that have an explored cell; called by the fog of war after it has updated its cells.</summary>
        public static void RevealExplored(FogOfWar fog)
        {
            if (chunks == null) return;
            int size = GameDatabase.Map.mapSize;
            foreach (var c in chunks)
            {
                if (c == null || c.Shown) continue;
                bool any = fog.RevealedAll;
                for (int x = c.X0; x < c.X0 + ChunkCells && !any; x++)
                    for (int z = c.Z0; z < c.Z0 + ChunkCells && !any; z++)
                        if (x < size && z < size && fog.CellExplored(x, z)) any = true;
                if (any) { c.Shown = true; c.Renderer.enabled = true; }
            }
        }

        static void Part(string name, MeshData m, float y)
        {
            if (m.VertexCount == 0) return;
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = new Vector3(0f, y, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = ToMesh(m, name);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = Visuals.SharedMaterial(Color.white);
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        public static Mesh ToMesh(MeshData m, string name)
        {
            int n = m.VertexCount;
            var pos = new Vector3[n]; var nrm = new Vector3[n]; var col = new Color32[n];
            for (int i = 0; i < n; i++)
            {
                pos[i] = new Vector3(m.Pos[i * 3], m.Pos[i * 3 + 1], m.Pos[i * 3 + 2]);
                nrm[i] = new Vector3(m.Nrm[i * 3], m.Nrm[i * 3 + 1], m.Nrm[i * 3 + 2]);
                col[i] = new Color32(m.Rgba[i * 4], m.Rgba[i * 4 + 1], m.Rgba[i * 4 + 2], m.Rgba[i * 4 + 3]);
            }
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.vertices = pos; mesh.normals = nrm; mesh.colors32 = col; mesh.triangles = m.Tri.ToArray();
            mesh.RecalculateBounds();
            return mesh;
        }

        static void BuildMinimap(GeneratedMap map)
        {
            int n = map.Size;
            if (Minimap == null || Minimap.width != n) Minimap = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            var ground = new Color32(56, 62, 46, 255);
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    byte k = map.Obstacles[z * n + x];
                    px[z * n + x] = k == GeneratedMap.Lake ? new Color32(52, 92, 140, 255) : k == GeneratedMap.Rock ? new Color32(120, 120, 116, 255)
                                  : k == GeneratedMap.Forest ? new Color32(30, 62, 32, 255) : ground;
                }
            foreach (var r in map.Rails)                                    // the railway as a thin dark line
            {
                float len = Mathf.Max(1f, Mathf.Sqrt((r.X1 - r.X0) * (r.X1 - r.X0) + (r.Z1 - r.Z0) * (r.Z1 - r.Z0)));
                for (float t = 0f; t <= len; t += 0.7f)
                {
                    int cx = map.CellOf(r.X0 + (r.X1 - r.X0) * t / len), cz = map.CellOf(r.Z0 + (r.Z1 - r.Z0) * t / len);
                    if (map.InBounds(cx, cz) && map.Obstacles[cz * n + cx] == GeneratedMap.None) px[cz * n + cx] = new Color32(34, 32, 30, 255);
                }
            }
            Minimap.SetPixels32(px);
            Minimap.Apply(false);
        }
    }
}
