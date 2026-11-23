using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Zvezda
{
    /// <summary>
    /// Starts and stops the Photon Fusion session.
    ///
    /// Topology: Fusion 2 HOST MODE. One player's instance is both server and client (the "host");
    /// it holds state authority over every networked object and runs the whole simulation. The other
    /// player is a client with input authority over nothing but their own PlayerAgent, through which
    /// they send command RPCs. See docs/architecture.md for why this suits a two-player RTS prototype.
    /// </summary>
    public class ZvezdaNetwork : MonoBehaviour
    {
        public static ZvezdaNetwork Instance { get; private set; }

        public NetworkRunner Runner { get; private set; }
        public string SessionName { get; private set; } = "";
        public string Status { get; private set; } = "Not connected";
        public bool Busy { get; private set; }
        /// <summary>The bloc picked in the menu; sent to the host once the player object exists.</summary>
        public int PreferredFaction { get; set; }
        public bool IsHost => Runner != null && Runner.IsRunning && Runner.IsServer;
        public bool InSession => Runner != null && Runner.IsRunning;

        void Awake() { Instance = this; }

        public async void StartSession(bool asHost, string sessionName)
        {
            if (Busy || InSession) return;
            if (!WorldSpawner.PrefabsPresent()) { Status = "Network prefabs missing - run menu Zvezda > Setup Project"; return; }
            Busy = true;
            SessionName = sessionName;
            Status = (asHost ? "Creating" : "Joining") + " session '" + sessionName + "'...";
            World.Clear();
            GameEvents.Clear();

            var go = new GameObject("NetworkRunner");
            go.transform.SetParent(transform);
            Runner = go.AddComponent<NetworkRunner>();
            go.AddComponent<PlayerSpawner>();

            var scene = SceneRef.FromIndex(SceneManager.GetActiveScene().buildIndex);
            var sceneInfo = new NetworkSceneInfo();
            if (scene.IsValid) sceneInfo.AddSceneRef(scene, LoadSceneMode.Additive);

            var result = await Runner.StartGame(new StartGameArgs
            {
                GameMode = asHost ? GameMode.Host : GameMode.Client,
                SessionName = sessionName,
                PlayerCount = MatchState.PlayersNeeded,
                Scene = scene,
                SceneManager = go.AddComponent<NetworkSceneManagerDefault>()
            });

            Busy = false;
            if (result.Ok) Status = (asHost ? "Hosting '" : "Joined '") + sessionName + "'";
            else
            {
                Status = "Failed: " + result.ShutdownReason + " " + result.ErrorMessage;
                if (Runner != null) Destroy(Runner.gameObject);
                Runner = null;
            }
        }

        public async void LeaveSession()
        {
            if (Runner == null) return;
            var r = Runner;
            Runner = null;
            wasRunning = false;
            await r.Shutdown();
            World.Clear();
            Status = "Not connected";
        }

        void Update()
        {
            // Fusion destroys the runner object on shutdown (for example when the host leaves).
            bool running = Runner != null && Runner.IsRunning;
            if (running) wasRunning = true;
            else if (wasRunning && !Busy)
            {
                wasRunning = false;
                Runner = null;
                World.Clear();
                Status = "Disconnected from session";
            }
        }

        bool wasRunning;
    }
}
