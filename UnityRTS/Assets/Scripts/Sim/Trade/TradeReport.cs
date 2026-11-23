using System.Collections.Generic;

namespace Zvezda
{
    /// <summary>One trade colony of the world as the snapshot builder sees it, with whether the player has found it.</summary>
    public sealed class ColonySighting
    {
        public int KindIndex;
        public string Zone;
        public bool Explored;          // the ground under it is explored by this player
        public bool ZoneExplored;      // and its zone is one of the player's explored zones (the gateway refuses a colony in an unexplored zone)
        public int Distance;           // road length from the player's depot
        public float[] Room;           // room left per demand slot
    }

    public sealed class ColonyLine
    {
        public string Kind, Zone;
        public int Distance;
        public readonly List<(string resource, float price, int roomPct)> Buys = new List<(string, float, int)>();
    }

    /// <summary>
    /// What the AI may be told about trade colonies (pure, so the fog rule is tested): ONLY colonies the player has found; never a position, never one in the
    /// fog, never a player. The kind, the zone, the road length and what it buys are all a player who has been there knows.
    /// </summary>
    public static class TradeReport
    {
        public static List<ColonyLine> Colonies(TradeBook book, IEnumerable<ColonySighting> world)
        {
            var lines = new List<ColonyLine>();
            foreach (var c in world)
            {
                if (!c.Explored || !c.ZoneExplored) continue;               // the rule: not found, not mentioned
                var kind = book.Kind(c.KindIndex);
                if (kind == null) continue;
                var line = new ColonyLine { Kind = kind.id, Zone = c.Zone, Distance = c.Distance };
                for (int i = 0; i < kind.demand.Length; i++)
                {
                    var d = kind.demand[i];
                    float price = (float)System.Math.Round(book.Tradable(d.tradable).basePrice * d.mul * 100f) / 100f;
                    float room = c.Room != null && i < c.Room.Length ? c.Room[i] : kind.stockCap;
                    line.Buys.Add((book.Tradable(d.tradable).id, price, (int)System.Math.Max(0, System.Math.Min(100, System.Math.Round(room / kind.stockCap * 100f)))));
                }
                lines.Add(line);
            }
            return lines;
        }
    }
}
