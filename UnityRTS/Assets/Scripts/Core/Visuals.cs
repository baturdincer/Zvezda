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
        // One entry per player slot (GameLimits.MaxPlayers). Phase 4 replaces the colour and name by the faction's own.
        static readonly Color[] Teams =
        {
            new Color(0.78f, 0.10f, 0.08f), new Color(0.16f, 0.36f, 0.62f), new Color(0.20f, 0.55f, 0.25f), new Color(0.85f, 0.65f, 0.12f),
            new Color(0.50f, 0.25f, 0.60f), new Color(0.15f, 0.60f, 0.62f), new Color(0.85f, 0.42f, 0.10f), new Color(0.80f, 0.80f, 0.78f)
        };
        static readonly string[] TeamNames =
        {
            "Red Collective", "Blue Collective", "Green Collective", "Gold Collective",
            "Violet Collective", "Teal Collective", "Orange Collective", "White Collective"
        };

        public static Color TeamColor(int owner) => owner >= 0 && owner < Teams.Length ? Teams[owner] : Color.gray;
        public static string TeamName(int owner) => owner >= 0 && owner < TeamNames.Length ? TeamNames[owner] : "Neutral";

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

        public static void BuildUnit(Transform root, UnitDef def, Color team)
        {
            if (ModelLibrary.Spawn(root, def.id, team) != null) return;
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

        public static void BuildBuilding(Transform root, BuildingDef def, Color team)
        {
            if (ModelLibrary.Spawn(root, def.id, team) != null) return;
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
