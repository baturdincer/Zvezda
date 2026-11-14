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
            WorldSpawner.SpawnPlayer(Runner, player, index);
        }

        public void PlayerLeft(PlayerRef player)
        {
            if (!Runner.IsServer || !indexByPlayer.TryGetValue(player, out int index)) return;
            // The remaining player wins a running match.
            if (World.IsPlaying)
                foreach (var p in World.Players)
                    if (p != null && p.IsSpawned && p.PlayerIndex != index) { World.Match.EndMatch(p.PlayerIndex); break; }
        }
    }
}
