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
        /// <summary>Bot arena (phase 12): both players of the single-player match are computer players (slot 0 is the local player object driven by a bot).</summary>
        public bool IsArena { get; private set; }
        public string ArenaDifficulty0 { get; private set; } = "normal";
        public bool SurrenderedLocally { get; set; }
        /// <summary>The map the host of a room chose (an index into map.json presets, and a seed; 0 = pick one at the start of the match).</summary>
        public int RoomMapPreset { get; private set; } = -1;
        public int RoomMapSeed { get; private set; }
        /// <summary>The map of the match about to start (read by WorldSpawner on the host): a single-player game is always on the Large map.</summary>
        public int ChosenMapPreset() => IsSingle ? MapRuntime.PresetIndex("large") : RoomMapPreset >= 0 ? RoomMapPreset : MapRuntime.PresetIndex(null);
        public int ChosenMapSeed() => IsSingle ? SingleSeed : RoomMapSeed;
        public int PlayersForMap() => 2;
        /// <summary>This machine decides the match (host, or single player).</summary>
        public bool HasAuthority => Runner != null && Runner.IsRunning && (Runner.IsServer || IsSingle);
        public bool InSession => Runner != null && Runner.IsRunning;

        void Awake()
        {
            Instance = this;
            Lobby = gameObject.AddComponent<LobbyService>();
        }

        /// <summary>The name the host gave the room (display only). SessionName is the room's unique id.</summary>
        public string RoomName { get; private set; } = "";
        /// <summary>Shown in the menu after a room ended or a connection failed.</summary>
        public string Notice { get; set; } = "";
        public LobbyService Lobby { get; private set; }

        /// <summary>A sentence for a player instead of a raw Fusion shutdown reason (the reason names are from the SDK's ShutdownReason, see docs/fusion-api-2.0.13.txt).</summary>
        public static string Explain(ShutdownReason reason, string detail = "")
        {
            string text;
            switch (reason)
            {
                case ShutdownReason.MaxCcuReached: text = "The Photon plan is full (its concurrent-user limit is reached). Try again later."; break;
                case ShutdownReason.GameNotFound: text = "That room no longer exists (the host may have left)."; break;
                case ShutdownReason.GameIsFull: text = "That room is full."; break;
                case ShutdownReason.GameClosed: text = "That room is closed: its match has already started."; break;
                case ShutdownReason.GameIdAlreadyExists: text = "A room with that id already exists. Try again."; break;
                case ShutdownReason.InvalidAuthentication:
                case ShutdownReason.CustomAuthenticationFailed:
                case ShutdownReason.AuthenticationTicketExpired: text = "Photon refused the connection: check the App Id (Fusion Hub)."; break;
                case ShutdownReason.PhotonCloudTimeout:
                case ShutdownReason.ConnectionTimeout:
                case ShutdownReason.OperationTimeout: text = "Could not reach Photon in time: check the internet connection."; break;
                case ShutdownReason.ConnectionRefused: text = "The connection was refused."; break;
                case ShutdownReason.IncompatibleConfiguration: text = "The other side runs a different build of the game."; break;
                case ShutdownReason.InvalidRegion: text = "The Photon region is not valid."; break;
                case ShutdownReason.AlreadyRunning: text = "A session is already running."; break;
                default: text = reason.ToString(); break;
            }
            return string.IsNullOrEmpty(detail) ? text : text + " (" + detail + ")";
        }
        bool wasHostedRoom;

        /// <summary>Host: the match has started - close the room to newcomers so the browser lists it as "in game".</summary>
        public void MarkRoomInGame()
        {
            if (!IsSingle && Runner != null) FusionLobbyAdapter.MarkInGame(Runner);
        }

        /// <summary>
        /// Host: creates a room. The room's session name is a generated unique id (also the AI gateway's match id); what the host
        /// typed is only the display name. Settings are published as session properties for the room browser.
        /// </summary>
        public async void HostRoom(string displayName, int mapSize, int seed, string password)
        {
            RoomMapPreset = mapSize; RoomMapSeed = seed;
            if (Busy || InSession) return;
            if (!WorldSpawner.PrefabsPresent()) { Status = "Network prefabs missing - run menu Zvezda > Setup Project"; return; }
            string id = Zvezda.Lobby.RoomRules.NewRoomId(new System.Random());
            string name = Zvezda.Lobby.RoomRules.CleanName(displayName, Zvezda.Lobby.RoomRules.SuggestName(new System.Random()));
            await StartRoom(GameMode.Host, id, name, FusionLobbyAdapter.Properties(id, name, password, mapSize, seed));
        }

        /// <summary>Client: joins a room from the browser. A password is only a polite door - the check is made here, by the joiner.</summary>
        public async void JoinRoom(Zvezda.Lobby.RoomListing room, string typedPassword)
        {
            if (Busy || InSession) return;
            if (!Zvezda.Lobby.RoomRules.Joinable(room)) { Status = "That room is " + Zvezda.Lobby.RoomRules.Label(Zvezda.Lobby.RoomRules.StatusOf(room)) + "."; return; }
            if (!Zvezda.Lobby.RoomRules.PasswordMatches(room, typedPassword)) { Status = "Wrong password."; return; }
            await StartRoom(GameMode.Client, room.Id, room.Name, null);
        }

        async System.Threading.Tasks.Task StartRoom(GameMode mode, string roomId, string roomName, System.Collections.Generic.Dictionary<string, SessionProperty> properties)
        {
            IsSingle = false; SurrenderedLocally = false; Notice = "";
            if (!WorldSpawner.PrefabsPresent()) { Status = "Network prefabs missing - run menu Zvezda > Setup Project"; return; }
            Busy = true;
            SessionName = roomId; RoomName = roomName;
            Status = (mode == GameMode.Host ? "Creating room '" : "Joining room '") + roomName + "'...";
            if (Lobby != null) Lobby.Disconnect();                     // the room gets a runner of its own
            World.Clear();
            GameEvents.Clear();
            bool ok = await TryStart(mode, properties);
            Busy = false;
            wasHostedRoom = ok && mode == GameMode.Host;
            if (ok) Status = (mode == GameMode.Host ? "Hosting room '" : "Joined room '") + roomName + "'";
            else if (Lobby != null) Lobby.Connect();                   // back to the room list
        }

        /// <summary>
        /// Single player: the human against the computer, no network and no second window. Uses Fusion's single-player game mode
        /// (the same host-authoritative code path without a connection). GameMode.Single is NOT verified against the SDK; if it
        /// refuses to start, a local host session is tried instead (that one needs the Photon connection, like multiplayer).
        /// </summary>
        public async void StartSingle(int myFaction, int botFaction, string difficultyId, int seed, string arenaDifficulty0 = null)
        {
            if (Busy || InSession) return;
            if (!WorldSpawner.PrefabsPresent()) { Status = "Network prefabs missing - run menu Zvezda > Setup Project"; return; }
            Busy = true;
            IsSingle = true; SurrenderedLocally = false;
            IsArena = arenaDifficulty0 != null; ArenaDifficulty0 = arenaDifficulty0 ?? "normal";
            PreferredFaction = myFaction; SingleBotFaction = botFaction; SingleDifficulty = difficultyId; SingleSeed = seed;
            SessionName = "single-" + Zvezda.Lobby.RoomRules.NewRoomId(new System.Random()); RoomName = "Single player";
            Status = "Starting a single-player match...";
            World.Clear();
            GameEvents.Clear();

            bool ok = await TryStart(GameMode.Single);
            if (!ok)
            {
                string why = Status;
                Status = "Single-player mode could not start (" + why + "). Trying a local host session...";
                SessionName = "single-" + Zvezda.Lobby.RoomRules.NewRoomId(new System.Random());
                ok = await TryStart(GameMode.Host);
                if (!ok) Status = "Could not start: " + why + " / " + Status;
            }
            Busy = false;
            if (ok) Status = "Single player vs " + GameDatabase.FactionAt(botFaction).name + " (" + difficultyId + ")";
            else { IsSingle = false; IsArena = false; }
        }

        async System.Threading.Tasks.Task<bool> TryStart(GameMode mode, System.Collections.Generic.Dictionary<string, SessionProperty> properties = null)
        {
            bool room = !IsSingle;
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
                SceneManager = go.AddComponent<NetworkSceneManagerDefault>(),
                // rooms of this game live in their own custom lobby, so rooms of other projects never mix with them
                CustomLobbyName = room ? Zvezda.Lobby.GameInfo.LobbyName : null,
                SessionProperties = properties,
                PlayerCount = room ? Zvezda.Lobby.GameInfo.MaxPlayers : (int?)null
            });
            if (result.Ok && IsSingle)
            {
                var bot = go.AddComponent<BotController>();
                var faction = GameDatabase.FactionAt(SingleBotFaction);
                if (IsArena)
                {
                    // two computer players: slot 0 is the local player object, driven by a bot of its own
                    var bot0 = go.AddComponent<BotController>();
                    bool ok0 = bot0.Init(Runner, GameDatabase.FactionAt(PreferredFaction).id, ArenaDifficulty0, SingleSeed + 7, 0);
                    bool ok1 = bot.Init(Runner, faction.id, SingleDifficulty, SingleSeed, 1);
                    if (!ok0 || !ok1) Status = "A bot of the arena could not be set up (see the console).";
                }
                else if (!bot.Init(Runner, faction.id, SingleDifficulty, SingleSeed)) Status = "The computer opponent could not be set up (see the console).";
                return true;
            }
            if (result.Ok) return true;
            Status = Explain(result.ShutdownReason, result.ErrorMessage);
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
            IsSingle = false; IsArena = false; SurrenderedLocally = false; wasHostedRoom = false;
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
                bool wasPlaying = World.IsPlaying;
                Runner = null;
                World.Clear();
                Status = "Disconnected from session";
                if (!IsSingle && !wasHostedRoom)                            // a client whose runner ended: the host closed the room
                    Notice = wasPlaying ? "The host left the match: the room is closed." : "The host left: the room is closed.";
                IsSingle = false;
            }
        }

        bool wasRunning;
    }
}
