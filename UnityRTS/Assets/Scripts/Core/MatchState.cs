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
        /// <summary>The map of the match: a preset (index in map.json) and a seed; every client generates the same map from them.</summary>
        [Networked] public int MapPreset { get; set; }
        [Networked] public int MapSeed { get; set; }
        [Networked] public int MapPlayers { get; set; }

        public bool IsSpawned { get; private set; }

        /// <summary>A match starts when every spawn point of the map is taken (2 on the current map).</summary>
        public static int PlayersNeeded => Mathf.Clamp(GameDatabase.Map.spawns.Length, 2, GameLimits.MaxPlayers);

        public override void Spawned()
        {
            IsSpawned = true;
            World.Match = this;
            // a client builds the map the host chose (the host already did, in WorldSpawner.SpawnMatch); no-op when it is the same one
            if (MapSeed > 0) MapRuntime.Use(MapPreset, MapSeed, Mathf.Max(2, MapPlayers));
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            IsSpawned = false;
            MissionSystem.End();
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

            // The host presses START (every player must be ready); against the computer the match starts by itself.
            var net = ZvezdaNetwork.Instance;
            bool automatic = net != null && net.IsSingle;
            if (Phase == PhaseWaiting && (automatic || startRequested) && EveryoneReady()) StartMatch();
            if (Phase != PhasePlaying) return;

            GameTime += Runner.DeltaTime;
            MissionSystem.Tick(GameTime, Runner.DeltaTime);
            RecomputePopulation();
        }

        /// <summary>Host only: lets the host start alone for testing.</summary>
        /// <summary>Host: the match starts when every spawn point is taken and every player has chosen a bloc and pressed ready.</summary>
        bool startRequested;

        /// <summary>Host: true when enough players are present and all have pressed ready (the START button is enabled).</summary>
        public bool CanStartNow => HasStateAuthority && Phase == PhaseWaiting && EveryoneReady();

        /// <summary>Host: the START button. Takes effect at once if everyone is ready.</summary>
        public void HostStart() { if (HasStateAuthority && Phase == PhaseWaiting) startRequested = true; }

        bool EveryoneReady()
        {
            var present = new bool[GameLimits.MaxPlayers];
            var ready = new bool[GameLimits.MaxPlayers];
            foreach (var p in World.Players)
            {
                if (p == null || !p.IsSpawned || p.PlayerIndex < 0 || p.PlayerIndex >= present.Length) continue;
                present[p.PlayerIndex] = true; ready[p.PlayerIndex] = p.Ready != 0;
            }
            return FactionRules.CanStart(present, ready, PlayersNeeded);
        }

        /// <summary>Host: places every player's starting forces (from the bloc they chose) and begins the match.</summary>
        void StartMatch()
        {
            if (!HasStateAuthority || Phase != PhaseWaiting) return;
            var net_ = ZvezdaNetwork.Instance;
            foreach (var p in World.Players)
                if (p != null && p.IsSpawned) WorldSpawner.SpawnStartingForces(Runner, p);
            Phase = PhasePlaying;
            MissionSystem.Begin();                                      // the players and their blocs are known now
            if (net_ != null) net_.MarkRoomInGame();               // the room list shows it as "in game" from now on
        }

        /// <summary>The host's "start alone" test button: begins with whoever is present, ready or not.</summary>
        public void ForceStart() => StartMatch();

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
        public void OnHeadquartersDestroyed(int ownerIndex) => Eliminate(ownerIndex);

        /// <summary>A player left the match (disconnected): the others play on, or the last one standing wins.</summary>
        public void OnPlayerLeft(int ownerIndex) => Eliminate(ownerIndex);

        /// <summary>A player gave up: they are defeated; the others play on or the last one standing wins.</summary>
        public void OnSurrender(int ownerIndex) => Eliminate(ownerIndex);

        void Eliminate(int ownerIndex)
        {
            if (!HasStateAuthority || Phase != PhasePlaying) return;
            var loser = World.Player(ownerIndex);
            if (loser != null) loser.Defeated = 1;
            var defeated = new bool[GameLimits.MaxPlayers];
            var present = new bool[GameLimits.MaxPlayers];
            foreach (var p in World.Players)
            {
                if (p == null || !p.IsSpawned || p.PlayerIndex < 0 || p.PlayerIndex >= defeated.Length) continue;
                present[p.PlayerIndex] = true;
                defeated[p.PlayerIndex] = p.Defeated != 0 || p.PlayerIndex == ownerIndex;
            }
            for (int i = 0; i < defeated.Length; i++) defeated[i] |= !present[i];     // an empty slot is not a player
            int winner = MatchRules.Winner(defeated);
            if (winner != MatchRules.Undecided) EndMatch(winner);
        }

        public void EndMatch(int winner)
        {
            if (!HasStateAuthority || Phase == PhaseEnded) return;
            WinnerIndex = winner;
            Phase = PhaseEnded;
        }
    }
}
