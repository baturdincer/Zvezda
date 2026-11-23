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

    // ---- phase 6: session lobby API. Checked against the real SDK (Fusion 2.0.13) with the Unity menu "Zvezda > Report Fusion API":
    // see docs/fusion-api-2.0.13.txt. Where this block differs from that file, the file is right.
    public enum SessionLobby { Invalid = 0, ClientServer = 1, Shared = 2, Custom = 3 }
    public struct NetworkInput { }
    public struct SimulationMessagePtr { }
    public class HostMigrationToken { }
    public static class NetworkRunnerCallbackArgs { public class ConnectRequest { } }

    public class SessionProperty
    {
        public object PropertyValue => null;
        public static implicit operator SessionProperty(string value) => null;
        public static implicit operator SessionProperty(int value) => null;
        public static implicit operator string(SessionProperty value) => null;
        public static implicit operator int(SessionProperty value) => 0;
    }

    public class SessionInfo
    {
        public string Name => "";
        public string Region => "";
        public int PlayerCount => 0;
        public int MaxPlayers => 0;
        public bool IsOpen { get; set; }
        public bool IsVisible { get; set; }
        public System.Collections.ObjectModel.ReadOnlyDictionary<string, SessionProperty> Properties => null;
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
    public enum ShutdownReason
    {
        Ok = 0, Error = 1, IncompatibleConfiguration = 2, ServerInRoom = 3, DisconnectedByPluginLogic = 4, GameClosed = 5, GameNotFound = 6,
        MaxCcuReached = 7, InvalidRegion = 8, GameIdAlreadyExists = 9, GameIsFull = 10, InvalidAuthentication = 11, CustomAuthenticationFailed = 12,
        AuthenticationTicketExpired = 13, PhotonCloudTimeout = 14, AlreadyRunning = 15, InvalidArguments = 16, HostMigration = 17,
        ConnectionTimeout = 18, ConnectionRefused = 19, OperationTimeout = 20, OperationCanceled = 21
    }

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
        public string CustomLobbyName;                                
        public Dictionary<string, SessionProperty> SessionProperties;  
        public bool? IsVisible;                                        
        public bool? IsOpen;                                           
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
        public Task<StartGameResult> JoinSessionLobby(SessionLobby lobby, string lobbyId = null) => Task.FromResult(new StartGameResult());
        public void AddCallbacks(params INetworkRunnerCallbacks[] callbacks) { }
        public SessionInfo SessionInfo => null;
        public bool IsSinglePlayer => false;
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
        public T Set(int index, T value) => default;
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
