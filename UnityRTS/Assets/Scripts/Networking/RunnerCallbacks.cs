using System;
using System.Collections.Generic;
using Fusion;
using Fusion.Sockets;      // NetAddress, NetConnectFailedReason, NetDisconnectReason, ReliableKey live here in the real SDK
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// Receives Fusion's runner callbacks. Only three matter to the game - the session list, the runner shutting down and the
    /// connection to the server dropping - and they are forwarded as plain C# events; every other callback is empty.
    ///
    /// !! The signatures below were written from the Fusion 2 documentation, NOT checked against the SDK in this project. If Unity
    /// reports a compile error here, run the menu "Zvezda > Report Fusion API" and send the generated FusionApi.txt: this file
    /// and tools/typecheck/FusionStubs.cs are the only places that need to change.
    ///
    /// It lives on its own GameObject (not on the runner's), and is registered with runner.AddCallbacks, so it is registered once.
    /// </summary>
    public class RunnerCallbacks : MonoBehaviour, INetworkRunnerCallbacks
    {
        public event Action<List<SessionInfo>> SessionListUpdated;
        public event Action<ShutdownReason> RunnerShutdown;
        public event Action<NetDisconnectReason> Disconnected;

        public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList) => SessionListUpdated?.Invoke(sessionList);
        public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason) => RunnerShutdown?.Invoke(shutdownReason);
        public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason) => Disconnected?.Invoke(reason);

        // ---- not used: the game spawns players through PlayerSpawner and has no per-tick input --------------------------
        public void OnPlayerJoined(NetworkRunner runner, PlayerRef player) { }
        public void OnPlayerLeft(NetworkRunner runner, PlayerRef player) { }
        public void OnInput(NetworkRunner runner, NetworkInput input) { }
        public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }
        public void OnConnectedToServer(NetworkRunner runner) { }
        public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) { }
        public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason) { }
        public void OnUserSimulationMessage(NetworkRunner runner, SimulationMessagePtr message) { }
        public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
        public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) { }
        public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ArraySegment<byte> data) { }
        public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }
        public void OnSceneLoadDone(NetworkRunner runner) { }
        public void OnSceneLoadStart(NetworkRunner runner) { }
        public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
    }
}
