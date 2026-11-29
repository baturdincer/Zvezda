using System.Collections.Generic;
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// Per-player fog of war. This component is the single VisibilityService of the client: the
    /// renderer, the selection code and the AI snapshot builder all ask it what the local player
    /// can see. A cell is Visible while it is inside the sight radius of one of the local player's
    /// own units or buildings, Explored once it has been visible, otherwise Unexplored.
    /// </summary>
    public class FogOfWar : MonoBehaviour
    {
        public static FogOfWar Instance { get; private set; }

        const byte Unexplored = 0, Explored = 1, Visible = 2;
        const float Interval = 0.15f;

        public Texture2D Texture { get; private set; }
        public readonly HashSet<string> ExploredZones = new HashSet<string>();
        /// <summary>Time.time when an enemy soldier was last in sight; negative = never.</summary>
        public float LastEnemySoldierSeenAt = -1f;

        int size;
        byte[] cells;
        Color32[] pixels;
        float timer;
        bool revealAll;
        int ownerIndex = -2;
        int builtVersion = -1;
        GameObject quad;

        void Awake()
        {
            Instance = this;
            GameDatabase.EnsureLoaded();
            quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(quad.GetComponent<Collider>());
            quad.name = "FogOverlay";
            quad.transform.SetParent(transform, false);
            quad.transform.position = new Vector3(0f, 0.22f, 0f);   // above the rail bed, below everything that matters
            quad.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            Build();
        }

        /// <summary>(Re)creates the fog for the map in use: the size of the map decides the size of the fog texture (96 -> 96 x 96, 192 -> 192 x 192).</summary>
        void Build()
        {
            builtVersion = GameDatabase.Catalog.MapVersion;
            size = GameDatabase.Map.mapSize;
            cells = new byte[size * size];
            pixels = new Color32[size * size];
            if (Texture != null) Destroy(Texture);
            Texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            quad.transform.localScale = new Vector3(size, size, 1f);
            var mat = new Material(Shader.Find("Sprites/Default")) { mainTexture = Texture };
            quad.GetComponent<Renderer>().material = mat;
            ResetFog();
        }

        public bool RevealedAll => revealAll;
        public bool CellExplored(int x, int z) => x >= 0 && z >= 0 && x < size && z < size && cells[z * size + x] != Unexplored;

        public void ResetFog()
        {
            TerrainView.HideObstacles();
            System.Array.Clear(cells, 0, cells.Length);
            ExploredZones.Clear();
            revealAll = false;
            Upload();
        }

        void Update()
        {
            timer -= Time.deltaTime;
            if (timer > 0f) return;
            timer = Interval;
            if (builtVersion != GameDatabase.Catalog.MapVersion) Build();          // another map is in use

            var local = PlayerAgent.Local;
            int index = local != null ? local.PlayerIndex : -2;
            if (index != ownerIndex) { ownerIndex = index; ResetFog(); }
            // When the match is over the whole map is revealed.
            revealAll = World.Match != null && World.Match.IsSpawned && World.Match.Phase == MatchState.PhaseEnded;

            for (int i = 0; i < cells.Length; i++) if (cells[i] == Visible) cells[i] = Explored;
            if (local != null)
            {
                foreach (var u in World.Units) if (u.Alive && u.OwnerIndex == index) Reveal(u.transform.position, u.Sight);
                foreach (var b in World.Buildings) if (b.Alive && b.OwnerIndex == index) Reveal(b.transform.position, b.Sight);
                foreach (var v in World.Villages) if (v.Alive && v.OwnerIndex == index) Reveal(v.transform.position, v.Sight);      // a village you own sees around itself
            }
            foreach (var z in GameDatabase.Map.zones)
                if (!ExploredZones.Contains(z.id) && ZoneSeen(z)) ExploredZones.Add(z.id);

            foreach (var u in World.Units)
            {
                Apply(u);
                // the last time an enemy SOLDIER was in this player's sight (the AI is told how long ago, never where)
                if (u.Alive && !u.IsMine && u.OwnerIndex >= 0 && u.IsMilitary && local != null && !revealAll && Cell(u.transform.position) == Visible) LastEnemySoldierSeenAt = Time.time;
            }
            foreach (var b in World.Buildings) Apply(b);
            foreach (var n in World.Nodes) Apply(n);
            foreach (var v in World.Villages) Apply(v);
            foreach (var c in World.Colonies) Apply(c);
            TerrainView.RevealExplored(this);               // trees and rocks only where the ground is known
            Upload();
        }

        void Reveal(Vector3 center, float radius)
        {
            GridMap.ToCell(center, out int cx, out int cz);
            int r = Mathf.CeilToInt(radius);
            float r2 = radius * radius;
            for (int x = cx - r; x <= cx + r; x++)
                for (int z = cz - r; z <= cz + r; z++)
                {
                    if (x < 0 || z < 0 || x >= size || z >= size) continue;
                    float dx = x - cx, dz = z - cz;
                    if (dx * dx + dz * dz <= r2) cells[z * size + x] = Visible;
                }
        }

        bool ZoneSeen(ZoneDef z)
        {
            float h = z.halfSize * 0.5f;
            var c = new Vector3(z.centerX, 0f, z.centerZ);
            return IsExplored(c) || IsExplored(c + new Vector3(h, 0, h)) || IsExplored(c + new Vector3(-h, 0, h)) ||
                   IsExplored(c + new Vector3(h, 0, -h)) || IsExplored(c + new Vector3(-h, 0, -h));
        }

        byte Cell(Vector3 world)
        {
            GridMap.ToCell(world, out int x, out int z);
            if (x < 0 || z < 0 || x >= size || z >= size) return Unexplored;
            return cells[z * size + x];
        }

        /// <summary>Is this position inside the local player's current vision?</summary>
        public bool IsVisible(Vector3 world) => revealAll || Cell(world) == Visible;
        public bool IsExplored(Vector3 world) => revealAll || Cell(world) != Unexplored;

        /// <summary>The one rule that decides whether the local player may know about an entity right now.</summary>
        public bool CanSee(Entity e)
        {
            if (e == null || !e.IsSpawned) return false;
            if (revealAll || e.IsMine) return true;
            // terrain features and neutral settlements stay known once found (what they are and where; who owns a village is only shown while it is in sight)
            if (e is ResourceNode || e is Village || e is TradeColony) return IsExplored(e.transform.position);
            return IsVisible(e.transform.position);
        }

        /// <summary>Called for every entity, and immediately when one spawns, so nothing flashes on screen.</summary>
        public void Apply(Entity e)
        {
            if (e == null || !e.IsSpawned) return;
            bool was = e.VisibleToLocal;
            bool now = CanSee(e);
            e.SetVisible(now);
            if (now && !was && !e.IsMine && e is UnitEntity && e.OwnerIndex >= 0 && PlayerAgent.Local != null)
                GameEvents.AddThrottled("ENEMY_SPOTTED", GameDatabase.ZoneAt(e.transform.position).id, e.TypeId, 10f);
        }

        void Upload()
        {
            for (int i = 0; i < cells.Length; i++)
            {
                byte a = revealAll ? (byte)0 : cells[i] == Visible ? (byte)0 : cells[i] == Explored ? (byte)150 : (byte)255;
                pixels[i] = new Color32(6, 6, 8, a);
            }
            Texture.SetPixels32(pixels);
            Texture.Apply(false);
        }
    }
}
