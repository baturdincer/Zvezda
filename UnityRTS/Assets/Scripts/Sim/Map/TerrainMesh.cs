using System;
using System.Collections.Generic;

namespace Zvezda
{
    /// <summary>A mesh as plain arrays (Unity-free): positions and normals as xyz triples, colours as rgba bytes, triangle indices.</summary>
    public sealed class MeshData
    {
        public readonly List<float> Pos = new List<float>();
        public readonly List<float> Nrm = new List<float>();
        public readonly List<byte> Rgba = new List<byte>();
        public readonly List<int> Tri = new List<int>();
        public int VertexCount => Pos.Count / 3;

        public int Vertex(float x, float y, float z, float nx, float ny, float nz, float r, float g, float b, byte a = 0)
        {
            Pos.Add(x); Pos.Add(y); Pos.Add(z); Nrm.Add(nx); Nrm.Add(ny); Nrm.Add(nz);
            Rgba.Add(Clamp(r)); Rgba.Add(Clamp(g)); Rgba.Add(Clamp(b)); Rgba.Add(a);
            return VertexCount - 1;
        }

        static byte Clamp(float v) => (byte)Math.Max(0, Math.Min(255, (int)Math.Round(v * 255f)));

        /// <summary>A flat-shaded triangle: its own three vertices with the face normal, wound counter-clockwise seen from the normal's side.</summary>
        public void Face(float ax, float ay, float az, float bx, float by, float bz, float cx, float cy, float cz, float r, float g, float b)
        {
            float ux = bx - ax, uy = by - ay, uz = bz - az, vx = cx - ax, vy = cy - ay, vz = cz - az;
            float nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
            float len = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
            if (len < 1e-9f) return;
            nx /= len; ny /= len; nz /= len;
            int i0 = Vertex(ax, ay, az, nx, ny, nz, r, g, b), i1 = Vertex(bx, by, bz, nx, ny, nz, r, g, b), i2 = Vertex(cx, cy, cz, nx, ny, nz, r, g, b);
            Tri.Add(i0); Tri.Add(i1); Tri.Add(i2);
        }

        /// <summary>A face wound so that it points away from (ox, oy, oz) (used for solids whose centre is known).</summary>
        public void FaceOut(float ox, float oy, float oz, float ax, float ay, float az, float bx, float by, float bz, float cx, float cy, float cz, float r, float g, float b)
        {
            float ux = bx - ax, uy = by - ay, uz = bz - az, vx = cx - ax, vy = cy - ay, vz = cz - az;
            float nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
            float mx = (ax + bx + cx) / 3f - ox, my = (ay + by + cy) / 3f - oy, mz = (az + bz + cz) / 3f - oz;
            if (nx * mx + ny * my + nz * mz >= 0f) Face(ax, ay, az, bx, by, bz, cx, cy, cz, r, g, b);
            else Face(ax, ay, az, cx, cy, cz, bx, by, bz, r, g, b);
        }

        /// <summary>An upright box with a flat top (sleepers, rails, ballast): centre (x, y0 + h/2, z), size (w, h, d), turned by `yaw` radians.</summary>
        public void Box(float x, float y0, float z, float w, float h, float d, double yaw, float r, float g, float b)
        {
            float c = (float)Math.Cos(yaw), s = (float)Math.Sin(yaw);
            float[] lx = { -w / 2, w / 2, w / 2, -w / 2 }, lz = { -d / 2, -d / 2, d / 2, d / 2 };
            var px = new float[4]; var pz = new float[4];
            for (int i = 0; i < 4; i++) { px[i] = x + lx[i] * c + lz[i] * s; pz[i] = z - lx[i] * s + lz[i] * c; }
            float y1 = y0 + h, oy = y0 + h / 2;
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                FaceOut(x, oy, z, px[i], y0, pz[i], px[j], y0, pz[j], px[j], y1, pz[j], r * 0.8f, g * 0.8f, b * 0.8f);
                FaceOut(x, oy, z, px[i], y0, pz[i], px[j], y1, pz[j], px[i], y1, pz[i], r * 0.8f, g * 0.8f, b * 0.8f);
            }
            FaceOut(x, oy, z, px[0], y1, pz[0], px[1], y1, pz[1], px[2], y1, pz[2], r, g, b);
            FaceOut(x, oy, z, px[0], y1, pz[0], px[2], y1, pz[2], px[3], y1, pz[3], r, g, b);
        }

