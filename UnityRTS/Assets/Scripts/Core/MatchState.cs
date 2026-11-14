using Fusion;
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// Replicated match state. The host (state authority) advances the clock, removes dead entities,
    /// recomputes population and decides the winner.
    /// </summary>
    public class MatchState : NetworkBehaviour
    {
        public const int PhaseWaiting = 0, PhasePlaying = 1, PhaseEnded = 2;

        [Networked] public int Phase { get; set; }
        [Networked] public int WinnerIndex { get; set; }
        [Networked] public float GameTime { get; set; }

        public bool IsSpawned { get; private set; }

        public override void Spawned()
        {
            IsSpawned = true;
            World.Match = this;
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            IsSpawned = false;
            if (World.Match == this) World.Match = null;
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority) return;

            // Deferred despawn: nothing is removed while other objects are still iterating the world.
            if (World.DeathQueue.Count > 0)
            {
                var dead = World.DeathQueue.ToArray();
                World.DeathQueue.Clear();
                foreach (var e in dead) if (e != null && e.IsSpawned) Runner.Despawn(e.Object);
            }

            if (Phase == PhaseWaiting && World.Players.Count >= 2) Phase = PhasePlaying;
            if (Phase != PhasePlaying) return;

            GameTime += Runner.DeltaTime;
            RecomputePopulation();
        }

        /// <summary>Host only: lets the host start alone for testing.</summary>
        public void ForceStart()
        {
            if (HasStateAuthority && Phase == PhaseWaiting) Phase = PhasePlaying;
        }

        void RecomputePopulation()
        {
            int max = GameDatabase.Map.maxPopulation;
            foreach (var p in World.Players)
            {
                if (p == null || !p.IsSpawned) continue;
                int pop = 0, cap = 0;
                foreach (var u in World.Units) if (u.Alive && u.OwnerIndex == p.PlayerIndex) pop += u.Def.population;
                foreach (var b in World.Buildings)
                {
                    if (!b.Alive || b.OwnerIndex != p.PlayerIndex) continue;
                    if (b.Completed) cap += b.Def.populationProvided;
                    for (int i = 0; i < b.QueueCount; i++) pop += GameDatabase.UnitAt(b.QueueAt(i)).population;
                }
                p.Pop = pop;
                p.PopCap = Mathf.Min(cap, max);
            }
        }

        /// <summary>Host only: win condition - a player whose Comrades' Assembly is destroyed loses.</summary>
        public void OnAssemblyDestroyed(int ownerIndex)
        {
            if (!HasStateAuthority || Phase != PhasePlaying) return;
            var loser = World.Player(ownerIndex);
            if (loser != null) loser.Defeated = 1;
            foreach (var p in World.Players)
                if (p != null && p.IsSpawned && p.PlayerIndex != ownerIndex) { EndMatch(p.PlayerIndex); return; }
            EndMatch(-1);
        }

        public void EndMatch(int winner)
        {
            if (!HasStateAuthority || Phase == PhaseEnded) return;
            WinnerIndex = winner;
            Phase = PhaseEnded;
        }
    }
}
