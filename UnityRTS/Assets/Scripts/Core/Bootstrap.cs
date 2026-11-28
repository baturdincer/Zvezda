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
            root.AddComponent<BotArena>();                                    // phase 12: bot-vs-bot balance runs (menu: Single player > Bot arena)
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
            cam.farClipPlane = 600f;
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
            // The ground, obstacles and railway come from the map in use (seeded, generated at run time: Sim/Map + TerrainMesh); it is
            // rebuilt by MapRuntime.Use when a match starts with another preset or seed.
            TerrainView.Attach(parent);
            TerrainView.Rebuild();
        }
    }
}
