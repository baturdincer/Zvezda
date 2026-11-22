using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// Builds the whole client at startup from code: managers, camera, light and the map floor.
    /// The scene file can therefore stay empty, which keeps the repository free of hand-edited
    /// scene YAML and makes the project trivial to set up (menu: Zvezda > Setup Project).
    /// </summary>
    public static class Bootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Start()
        {
            if (ZvezdaNetwork.Instance != null) return;
            GameDatabase.EnsureLoaded();
            Application.runInBackground = true;      // two instances on one PC: neither may pause when unfocused
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;

            var root = new GameObject("Zvezda");
            Object.DontDestroyOnLoad(root);
            root.AddComponent<ZvezdaNetwork>();
            root.AddComponent<FogOfWar>();
            root.AddComponent<SelectionController>();
            root.AddComponent<GameUI>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            root.AddComponent<UiStress>();            // F9: UI stress test (editor and development builds only)
#endif
            root.AddComponent<AI.GatewayLauncher>();
            root.AddComponent<AI.AiCommanderPanel>();

            var cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.03f, 0.03f, 0.04f);
            cam.fieldOfView = 45f;
            cam.farClipPlane = 400f;
            if (cam.GetComponent<RtsCamera>() == null) cam.gameObject.AddComponent<RtsCamera>();
            Object.DontDestroyOnLoad(cam.gameObject);

            if (Object.FindAnyObjectByType<Light>() == null)
            {
                var lightGo = new GameObject("Sun");
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.1f;
                light.color = new Color(1f, 0.95f, 0.88f);
                lightGo.transform.rotation = Quaternion.Euler(52f, -35f, 0f);
                Object.DontDestroyOnLoad(lightGo);
            }
            RenderSettings.ambientLight = new Color(0.42f, 0.42f, 0.45f);
            BuildTerrain(root.transform);
        }

        static void BuildTerrain(Transform parent)
        {
            float size = GameDatabase.Map.mapSize;
            if (ModelLibrary.Spawn(parent, "ground", Color.white) != null)
            {
                // Generated terrain: one vertex-coloured ground mesh and two railway lines that cross
                // at the Central Rail Junction.
                const float segment = 8f;
                int count = Mathf.RoundToInt(size / segment);
                for (int i = 0; i < count; i++)
                {
                    float offset = -size / 2f + segment / 2f + i * segment;
                    var northSouth = ModelLibrary.Spawn(parent, "rail", Color.white);
                    if (northSouth == null) break;
                    northSouth.transform.localPosition = new Vector3(0f, 0.005f, offset);
                    var eastWest = ModelLibrary.Spawn(parent, "rail", Color.white);
                    eastWest.transform.localPosition = new Vector3(offset, 0.01f, 0f);
                    eastWest.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                }
                return;
            }
            // Fallback without generated models: a flat plane with zone tiles.
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            Object.Destroy(ground.GetComponent<Collider>());
            ground.name = "Ground";
            ground.transform.SetParent(parent, false);
            ground.transform.localScale = new Vector3(size / 10f, 1f, size / 10f);
            Visuals.Paint(ground.GetComponent<Renderer>(), new Color(0.30f, 0.31f, 0.27f));

            // Two railway lines crossing at the Central Rail Junction, and a concrete apron per zone.
            Color rail = new Color(0.16f, 0.15f, 0.14f);
            Visuals.Part(parent, PrimitiveType.Cube, new Vector3(0f, 0.01f, 0f), new Vector3(size, 0.02f, 1.2f), rail).name = "RailEW";
            Visuals.Part(parent, PrimitiveType.Cube, new Vector3(0f, 0.01f, 0f), new Vector3(1.2f, 0.02f, size), rail).name = "RailNS";
            foreach (var z in GameDatabase.Map.zones)
            {
                float s = z.halfSize * 2f - 1.5f;
                bool dark = (Mathf.RoundToInt(z.centerX / 32f) + Mathf.RoundToInt(z.centerZ / 32f)) % 2 == 0;
                Visuals.Part(parent, PrimitiveType.Cube, new Vector3(z.centerX, 0.004f, z.centerZ), new Vector3(s, 0.008f, s),
                    dark ? new Color(0.27f, 0.28f, 0.25f) : new Color(0.33f, 0.33f, 0.29f)).name = "Zone_" + z.id;
            }
        }
    }
}
