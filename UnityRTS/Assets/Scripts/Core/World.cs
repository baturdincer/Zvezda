using System.Collections.Generic;
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// Registry of every replicated entity on this peer. Filled from Spawned()/Despawned(), so it
    /// looks the same on the host and on clients (Host Mode replicates all objects).
    /// </summary>
    public static class World
    {
        public static readonly List<UnitEntity> Units = new List<UnitEntity>();
        public static readonly List<BuildingEntity> Buildings = new List<BuildingEntity>();
        public static readonly List<ResourceNode> Nodes = new List<ResourceNode>();
        public static readonly List<Village> Villages = new List<Village>();
        public static readonly List<TradeColony> Colonies = new List<TradeColony>();
        public static readonly List<PlayerAgent> Players = new List<PlayerAgent>();
        public static readonly Dictionary<int, Entity> ById = new Dictionary<int, Entity>();
        public static MatchState Match;
        /// <summary>The replicated market (prices, quotas); null until the host has spawned it.</summary>
        public static MarketState Market;
        /// <summary>Host only: what each player did this match (for the bot arena's CSV); created when the match starts.</summary>
        public static MatchStats Stats;

        /// <summary>Host only: entities that died this tick; despawned by MatchState next tick.</summary>
        public static readonly List<Entity> DeathQueue = new List<Entity>();
        /// <summary>Host only: id counter for new entities.</summary>
        public static int NextEntityId = 1;

        public static void Register(Entity e)
        {
            ById[e.EntityId] = e;
            if (e is UnitEntity u) Units.Add(u);
            else if (e is BuildingEntity b) { Buildings.Add(b); GridMap.MarkDirty(); }
            else if (e is ResourceNode n) { Nodes.Add(n); GridMap.MarkDirty(); }
            else if (e is Village v) { Villages.Add(v); GridMap.MarkDirty(); }
            else if (e is TradeColony c) { Colonies.Add(c); GridMap.MarkDirty(); }
        }

        public static void Unregister(Entity e, int entityId)
        {
            if (ById.TryGetValue(entityId, out var cur) && cur == e) ById.Remove(entityId);
            if (e is UnitEntity u) Units.Remove(u);
            else if (e is BuildingEntity b) { Buildings.Remove(b); GridMap.MarkDirty(); }
            else if (e is ResourceNode n) { Nodes.Remove(n); GridMap.MarkDirty(); }
            else if (e is Village v) { Villages.Remove(v); GridMap.MarkDirty(); }
            else if (e is TradeColony c) { Colonies.Remove(c); GridMap.MarkDirty(); }
        }

        public static Entity Get(int id)
        {
            return ById.TryGetValue(id, out var e) && e != null && e.Alive ? e : null;
        }

        public static PlayerAgent Player(int index)
        {
            foreach (var p in Players) if (p != null && p.IsSpawned && p.PlayerIndex == index) return p;
            return null;
        }

        public static bool IsPlaying => Match != null && Match.IsSpawned && Match.Phase == MatchState.PhasePlaying;

        public static void Clear()
        {
            Units.Clear(); Buildings.Clear(); Nodes.Clear(); Villages.Clear(); Colonies.Clear(); Players.Clear(); ById.Clear(); DeathQueue.Clear();
            Match = null; Market = null; Stats = null; NextEntityId = 1; PlayerAgent.Local = null;
            GridMap.MarkDirty();
        }

        public static float FlatDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// Authoritative vision test used by the host when validating commands: can `playerIndex`
        /// currently see `position` with at least one of their own units or finished buildings?
        /// </summary>
        public static bool IsVisibleTo(int playerIndex, Vector3 position)
        {
            foreach (var u in Units)
                if (u.Alive && u.OwnerIndex == playerIndex && FlatDistance(u.transform.position, position) <= u.Sight) return true;
            foreach (var b in Buildings)
                if (b.Alive && b.OwnerIndex == playerIndex && FlatDistance(b.transform.position, position) <= b.Sight) return true;
            return false;
        }
    }
}
