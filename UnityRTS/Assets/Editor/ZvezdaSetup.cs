using System.IO;
using Fusion;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Zvezda;

/// <summary>
/// One-click project setup (menu: Zvezda > Setup Project). Run it once after importing the Photon
/// Fusion 2 SDK. It creates the seven network prefabs the game spawns, an (almost empty) scene, the
/// build settings and the player settings needed to run two instances on one PC.
/// </summary>
public static class ZvezdaSetup
{
    const string PrefabFolder = "Assets/Resources/Net";
    const string ScenePath = "Assets/Scenes/Main.unity";

    [MenuItem("Zvezda/Setup Project")]
    public static void SetupProject()
    {
        Directory.CreateDirectory(PrefabFolder);
        Directory.CreateDirectory("Assets/Scenes");

        CreatePrefab<UnitEntity>("Unit");
        CreatePrefab<BuildingEntity>("Building");
        CreatePrefab<ResourceNode>("ResourceNode");
        CreatePrefab<PlayerAgent>("PlayerAgent");
        CreatePrefab<MatchState>("MatchState");
        CreatePrefab<Village>("Village");
        CreatePrefab<TradeColony>("TradeColony");
        CreatePrefab<MarketState>("Market");
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        if (!File.Exists(ScenePath))
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

        PlayerSettings.productName = "Zvezda";
        PlayerSettings.companyName = "CSE377";
        PlayerSettings.runInBackground = true;                       // both instances must keep simulating
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.defaultScreenWidth = 1280;
        PlayerSettings.defaultScreenHeight = 720;
        PlayerSettings.resizableWindow = true;
        // The AI gateway is a local http:// service on 127.0.0.1.
        PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;
        AssetDatabase.SaveAssets();

        EditorSceneManager.OpenScene(ScenePath);
        EditorUtility.DisplayDialog("Zvezda",
            "Setup finished.\n\n" +
            "1. Enter your Photon Fusion App Id (menu Tools > Fusion > Fusion Hub).\n" +
            "2. If spawning fails with an unknown prefab error, run Tools > Fusion > Rebuild Prefab Table.\n" +
            "3. Press Play, or build the second player with Zvezda > Build Windows Player.", "OK");
    }

    static void CreatePrefab<T>(string name) where T : NetworkBehaviour
    {
        string path = PrefabFolder + "/" + name + ".prefab";
        if (File.Exists(path)) return;
        var go = new GameObject(name);
        go.AddComponent<NetworkObject>();
        go.AddComponent<T>();
        PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        Debug.Log("Zvezda: created " + path);
    }

    [MenuItem("Zvezda/Build Windows Player")]
    public static void BuildWindows()
    {
        if (!File.Exists(ScenePath)) SetupProject();
        const string output = "Builds/Zvezda/Zvezda.exe";
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        var report = BuildPipeline.BuildPlayer(new[] { ScenePath }, output, BuildTarget.StandaloneWindows64, BuildOptions.None);
        Debug.Log("Zvezda: build " + report.summary.result + " -> " + output);
        if (report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorUtility.RevealInFinder(output);
    }
}