        /// <summary>A cone with `sides` faces and a pointed top (tree crowns, boulders): base radius r at y0, apex at y0 + h.</summary>
        public void Cone(float x, float y0, float z, float radius, float h, int sides, float cr, float cg, float cb, double phase = 0.0)
        {
            float ox = x, oy = y0 + h * 0.3f, oz = z;
            for (int i = 0; i < sides; i++)
            {
                double a0 = phase + 2.0 * Math.PI * i / sides, a1 = phase + 2.0 * Math.PI * (i + 1) / sides;
                float x0 = x + (float)Math.Cos(a0) * radius, z0 = z + (float)Math.Sin(a0) * radius, x1 = x + (float)Math.Cos(a1) * radius, z1 = z + (float)Math.Sin(a1) * radius;
                float shade = 0.82f + 0.18f * (float)Math.Cos(a0 - 0.8);
                FaceOut(ox, oy, oz, x0, y0, z0, x1, y0, z1, x, y0 + h, z, cr * shade, cg * shade, cb * shade);
            }
        }
    }

    /// <summary>The visible ground of a generated map as three meshes: the ground itself, the obstacles on it, the railway.</summary>
    public sealed class TerrainData { public MeshData Ground = new MeshData(), Obstacles = new MeshData(), Rails = new MeshData(); }

    /// <summary>
    /// Builds the ground, lakes, rocks, trees and railway of a <see cref="GeneratedMap"/> (pure C#; the Unity side only copies the arrays into a Mesh).
    /// Everything comes from the map and its seed through integer hashes, so every client draws the same ground. This replaces the fixed
    /// ground.bytes of the 96 map (tools/modelgen/terrain.py), whose idea it keeps: scrub grass, bare earth and worn ground, coloured per vertex.
    /// </summary>
    public static class TerrainMesh
    {
        // ---- integer hash noise: identical everywhere, no floating-point trig in the seed path ------------------
        static uint Hash(int x, int z, int salt, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + z * 668265263 + salt * 2147483647 + seed * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16;
                return h;
            }
        }
        static float Rand(int x, int z, int salt, int seed) => (Hash(x, z, salt, seed) & 0xFFFFFF) / 16777216f;

        /// <summary>Smooth value noise with feature size `cell` units, 0..1.</summary>
        static float Noise(float x, float z, float cell, int salt, int seed)
        {
            float fx = x / cell, fz = z / cell;
            int ix = (int)Math.Floor(fx), iz = (int)Math.Floor(fz);
            float tx = fx - ix, tz = fz - iz; tx = tx * tx * (3f - 2f * tx); tz = tz * tz * (3f - 2f * tz);
            float a = Rand(ix, iz, salt, seed), b = Rand(ix + 1, iz, salt, seed), c = Rand(ix, iz + 1, salt, seed), d = Rand(ix + 1, iz + 1, salt, seed);
            return a * (1 - tx) * (1 - tz) + b * tx * (1 - tz) + c * (1 - tx) * tz + d * tx * tz;
        }

        public static TerrainData Build(GeneratedMap map)
        {
            var t = new TerrainData();
            BuildGround(map, t.Ground);
            BuildObstacles(map, t.Obstacles);
            BuildRails(map, t.Rails);
            return t;
        }

        static void BuildGround(GeneratedMap map, MeshData m)
        {
            int n = map.Size + 1; float half = map.Size * 0.5f;
            var worn = new List<float[]>();                                   // yards: round the spawn points, the junction and every settlement
            foreach (var s in map.Spawns) worn.Add(new[] { s.x, s.z, 15f });
            worn.Add(new[] { 0f, 0f, 9f });
            foreach (var v in map.Villages) worn.Add(new[] { v.X, v.Z, 7f });
            foreach (var c in map.Colonies) worn.Add(new[] { c.X, c.Z, 9f });
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                {
                    float x = i - half, z = j - half;
                    float low = 0.5f * Noise(x, z, map.Size / 6f, 1, map.Seed) + 0.3f * Noise(x, z, map.Size / 14f, 2, map.Seed) + 0.2f * Noise(x, z, map.Size / 40f, 3, map.Seed);
                    float fine = Noise(x, z, 2f, 4, map.Seed);
                    float k = Math.Max(0f, Math.Min(1f, (low - 0.38f) / 0.24f));
                    float r = 0.24f * (1 - k) + 0.37f * k, g = 0.29f * (1 - k) + 0.31f * k, b = 0.17f * (1 - k) + 0.22f * k;
                    float w = 0f;
                    foreach (var y in worn) { float dx = x - y[0], dz = z - y[1]; w = Math.Max(w, Math.Max(0f, 1f - (float)Math.Sqrt(dx * dx + dz * dz) / y[2])); }
                    w = Math.Min(0.85f, w * 1.6f);
                    r = r * (1 - w) + 0.40f * w; g = g * (1 - w) + 0.40f * w; b = b * (1 - w) + 0.37f * w;
                    float shade = 0.86f + 0.28f * fine;
                    m.Vertex(x, 0f, z, 0f, 1f, 0f, r * shade, g * shade, b * shade);
                }
            for (int i = 0; i < map.Size; i++)
                for (int j = 0; j < map.Size; j++)
                {
                    int a = i * n + j, b = i * n + j + 1, c = (i + 1) * n + j + 1, d = (i + 1) * n + j;
                    // wound so that the face points up (+y): (x, z) -> counter-clockwise seen from above is a -> d -> c in this layout
                    m.Tri.Add(a); m.Tri.Add(b); m.Tri.Add(c);
                    m.Tri.Add(a); m.Tri.Add(c); m.Tri.Add(d);
                }
        }

        static void BuildObstacles(GeneratedMap map, MeshData m)
        {
            int n = map.Size;
            for (int cz = 0; cz < n; cz++)
                for (int cx = 0; cx < n; cx++)
                {
                    byte kind = map.Obstacles[cz * n + cx];
                    if (kind == GeneratedMap.None) continue;
                    float x = map.CenterOf(cx), z = map.CenterOf(cz);
                    float rr = Rand(cx, cz, 7, map.Seed), rg = Rand(cx, cz, 8, map.Seed);
                    if (kind == GeneratedMap.Lake)
                    {
                        // a water square a little above the ground, paler towards the middle of the lake
                        bool edge = map.ObstacleAt(cx - 1, cz) != kind || map.ObstacleAt(cx + 1, cz) != kind || map.ObstacleAt(cx, cz - 1) != kind || map.ObstacleAt(cx, cz + 1) != kind;
                        float s = edge ? 0.9f : 1.0f, rip = 0.94f + 0.12f * rr;
                        float r = 0.16f * s * rip, g = 0.34f * s * rip, b = 0.55f * s * rip;
                        float h = 0.06f;
                        m.Face(x - 0.5f, h, z - 0.5f, x - 0.5f, h, z + 0.5f, x + 0.5f, h, z + 0.5f, r, g, b);
                        m.Face(x - 0.5f, h, z - 0.5f, x + 0.5f, h, z + 0.5f, x + 0.5f, h, z - 0.5f, r, g, b);
                    }
                    else if (kind == GeneratedMap.Rock)
                    {
                        float h = 0.7f + 1.1f * rr, rad = 0.55f + 0.25f * rg, grey = 0.42f + 0.18f * rg;
                        m.Cone(x + (rr - 0.5f) * 0.3f, 0f, z + (rg - 0.5f) * 0.3f, rad, h, 5, grey, grey * 0.98f, grey * 0.94f, rr * 6.0);
                    }
                    else
                    {
                        // a tree: a trunk (a narrow cone) and a crown of two stacked cones
                        float tx = x + (rr - 0.5f) * 0.5f, tz = z + (rg - 0.5f) * 0.5f, h = 1.6f + 1.2f * rr, dark = 0.8f + 0.4f * rg;
                        m.Cone(tx, 0f, tz, 0.14f, 0.9f, 4, 0.32f, 0.22f, 0.12f);
                        m.Cone(tx, 0.5f, tz, 0.62f, h * 0.65f, 6, 0.13f * dark, 0.30f * dark, 0.12f * dark, rg * 6.0);
                        m.Cone(tx, 0.5f + h * 0.35f, tz, 0.45f, h * 0.6f, 6, 0.15f * dark, 0.34f * dark, 0.13f * dark, rr * 6.0);
                    }
                }
        }

        static void BuildRails(GeneratedMap map, MeshData m)
        {
            foreach (var r in map.Rails)
            {
                float dx = r.X1 - r.X0, dz = r.Z1 - r.Z0, len = (float)Math.Sqrt(dx * dx + dz * dz);
                if (len < 2f) continue;
                double yaw = Math.Atan2(dx, dz);                                    // along +z is yaw 0
                float ux = dx / len, uz = dz / len;
                int steps = (int)(len / 4f);
                for (int i = 0; i < steps; i++)                                      // ballast in 4 unit pieces (so a piece stays flat on the ground)
                {
                    float c = (i + 0.5f) * 4f, px = r.X0 + ux * c, pz = r.Z0 + uz * c;
                    m.Box(px, 0.005f, pz, 1.9f, 0.07f, 4.05f, yaw, 0.34f, 0.32f, 0.29f);
                }
                for (float c = 0.6f; c < len; c += 1.0f)
                {
                    float px = r.X0 + ux * c, pz = r.Z0 + uz * c;
                    m.Box(px, 0.075f, pz, 1.4f, 0.05f, 0.2f, yaw, 0.27f, 0.18f, 0.10f);   // sleepers
                }
                float nx = uz, nz = -ux;                                              // the two rails, 0.38 either side of the centre line
                for (int side = -1; side <= 1; side += 2)
                    for (int i = 0; i < steps; i++)
                    {
                        float c = (i + 0.5f) * 4f, px = r.X0 + ux * c + nx * 0.38f * side, pz = r.Z0 + uz * c + nz * 0.38f * side;
                        m.Box(px, 0.125f, pz, 0.06f, 0.07f, 4.05f, yaw, 0.33f, 0.34f, 0.36f);
                    }
            }
        }
    }
}
