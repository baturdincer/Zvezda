// Minimal hand-written stand-in for the parts of the Photon Fusion 2 API that Zvezda uses.
// It exists ONLY so the scripts can be type-checked on a machine without Unity or the Fusion SDK
// (see tools/typecheck/README.md). It is never part of the Unity project or a build.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Fusion.Sockets
{
    // In the real SDK these live in Fusion.Sockets (confirmed by the Unity compiler: ReliableKey is not in the Fusion namespace).
    public enum NetDisconnectReason { Unknown = 0 }
    public enum NetConnectFailedReason { Timeout = 0 }
    public struct NetAddress { }
    public struct ReliableKey { }
}

namespace Fusion
{
    using Fusion.Sockets;

    public struct PlayerRef : IEquatable<PlayerRef>
    {
        public int PlayerId;
        public static PlayerRef None => default;
        public bool IsNone => PlayerId == 0;
        public bool Equals(PlayerRef other) => PlayerId == other.PlayerId;
        public override bool Equals(object obj) => obj is PlayerRef p && Equals(p);
        public override int GetHashCode() => PlayerId;
        public static bool operator ==(PlayerRef a, PlayerRef b) => a.PlayerId == b.PlayerId;
        public static bool operator !=(PlayerRef a, PlayerRef b) => a.PlayerId != b.PlayerId;
    }

    // ---- phase 6: session lobby API. EVERYTHING in this block is written from the Fusion 2 documentation and memory, NOT checked
    // against the SDK. Run the Unity menu "Zvezda > Report Fusion API" and send FusionApi.txt: the real signatures replace these.
    public enum SessionLobby { Invalid = 0, Shared = 1, ClientServer = 2, Custom = 3 }
    public struct NetworkInput { }
    public struct SimulationMessagePtr { }
    public class HostMigrationToken { }
    public static class NetworkRunnerCallbackArgs { public class ConnectRequest { } }

    public struct SessionProperty
    {
        public object PropertyValue => null;
        public static implicit operator SessionProperty(string value) => default;
        public static implicit operator SessionProperty(int value) => default;
    }

    public class SessionInfo
    {
        public string Name => "";
        public string Region => "";
        public int PlayerCount => 0;
        public int MaxPlayers => 0;
        public bool IsOpen { get; set; }
        public bool IsVisible { get; set; }
        public IReadOnlyDictionary<string, SessionProperty> Properties => null;
    }

