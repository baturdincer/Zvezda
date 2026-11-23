using UnityEngine;

namespace Zvezda
{
    /// <summary>Builds the placeholder art out of primitives: brutalist blocks in concrete grey and red.</summary>
    public static class Visuals
    {
        public static readonly Color Concrete = new Color(0.46f, 0.46f, 0.44f);
        public static readonly Color DarkSteel = new Color(0.2f, 0.21f, 0.23f);
        public static readonly Color Soot = new Color(0.08f, 0.08f, 0.08f);
        public static readonly Color Brass = new Color(0.85f, 0.68f, 0.2f);
        public static readonly Color SovietRed = new Color(0.72f, 0.09f, 0.07f);
        // A player's colour and name come from the bloc they chose (factions.json). Two players of one bloc: the one with the
        // higher index gets the bloc's alternative palette (FactionRules.PaletteVariant). Refreshed once per frame.
        static readonly Color[] teamColors = new Color[GameLimits.MaxPlayers];
        static readonly FactionDef[] teamFactions = new FactionDef[GameLimits.MaxPlayers];
        static readonly int[] teamVariants = new int[GameLimits.MaxPlayers];
        static readonly int[] factionOfPlayer = new int[GameLimits.MaxPlayers];
        static int teamFrame = -1;

        static void RefreshTeams()
        {
            if (teamFrame == Time.frameCount) return;
            teamFrame = Time.frameCount;
            for (int i = 0; i < factionOfPlayer.Length; i++) { factionOfPlayer[i] = -1; teamFactions[i] = null; }
            foreach (var p in World.Players)
            {
                if (p == null || !p.IsSpawned || p.PlayerIndex < 0 || p.PlayerIndex >= factionOfPlayer.Length) continue;
                var f = p.Faction;
                if (f == null) continue;
                factionOfPlayer[p.PlayerIndex] = f.index; teamFactions[p.PlayerIndex] = f;
            }
            for (int i = 0; i < teamColors.Length; i++)
            {
                if (teamFactions[i] == null) { teamColors[i] = Color.gray; teamVariants[i] = 0; continue; }
                teamVariants[i] = FactionRules.PaletteVariant(factionOfPlayer, i);
                teamColors[i] = Hex(FactionRules.PaletteOf(teamFactions[i], teamVariants[i]).primary);
            }
        }

        public static Color Hex(string hex)
        {
            var c = Rgb.FromHex(hex);
            return new Color(c.r, c.g, c.b);
        }

        /// <summary>The bloc of a player slot, or null (neutral, or the bloc is not known yet).</summary>
        public static FactionDef FactionOf(int owner)
        {
            RefreshTeams();
            return owner >= 0 && owner < teamFactions.Length ? teamFactions[owner] : null;
        }

        public static int PaletteVariantOf(int owner)
        {
            RefreshTeams();
            return owner >= 0 && owner < teamVariants.Length ? teamVariants[owner] : 0;
        }

        public static Color TeamColor(int owner)
        {
            RefreshTeams();
            return owner >= 0 && owner < teamColors.Length ? teamColors[owner] : Color.gray;
        }

        public static string TeamName(int owner)
        {
            var f = FactionOf(owner);
            return f != null ? f.name : "Neutral";
        }

        static Shader litShader;

        /// <summary>
        /// Gives a renderer a flat colour using the project's own shader (Resources/Shaders/ZvezdaLit),
        /// which is always present in a build - unlike the Standard shader of the default material.
        /// </summary>
        public static void Paint(Renderer renderer, Color color)
        {
            renderer.sharedMaterial = SharedMaterial(color);
        }

        static readonly System.Collections.Generic.Dictionary<Color32, Material> materials =
            new System.Collections.Generic.Dictionary<Color32, Material>();

        /// <summary>One material per distinct colour, shared by every object that uses it.</summary>
        public static Material SharedMaterial(Color color)
        {
            Color32 key = color;
            if (materials.TryGetValue(key, out var existing) && existing != null) return existing;
            if (litShader == null) litShader = Resources.Load<Shader>("Shaders/ZvezdaLit");
            if (litShader == null) litShader = Shader.Find("Sprites/Default");
            var material = new Material(litShader);
            material.color = color;
            materials[key] = material;
            return material;
        }

        public static GameObject Part(Transform parent, PrimitiveType type, Vector3 localPos, Vector3 scale, Color color,
            Vector3? euler = null)
        {
            var go = GameObject.CreatePrimitive(type);
            var col = go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);          // picking is done by math, not physics
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            if (euler.HasValue) go.transform.localEulerAngles = euler.Value;
            Paint(go.GetComponent<Renderer>(), color);
            return go;
        }

