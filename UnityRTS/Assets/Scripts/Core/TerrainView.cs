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
            Part("Obstacles", data.Obstacles, 0f);
            Part("Rails", data.Rails, 0f);
            BuildMinimap(catalog.Generated);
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