    public interface INetworkRunnerCallbacks
    {
        void OnPlayerJoined(NetworkRunner runner, PlayerRef player);
        void OnPlayerLeft(NetworkRunner runner, PlayerRef player);
        void OnInput(NetworkRunner runner, NetworkInput input);
        void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input);
        void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason);
        void OnConnectedToServer(NetworkRunner runner);
        void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason);
        void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token);
        void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason);
        void OnUserSimulationMessage(NetworkRunner runner, SimulationMessagePtr message);
        void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList);
        void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data);
        void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken);
        void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ArraySegment<byte> data);
        void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress);
        void OnSceneLoadDone(NetworkRunner runner);
        void OnSceneLoadStart(NetworkRunner runner);
        void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player);
        void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player);
    }

    public enum GameMode { Single = 1, Shared = 2, Server = 3, Host = 4, Client = 5, AutoHostOrClient = 6 }
    public enum ShutdownReason { Ok, Error, GameNotFound, GameIsFull, DisconnectedByPluginLogic }

    public struct SceneRef
    {
        public bool IsValid;
        public static SceneRef FromIndex(int index) => new SceneRef { IsValid = index >= 0 };
    }

    public struct NetworkSceneInfo
    {
        public void AddSceneRef(SceneRef sceneRef, LoadSceneMode loadSceneMode = LoadSceneMode.Single) { }
        public static implicit operator NetworkSceneInfo(SceneRef sceneRef) => default;
    }

    public interface INetworkSceneManager { }
    public class NetworkSceneManagerDefault : MonoBehaviour, INetworkSceneManager { }

    public struct StartGameArgs
    {
        public GameMode GameMode;
        public string SessionName;
        public NetworkSceneInfo? Scene;
        public INetworkSceneManager SceneManager;
        public int? PlayerCount;
        public string CustomLobbyName;                                   // unverified (phase 6)
        public Dictionary<string, SessionProperty> SessionProperties;     // unverified (phase 6)
        public bool? IsVisible;                                           // unverified (phase 6)
        public bool? IsOpen;                                              // unverified (phase 6)
    }

    public class StartGameResult
    {
        public bool Ok;
        public ShutdownReason ShutdownReason;
        public string ErrorMessage;
    }

    public class NetworkRunner : MonoBehaviour
    {
        public delegate void OnBeforeSpawned(NetworkRunner runner, NetworkObject obj);
        public bool ProvideInput;
        public bool IsRunning => false;
        public bool IsServer => false;
        public bool IsClient => false;
        public PlayerRef LocalPlayer => default;
        public float DeltaTime => 0f;
        public IEnumerable<PlayerRef> ActivePlayers => Array.Empty<PlayerRef>();
        public Task<StartGameResult> StartGame(StartGameArgs args) => Task.FromResult(new StartGameResult());
        public Task<StartGameResult> JoinSessionLobby(SessionLobby lobby, string lobbyId = null) => Task.FromResult(new StartGameResult());   // unverified (phase 6)
        public void AddCallbacks(params object[] callbacks) { }                                                                           // unverified (phase 6)
        public SessionInfo SessionInfo => null;                                                                                           // unverified (phase 6)
        public Task Shutdown(bool destroyGameObject = true) => Task.CompletedTask;
        public NetworkObject Spawn(NetworkObject prefab, Vector3? position = null, Quaternion? rotation = null,
            PlayerRef? inputAuthority = null, OnBeforeSpawned onBeforeSpawned = null) => null;
        public void Despawn(NetworkObject networkObject) { }
    }

    public class NetworkObject : MonoBehaviour
    {
        public PlayerRef InputAuthority => default;
        public bool HasStateAuthority => false;
        public bool HasInputAuthority => false;
        public NetworkRunner Runner => null;
    }

    public abstract class SimulationBehaviour : MonoBehaviour
    {
        public NetworkRunner Runner => null;
        public NetworkObject Object => null;
        public virtual void FixedUpdateNetwork() { }
        public virtual void Render() { }
    }

    public abstract class NetworkBehaviour : SimulationBehaviour
    {
        public bool HasStateAuthority => false;
        public bool HasInputAuthority => false;
        public virtual void Spawned() { }
        public virtual void Despawned(NetworkRunner runner, bool hasState) { }
    }

    [AttributeUsage(AttributeTargets.Property)]
    public class NetworkedAttribute : Attribute { }

    // Fusion 2 declares a fixed-size networked array as   [Networked, Capacity(8)] NetworkArray<int> Name => default;
    // NOT verified against the SDK in this repository: the shape below is taken from the Fusion 2 documentation. Only
    // Length, Get and Set are used: a method call works on the struct a property returns, an indexer assignment would not.
    [AttributeUsage(AttributeTargets.Property)]
    public class CapacityAttribute : Attribute { public CapacityAttribute(int count) { } }

    public struct NetworkArray<T> where T : unmanaged
    {
        public int Length => 0;
        public T Get(int index) => default;
        public void Set(int index, T value) { }
    }

    [Flags] public enum RpcSources { StateAuthority = 1, InputAuthority = 2, Proxies = 4, All = 7 }
    [Flags] public enum RpcTargets { StateAuthority = 1, InputAuthority = 2, Proxies = 4, All = 7 }

    [AttributeUsage(AttributeTargets.Method)]
    public class RpcAttribute : Attribute
    {
        public RpcAttribute() { }
        public RpcAttribute(RpcSources sources, RpcTargets targets) { }
    }

    public struct RpcInfo { public PlayerRef Source; }

    public interface IPlayerJoined { void PlayerJoined(PlayerRef player); }
    public interface IPlayerLeft { void PlayerLeft(PlayerRef player); }
}
