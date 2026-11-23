using System.Collections.Generic;
using Fusion;
using UnityEngine;
using Zvezda.Lobby;

namespace Zvezda
{
    public enum LobbyState { Idle, Connecting, Ready, Failed }

    /// <summary>
    /// The room browser's connection: a NetworkRunner that has joined the game's own session lobby and only listens to the list
    /// of rooms. It is shut down before a room is created or joined (a room gets a runner of its own).
    /// Uses Fusion's JoinSessionLobby(SessionLobby.Custom, lobbyId), as listed in docs/fusion-api-2.0.13.txt.
    /// </summary>
    public class LobbyService : MonoBehaviour
    {
        public LobbyState State { get; private set; } = LobbyState.Idle;
        public string Message { get; private set; } = "";
        public IReadOnlyList<RoomListing> Rooms => rooms;
        public float UpdatedAt { get; private set; }

        List<RoomListing> rooms = new List<RoomListing>();
        NetworkRunner runner;
        GameObject runnerObject, callbackObject;

        public async void Connect()
        {
            if (State == LobbyState.Connecting || State == LobbyState.Ready) return;
            if (ZvezdaNetwork.Instance != null && ZvezdaNetwork.Instance.InSession) return;
            State = LobbyState.Connecting; Message = "Connecting to the lobby...";
            rooms = new List<RoomListing>();

            runnerObject = new GameObject("LobbyRunner");
            runnerObject.transform.SetParent(transform);
            runner = runnerObject.AddComponent<NetworkRunner>();
            callbackObject = new GameObject("LobbyCallbacks");
            callbackObject.transform.SetParent(transform);
            var callbacks = callbackObject.AddComponent<RunnerCallbacks>();
            callbacks.SessionListUpdated += OnSessionList;
            callbacks.RunnerShutdown += reason => { if (State == LobbyState.Ready) { State = LobbyState.Failed; Message = "The lobby connection ended: " + ZvezdaNetwork.Explain(reason); } };
            runner.AddCallbacks(callbacks);

            var result = await runner.JoinSessionLobby(SessionLobby.Custom, GameInfo.LobbyName);
            if (runner == null) return;                                        // disconnected while connecting
            if (result.Ok) { State = LobbyState.Ready; Message = "Connected. Rooms appear below."; UpdatedAt = Time.unscaledTime; }
            else
            {
                State = LobbyState.Failed;
                Message = "Could not reach the lobby: " + ZvezdaNetwork.Explain(result.ShutdownReason, result.ErrorMessage);
                Teardown();
            }
        }

        void OnSessionList(List<SessionInfo> list)
        {
            var all = new List<RoomListing>();
            foreach (var info in list) all.Add(FusionLobbyAdapter.ToListing(info));
            rooms = RoomRules.Browsable(all);
            UpdatedAt = Time.unscaledTime;
            Message = rooms.Count == 0 ? "No rooms yet. Create one." : rooms.Count + " room(s).";
        }

        /// <summary>Drops the connection and joins again: the list is refreshed from scratch.</summary>
        public void Refresh()
        {
            Disconnect();
            Connect();
        }

        public async void Disconnect()
        {
            var r = runner; var go = runnerObject;
            runner = null; runnerObject = null;
            if (callbackObject != null) Destroy(callbackObject);
            callbackObject = null;
            State = LobbyState.Idle; Message = ""; rooms = new List<RoomListing>();
            if (r != null)
            {
                try { await r.Shutdown(); } catch (System.Exception) { /* the runner is gone either way */ }
            }
            if (go != null) Destroy(go);
        }

        void Teardown()
        {
            if (runnerObject != null) Destroy(runnerObject);
            if (callbackObject != null) Destroy(callbackObject);
            runner = null; runnerObject = null; callbackObject = null;
        }
    }
}
