using System.Collections.Generic;

namespace Zvezda.Bot
{
    /// <summary>
    /// Puts idle workers to work: on the resource that is furthest below its worker target and, among those, the one with the least
    /// stock. A gathered resource (steel, coal, oil, rare metals) is worked at the nearest known deposit; a produced one (grain) in a
    /// finished building that makes it and still has a free worker slot (a farm). Nothing here names a resource: the kind comes from
    /// the data (resources.json "collect", buildings.json "produces").
    /// </summary>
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

            var siteLoad = new Dictionary<int, int>();                    // workers sent to each producing building this round
            var groups = new Dictionary<int, List<int>>();                // target entity id -> workers: a deposit or a building
            var order = new List<int>();
            foreach (var w in idle)
            {
                int r = ChooseResource(c, gatherers, siteLoad);
                if (r < 0) break;                                         // nothing to work on yet
                int target = TargetFor(c, r, w, siteLoad);
                if (target == 0) break;
                gatherers[r]++;
                if (!groups.TryGetValue(target, out var list)) { groups[target] = list = new List<int>(); order.Add(target); }
                list.Add(w.Id);
            }
            order.Sort();
            foreach (int target in order)
                if (!c.EmitGroup(new GameCommand { Kind = CommandKind.Gather, A = target }, groups[target])) return;
        }

        static int Target(BotContext c, int resource)
        {
            if (c.P.workerTargets == null) return c.P.workerCap / System.Math.Max(1, c.C.ResourceCount);
            foreach (var t in c.P.workerTargets) if (c.C.ResourceIndex(t.resource) == resource) return t.workers;
            return 0;
        }

        static bool HasPlace(BotContext c, int resource, Dictionary<int, int> siteLoad)
        {
            if (!c.C.IsWorkable(resource)) return false;
            return c.C.Resources[resource].IsProduced ? FreeSite(c, resource, siteLoad, c.HomeX, c.HomeZ) != null : NearestNode(c, resource) != null;
        }

        static int ChooseResource(BotContext c, int[] gatherers, Dictionary<int, int> siteLoad)
        {
            int best = -1;
            for (int pass = 0; pass < 2 && best < 0; pass++)               // pass 0: only resources below target; pass 1: any resource
            {
                for (int r = 0; r < gatherers.Length; r++)
                {
                    if (!HasPlace(c, r, siteLoad)) continue;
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

        /// <summary>The entity a worker is sent to: the nearest known deposit, or a building with a free slot.</summary>
        static int TargetFor(BotContext c, int resource, BotUnit worker, Dictionary<int, int> siteLoad)
        {
            if (c.C.Resources[resource].IsProduced)
            {
                var site = FreeSite(c, resource, siteLoad, worker.X, worker.Z);
                if (site == null) return 0;
                siteLoad.TryGetValue(site.Id, out int n); siteLoad[site.Id] = n + 1;
                return site.Id;
            }
            var node = NearestNode(c, resource);
            return node != null ? node.Id : 0;
        }

        /// <summary>A finished building that produces `resource` and has room for one more worker, the nearest to a point.</summary>
        public static BotBuilding FreeSite(BotContext c, int resource, Dictionary<int, int> siteLoad, float x, float z)
        {
            BotBuilding best = null; float bestD = float.MaxValue;
            foreach (var b in c.V.OwnBuildings)
            {
                if (!b.Completed) continue;
                var def = c.C.BuildingAt(b.Type);
                if (def == null || def.produces == null) continue;
                int slots = 0;
                foreach (var p in def.produces) if (c.C.ResourceIndex(p.resource) == resource) slots = System.Math.Max(slots, p.maxWorkers);
                siteLoad.TryGetValue(b.Id, out int planned);
                if (b.Workers + planned >= slots) continue;
                float d = BotMath.Dist(x, z, b.X, b.Z);
                if (d < bestD || (d == bestD && best != null && b.Id < best.Id)) { bestD = d; best = b; }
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
