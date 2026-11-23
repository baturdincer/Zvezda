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
        /// <summary>True for a match against the computer: this machine is the authority and there is no second human.</summary>
        public bool IsSingle { get; private set; }
        /// <summary>The settings of the single-player match (set by StartSingle, read by the spawner).</summary>
        public int SingleBotFaction { get; private set; }
        public string SingleDifficulty { get; private set; } = "normal";
        public int SingleSeed { get; private set; }
        public bool SurrenderedLocally { get; set; }
        /// <summary>This machine decides the match (host, or single player).</summary>
        public bool HasAuthority => Runner != null && Runner.IsRunning && (Runner.IsServer || IsSingle);
        public bool InSession => Runner != null && Runner.IsRunning;

        void Awake() { Instance = this; }

        public async void StartSession(bool asHost, string sessionName)
        {
            if (Busy || InSession) return;
            IsSingle = false; SurrenderedLocally = false;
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

        /// <summary>
        /// Single player: the human against the computer, no network and no second window. Uses Fusion's single-player game mode
        /// (the same host-authoritative code path without a connection). GameMode.Single is NOT verified against the SDK; if it
        /// refuses to start, a local host session is tried instead (that one needs the Photon connection, like multiplayer).
        /// </summary>
        public async void StartSingle(int myFaction, int botFaction, string difficultyId, int seed)
        {
            if (Busy || InSession) return;
            if (!WorldSpawner.PrefabsPresent()) { Status = "Network prefabs missing - run menu Zvezda > Setup Project"; return; }
            Busy = true;
            IsSingle = true; SurrenderedLocally = false;
            PreferredFaction = myFaction; SingleBotFaction = botFaction; SingleDifficulty = difficultyId; SingleSeed = seed;
            SessionName = "single-" + seed;
            Status = "Starting a single-player match...";
            World.Clear();
            GameEvents.Clear();

            bool ok = await TryStart(GameMode.Single);
            if (!ok)
            {
                string why = Status;
                Status = "Single-player mode could not start (" + why + "). Trying a local host session...";
                SessionName = "single-" + seed + "-" + System.Guid.NewGuid().ToString("N").Substring(0, 6);
                ok = await TryStart(GameMode.Host);
                if (!ok) Status = "Could not start: " + why + " / " + Status;
            }
            Busy = false;
            if (ok) Status = "Single player vs " + GameDatabase.FactionAt(botFaction).name + " (" + difficultyId + ")";
            else IsSingle = false;
        }

        async System.Threading.Tasks.Task<bool> TryStart(GameMode mode)
        {
            var go = new GameObject("NetworkRunner");
            go.transform.SetParent(transform);
            Runner = go.AddComponent<NetworkRunner>();
            go.AddComponent<PlayerSpawner>();
            var scene = SceneRef.FromIndex(SceneManager.GetActiveScene().buildIndex);
            var result = await Runner.StartGame(new StartGameArgs
            {
                GameMode = mode,
                SessionName = SessionName,
                Scene = scene,
                SceneManager = go.AddComponent<NetworkSceneManagerDefault>()
            });
            if (result.Ok)
            {
                var bot = go.AddComponent<BotController>();
                var faction = GameDatabase.FactionAt(SingleBotFaction);
                if (!bot.Init(Runner, faction.id, SingleDifficulty, SingleSeed)) Status = "The computer opponent could not be set up (see the console).";
                return true;
            }
            Status = result.ShutdownReason + " " + result.ErrorMessage;
            if (Runner != null) Destroy(Runner.gameObject);
            Runner = null;
            return false;
        }

        public async void LeaveSession()
        {
            if (Runner == null) return;
            var r = Runner;
            Runner = null;
            wasRunning = false;
            await r.Shutdown();
            World.Clear();
            IsSingle = false; SurrenderedLocally = false;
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
