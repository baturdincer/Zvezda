using System.Collections.Generic;

namespace Zvezda.Bot
{
    /// <summary>
    /// What the bot has seen and remembers. Fair play: nothing enters here except through IWorldView (what its own units can see
    /// right now). A building or deposit it saw earlier stays remembered, like a player who remembers where he saw it; it is
    /// forgotten when the bot looks at the spot again and it is gone. Units are not remembered - they move.
    /// </summary>
    public sealed class BotMemory
    {
        public sealed class Seen { public int Id, Type; public float X, Z, At; }

        public readonly Dictionary<int, Seen> EnemyBuildings = new Dictionary<int, Seen>();
        public readonly Dictionary<int, BotNode> Nodes = new Dictionary<int, BotNode>();
        public readonly HashSet<int> VisitedZones = new HashSet<int>();
        /// <summary>Villages and colonies seen at some time, with the owner as last seen (a player remembers them too).</summary>
        public readonly Dictionary<int, BotNeutral> Neutrals = new Dictionary<int, BotNeutral>();
        /// <summary>The village the bot is on its way to (0 = none) and when it last gave the order (it is not repeated every round).</summary>
        public int VillageTarget; public float VillageOrderAt = -1000f;
        /// <summary>Armour class of the most numerous enemy units seen lately, with the time it was seen.</summary>
        public string RecentEnemyClass; public float RecentEnemyClassAt = -1000f;
        /// <summary>Currency (a resource nobody gathers) that the next building step needs; units and research leave it alone, so the
        /// Stock Exchange that would earn more of it can be built even though every Western unit costs a little.</summary>
        public ResourceSet ReservedTrade;
        /// <summary>When each good was last sold at the market (it sells a little at a time, not everything at once) and when a caravan was last sent.</summary>
        public readonly Dictionary<int, float> LastSale = new Dictionary<int, float>();
        public float CaravanOrderAt = -1000f;

        readonly List<int> scratch = new List<int>();

        public void Update(IWorldView v)
        {
            // enemy buildings: refresh the visible ones, drop remembered ones that are visibly gone
            scratch.Clear();
            foreach (var b in v.VisibleEnemyBuildings)
            {
                if (!EnemyBuildings.TryGetValue(b.Id, out var s)) EnemyBuildings[b.Id] = s = new Seen { Id = b.Id };
                s.Type = b.Type; s.X = b.X; s.Z = b.Z; s.At = v.Time;
            }
            foreach (var kv in EnemyBuildings)
                if (kv.Value.At < v.Time && v.IsVisible(kv.Value.X, kv.Value.Z)) scratch.Add(kv.Key);   // we can see the place and it is not in the list
            foreach (int id in scratch) EnemyBuildings.Remove(id);

            // villages and colonies: refresh the visible ones (their owner may have changed), remember all
            foreach (var n in v.VisibleNeutrals) Neutrals[n.Id] = new BotNeutral { Id = n.Id, Kind = n.Kind, X = n.X, Z = n.Z, Owner = n.Owner, ColonyKind = n.ColonyKind, Room = n.Room };

            // deposits
            scratch.Clear();
            foreach (var n in v.VisibleNodes) Nodes[n.Id] = new BotNode { Id = n.Id, Resource = n.Resource, X = n.X, Z = n.Z, Amount = n.Amount };
            foreach (var kv in Nodes)
            {
                bool listed = false;
                foreach (var n in v.VisibleNodes) if (n.Id == kv.Key) { listed = true; break; }
                if (!listed && v.IsVisible(kv.Value.X, kv.Value.Z)) scratch.Add(kv.Key);
            }
            foreach (int id in scratch) Nodes.Remove(id);

            // zones whose centre we have looked at
            var zones = v.Catalog.Map.zones;
            for (int i = 0; i < zones.Length; i++)
                if (!VisitedZones.Contains(i) && v.IsVisible(zones[i].centerX, zones[i].centerZ)) VisitedZones.Add(i);

            // composition of the visible enemy army
            if (v.VisibleEnemyUnits.Count > 0)
            {
                var counts = new Dictionary<string, int>();
                foreach (var u in v.VisibleEnemyUnits)
                {
                    var def = v.Catalog.UnitAt(u.Type);
                    if (def == null || def.IsWorker || def.IsCaravan) continue;
                    counts.TryGetValue(def.armorClass, out int n); counts[def.armorClass] = n + 1;
                }
                string best = null; int bestN = 0;
                foreach (var kv in counts) if (kv.Value > bestN || (kv.Value == bestN && best != null && string.CompareOrdinal(kv.Key, best) < 0)) { best = kv.Key; bestN = kv.Value; }
                if (best != null) { RecentEnemyClass = best; RecentEnemyClassAt = v.Time; }
            }
        }
    }
}
