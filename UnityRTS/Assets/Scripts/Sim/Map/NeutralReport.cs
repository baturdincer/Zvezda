using System;
using System.Collections.Generic;

namespace Zvezda
{
    /// <summary>One neutral settlement (a village or a trade colony) as the viewing player's client knows it.</summary>
    public struct NeutralSighting
    {
        public string Kind, Zone;     // "village" / "trade_colony"; the zone it stands in
        public int Owner;             // -1 = neutral; the true owner
        public bool Explored;         // the viewer has seen the place at some time
        public bool Visible;          // the viewer sees it right now
        public bool Mine;             // the viewer owns it
    }

    /// <summary>One line of what the AI is told about neutral settlements: how many of a kind in a zone, in what hands (as far as the viewer can know).</summary>
    public sealed class NeutralLine
    {
        public string Kind, Zone, Owner;
        public int Count;
    }

    /// <summary>
    /// The filter between the true list of neutral settlements and what leaves Unity for the AI. Phase 9's security rule, in pure code so it is tested:
    /// a settlement the player has never seen is not mentioned at all (not even its zone); one that was seen is known by kind and zone from then on;
    /// who holds it is only told while it is in sight ("unknown" otherwise, so a change of hands out of sight does not leak); an enemy owner is only
    /// ever "enemy" (never which player or bloc); no coordinates exist in the output.
    /// </summary>
    public static class NeutralReport
    {
        public const string OwnerNeutral = "neutral", OwnerYours = "yours", OwnerEnemy = "enemy", OwnerUnknown = "unknown";

        public static string OwnerLabel(NeutralSighting s)
        {
            if (s.Mine) return OwnerYours;
            if (!s.Visible) return OwnerUnknown;
            return s.Owner < 0 ? OwnerNeutral : OwnerEnemy;
        }

        public static List<NeutralLine> Build(IEnumerable<NeutralSighting> all)
        {
            var lines = new List<NeutralLine>();
            foreach (var s in all)
            {
                if (!s.Explored && !s.Visible && !s.Mine) continue;                 // never seen: not a word about it
                string owner = OwnerLabel(s);
                NeutralLine line = null;
                foreach (var l in lines) if (l.Kind == s.Kind && l.Zone == s.Zone && l.Owner == owner) { line = l; break; }
                if (line == null) lines.Add(line = new NeutralLine { Kind = s.Kind, Zone = s.Zone, Owner = owner });
                line.Count++;
            }
            lines.Sort((a, b) =>
            {
                int c = string.CompareOrdinal(a.Kind, b.Kind);
                if (c != 0) return c;
                c = string.CompareOrdinal(a.Zone, b.Zone);
                return c != 0 ? c : string.CompareOrdinal(a.Owner, b.Owner);
            });
            return lines;
        }
    }
}