        public static GameObject Ring(Transform parent, float radius)
        {
            var ring = Part(parent, PrimitiveType.Cylinder, new Vector3(0f, 0.03f, 0f),
                new Vector3(radius * 2f, 0.02f, radius * 2f), new Color(0.2f, 1f, 0.3f));
            ring.name = "SelectionRing";
            return ring;
        }

        public static void BuildUnit(Transform root, UnitDef def, Color team, int owner = -1)
        {
            if (ModelLibrary.Spawn(root, def.id, team, FactionOf(owner)?.id) != null) return;
            switch (def.id)      // fallback when Resources/Models is missing: plain primitives
            {
                case "trudovik":
                    Part(root, PrimitiveType.Capsule, new Vector3(0, 0.55f, 0), new Vector3(0.5f, 0.55f, 0.5f), Concrete);
                    Part(root, PrimitiveType.Cube, new Vector3(0, 1.12f, 0), new Vector3(0.42f, 0.14f, 0.42f), team);
                    break;
                case "red_guard":
                    Part(root, PrimitiveType.Capsule, new Vector3(0, 0.65f, 0), new Vector3(0.55f, 0.65f, 0.55f), team);
                    Part(root, PrimitiveType.Cube, new Vector3(0.28f, 0.8f, 0.25f), new Vector3(0.07f, 0.07f, 0.9f), DarkSteel);
                    break;
                case "at_rifleman":
                    Part(root, PrimitiveType.Capsule, new Vector3(0, 0.6f, 0), new Vector3(0.6f, 0.6f, 0.6f), team);
                    Part(root, PrimitiveType.Cylinder, new Vector3(0.3f, 0.75f, 0.45f), new Vector3(0.1f, 0.85f, 0.1f), DarkSteel,
                        new Vector3(90, 0, 0));
                    Part(root, PrimitiveType.Cube, new Vector3(0, 1.25f, 0), new Vector3(0.3f, 0.12f, 0.3f), Brass);
                    break;
                case "t34":
                    Part(root, PrimitiveType.Cube, new Vector3(0, 0.45f, 0), new Vector3(1.5f, 0.6f, 2.3f), DarkSteel);
                    Part(root, PrimitiveType.Cube, new Vector3(0, 0.95f, -0.1f), new Vector3(0.95f, 0.45f, 1.1f), team);
                    Part(root, PrimitiveType.Cylinder, new Vector3(0, 0.98f, 1.0f), new Vector3(0.14f, 0.8f, 0.14f), DarkSteel,
                        new Vector3(90, 0, 0));
                    break;
                case "scout_moto":
                    Part(root, PrimitiveType.Cube, new Vector3(0, 0.45f, 0), new Vector3(0.3f, 0.35f, 1.3f), team);
                    Part(root, PrimitiveType.Cylinder, new Vector3(0, 0.3f, 0.55f), new Vector3(0.6f, 0.08f, 0.6f), Soot, new Vector3(0, 0, 90));
                    Part(root, PrimitiveType.Cylinder, new Vector3(0, 0.3f, -0.55f), new Vector3(0.6f, 0.08f, 0.6f), Soot, new Vector3(0, 0, 90));
                    break;
                default: // katyusha
                    Part(root, PrimitiveType.Cube, new Vector3(0, 0.5f, 0), new Vector3(1.3f, 0.6f, 2.5f), DarkSteel);
                    Part(root, PrimitiveType.Cube, new Vector3(0, 0.95f, 0.85f), new Vector3(1.1f, 0.5f, 0.7f), team);
                    Part(root, PrimitiveType.Cube, new Vector3(0, 1.3f, -0.35f), new Vector3(1.2f, 0.3f, 1.7f), Concrete, new Vector3(-22, 0, 0));
                    break;
            }
        }

