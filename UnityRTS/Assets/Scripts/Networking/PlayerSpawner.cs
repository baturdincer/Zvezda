using System.Collections.Generic;
using Fusion;

namespace Zvezda
{
    /// <summary>
    /// Lives on the NetworkRunner object. On the host it creates the match, and for every player
    /// that joins: a PlayerAgent (with that player as input authority), an Assembly and workers.
    /// </summary>
    public class PlayerSpawner : SimulationBehaviour, IPlayerJoined, IPlayerLeft
    {
        readonly Dictionary<PlayerRef, int> indexByPlayer = new Dictionary<PlayerRef, int>();
        bool matchSpawned;

        public void PlayerJoined(PlayerRef player)
        {
            if (!Runner.IsServer || indexByPlayer.ContainsKey(player)) return;
            if (!matchSpawned) { matchSpawned = true; WorldSpawner.SpawnMatch(Runner); }
            int index = indexByPlayer.Count;
            indexByPlayer[player] = index;
            var agent = WorldSpawner.SpawnPlayer(Runner, player, index);
            // Someone joining a match that is already running gets their starting forces at once.
            if (World.IsPlaying) WorldSpawner.SpawnStartingForces(Runner, agent);
        }

        public void PlayerLeft(PlayerRef player)
        {
            if (!Runner.IsServer || !indexByPlayer.TryGetValue(player, out int index)) return;
            // The others play on; the last player standing wins a running match.
            if (World.IsPlaying) World.Match.OnPlayerLeft(index);
        }
    }
}
