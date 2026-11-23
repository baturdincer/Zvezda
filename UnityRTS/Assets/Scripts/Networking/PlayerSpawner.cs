using System.Collections.Generic;
using Fusion;
using Zvezda.Lobby;

namespace Zvezda
{
    /// <summary>
    /// Lives on the NetworkRunner object. On the host it creates the match, and for every player that joins: a PlayerAgent (with
    /// that player as input authority). Starting forces are placed when the match begins (WorldSpawner.SpawnStartingForces).
    /// A player who leaves frees their slot, so the next one to join takes it.
    /// </summary>
    public class PlayerSpawner : SimulationBehaviour, IPlayerJoined, IPlayerLeft
    {
        readonly Dictionary<PlayerRef, int> indexByPlayer = new Dictionary<PlayerRef, int>();
        bool matchSpawned;

        bool HasAuthority()
        {
            var net = ZvezdaNetwork.Instance;
            return Runner.IsServer || (net != null && net.IsSingle);
        }

        public void PlayerJoined(PlayerRef player)
        {
            var net = ZvezdaNetwork.Instance;
            if (!HasAuthority() || indexByPlayer.ContainsKey(player)) return;
            if (!matchSpawned) { matchSpawned = true; WorldSpawner.SpawnMatch(Runner); }
            var used = new bool[GameLimits.MaxPlayers];
            foreach (int i in indexByPlayer.Values) used[i] = true;
            foreach (var p in World.Players) if (p != null && p.IsSpawned && p.PlayerIndex >= 0 && p.PlayerIndex < used.Length) used[p.PlayerIndex] = true;   // e.g. the computer's slot
            int index = RoomRules.FirstFreeSlot(used);
            if (index < 0 || index >= MatchState.PlayersNeeded) return;       // the room is full
            indexByPlayer[player] = index;
            var agent = WorldSpawner.SpawnPlayer(Runner, player, index);
            // Someone joining a match that is already running gets their starting forces at once.
            if (World.IsPlaying) WorldSpawner.SpawnStartingForces(Runner, agent);
            // Single player: the computer opponent takes the second slot (it has no PlayerRef, so it never appears here as a joiner).
            if (net != null && net.IsSingle && indexByPlayer.Count == 1) WorldSpawner.SpawnBot(Runner, 1, net.SingleBotFaction);
        }

        public void PlayerLeft(PlayerRef player)
        {
            if (!HasAuthority() || !indexByPlayer.TryGetValue(player, out int index)) return;
            indexByPlayer.Remove(player);
            if (World.IsPlaying)
            {
                // Mid-match: the others play on; the last player standing wins. The leaver's player object stays (as a defeated player).
                World.Match.OnPlayerLeft(index);
                return;
            }
            // Before the match: the leaver's player object goes away and their slot is free again.
            var agent = World.Player(index);
            if (agent != null && agent.IsSpawned) Runner.Despawn(agent.Object);
        }
    }
}