        public static void BuildBuilding(Transform root, BuildingDef def, Color team, int owner = -1)
        {
            if (ModelLibrary.Spawn(root, def.id, team, FactionOf(owner)?.id) != null) return;
            float s = def.size - 0.6f;
            switch (def.id)
            {
                case "assembly":
                    Part(root, PrimitiveType.Cube, new Vector3(0, 1.2f, 0), new Vector3(s, 2.4f, s), Concrete);
                    Part(root, PrimitiveType.Cube, new Vector3(0, 3.3f, 0), new Vector3(1.6f, 2.0f, 1.6f), DarkSteel);
                    Part(root, PrimitiveType.Sphere, new Vector3(0, 4.7f, 0), new Vector3(0.9f, 0.9f, 0.9f), Brass);
                    Part(root, PrimitiveType.Cube, new Vector3(0, 2.5f, 0), new Vector3(s + 0.1f, 0.3f, s + 0.1f), team);
                    break;
                case "heavy_foundry":
                    Part(root, PrimitiveType.Cube, new Vector3(0, 1.0f, 0), new Vector3(s, 2.0f, s), DarkSteel);
                    Part(root, PrimitiveType.Cylinder, new Vector3(-0.9f, 3.0f, 0.9f), new Vector3(0.6f, 1.6f, 0.6f), Concrete);
                    Part(root, PrimitiveType.Cylinder, new Vector3(0.9f, 2.6f, 0.9f), new Vector3(0.6f, 1.2f, 0.6f), Concrete);
                    Part(root, PrimitiveType.Cube, new Vector3(0, 2.1f, -0.6f), new Vector3(s, 0.25f, 1.6f), team);
                    break;
                case "design_bureau":
                    Part(root, PrimitiveType.Cube, new Vector3(0, 1.4f, 0), new Vector3(s, 2.8f, s * 0.7f), Concrete);
                    Part(root, PrimitiveType.Cube, new Vector3(0, 2.95f, 0), new Vector3(s + 0.3f, 0.2f, s * 0.7f + 0.3f), team);
                    Part(root, PrimitiveType.Cylinder, new Vector3(0, 3.9f, 0), new Vector3(0.12f, 0.9f, 0.12f), DarkSteel);
                    break;
                default: // kommunalka
                    Part(root, PrimitiveType.Cube, new Vector3(0, 1.7f, 0), new Vector3(s, 3.4f, s * 0.6f), Concrete);
                    Part(root, PrimitiveType.Cube, new Vector3(0, 3.5f, 0), new Vector3(s, 0.2f, s * 0.6f), team);
                    break;
            }
        }

        public static void BuildResourceNode(Transform root, int resource)
        {
            string id = GameDatabase.ResourceIds[resource];
            // A deposit model is looked up by the resource id ("deposit_<id>"); a resource without one gets the placeholder below.
            if (ModelLibrary.Spawn(root, "deposit_" + id, Color.white) != null) return;
            switch (id)
            {
                case "steel":
                    Part(root, PrimitiveType.Cube, new Vector3(-0.3f, 0.5f, 0.1f), new Vector3(1.1f, 1.0f, 1.0f), new Color(0.42f, 0.33f, 0.3f), new Vector3(12, 30, 8));
                    Part(root, PrimitiveType.Cube, new Vector3(0.5f, 0.35f, -0.4f), new Vector3(0.8f, 0.7f, 0.8f), new Color(0.55f, 0.56f, 0.6f), new Vector3(-10, 55, 14));
                    break;
                case "rare_metals":
                    Part(root, PrimitiveType.Cube, new Vector3(-0.2f, 0.4f, 0.0f), new Vector3(0.9f, 0.8f, 0.9f), new Color(0.2f, 0.2f, 0.25f), new Vector3(8, 25, 5));
                    Part(root, PrimitiveType.Cube, new Vector3(0.3f, 0.6f, 0.2f), new Vector3(0.35f, 1.2f, 0.35f), new Color(0.6f, 0.75f, 0.9f), new Vector3(0, 40, 10));
                    break;
                case "coal":
                    Part(root, PrimitiveType.Sphere, new Vector3(-0.3f, 0.4f, 0), new Vector3(1.2f, 0.9f, 1.2f), Soot);
                    Part(root, PrimitiveType.Sphere, new Vector3(0.5f, 0.3f, 0.3f), new Vector3(0.9f, 0.6f, 0.9f), Soot);
                    Part(root, PrimitiveType.Sphere, new Vector3(0.2f, 0.3f, -0.6f), new Vector3(0.8f, 0.6f, 0.8f), new Color(0.14f, 0.14f, 0.15f));
                    break;
                default:
                    Part(root, PrimitiveType.Cylinder, new Vector3(0, 0.15f, 0), new Vector3(1.8f, 0.15f, 1.8f), Soot);
                    Part(root, PrimitiveType.Cube, new Vector3(0, 1.4f, 0), new Vector3(0.25f, 2.6f, 0.25f), DarkSteel);
                    Part(root, PrimitiveType.Cube, new Vector3(0, 2.6f, 0.4f), new Vector3(0.2f, 0.2f, 1.6f), Brass, new Vector3(-15, 0, 0));
                    break;
            }
        }
    }
}
