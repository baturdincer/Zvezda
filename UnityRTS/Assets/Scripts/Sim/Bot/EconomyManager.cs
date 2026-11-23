using System.Collections.Generic;

namespace Zvezda.Bot
{
    /// <summary>Puts idle workers to work: on the resource that is furthest below its worker target and, among those, the one with the least stock.</summary>
    public static class EconomyManager
    {
        public static void Run(BotContext c)
        {
            var idle = new List<BotUnit>();
            var gatherers = new int[c.C.ResourceCount];
            foreach (var w in c.Workers)
            {
                if (w.Resource >= 0 && w.Resource < gatherers.Length) gatherers[w.Resource]++;
                else if (w.State == (int)UnitState.Idle && !c.Claimed.Contains(w.Id)) idle.Add(w);
            }
            if (idle.Count == 0) return;
            idle.Sort((a, b) => a.Id.CompareTo(b.Id));

            var groups = new Dictionary<int, List<int>>();
            foreach (var w in idle)
            {
                int r = ChooseResource(c, gatherers);
                if (r < 0) break;                                            // no known deposit of anything yet
                gatherers[r]++;
                if (!groups.TryGetValue(r, out var list)) groups[r] = list = new List<int>();
                list.Add(w.Id);
            }
            var order = new List<int>(groups.Keys); order.Sort();
            foreach (int r in order)
            {
                var node = NearestNode(c, r);
                if (node == null) continue;
                if (!c.EmitGroup(new GameCommand { Kind = CommandKind.Gather, A = node.Id }, groups[r])) return;
            }
        }

        static int Target(BotContext c, int resource)
        {
            if (c.P.workerTargets == null) return c.P.workerCap / System.Math.Max(1, c.C.ResourceCount);
            foreach (var t in c.P.workerTargets) if (c.C.ResourceIndex(t.resource) == resource) return t.workers;
            return 0;
        }

        static int ChooseResource(BotContext c, int[] gatherers)
        {
            int best = -1;
            for (int pass = 0; pass < 2 && best < 0; pass++)               // pass 0: only resources below target; pass 1: any resource
            {
                for (int r = 0; r < gatherers.Length; r++)
                {
                    if (NearestNode(c, r) == null) continue;
                    int deficit = Target(c, r) - gatherers[r];
                    if (pass == 0 && deficit <= 0) continue;
                    if (best < 0) { best = r; continue; }
                    int bestDeficit = Target(c, best) - gatherers[best];
                    // least stock first; the bigger deficit breaks a tie
                    int cmp = c.Budget.stock[r].CompareTo(c.Budget.stock[best]);
                    if (cmp < 0 || (cmp == 0 && deficit > bestDeficit)) best = r;
                }
            }
            return best;
        }

        public static BotNode NearestNode(BotContext c, int resource)
        {
            BotNode best = null; float bestD = float.MaxValue;
            foreach (var n in c.Memory.Nodes.Values)
            {
                if (n.Resource != resource) continue;
                float d = BotMath.Dist(n.X, n.Z, c.HomeX, c.HomeZ);
                if (d < bestD || (d == bestD && best != null && n.Id < best.Id)) { bestD = d; best = n; }
            }
            return best;
        }
    }
}
