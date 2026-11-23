using System.Collections.Generic;
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// Estimated income per minute of a player, from what is on the map right now: each gathering worker's trip to the nearest
    /// drop-off (a depot beside the deposit shortens it) and what the player's farms and tax office produce with the workers they
    /// have. The arithmetic is EconomyMath (Sim, tested). Used by the top bar's tooltips and by the AI snapshot, so the player and
    /// the commander see the same numbers. Recomputed about twice a second.
    /// </summary>
    public static class IncomeEstimator
    {
        static float[] cache;
        static int cachedPlayer = -1;
        static float cachedAt = -10f;

        public static float[] For(PlayerAgent p)
        {
            if (p == null) return new float[GameDatabase.ResourceCount];
            if (cache != null && cachedPlayer == p.PlayerIndex && Time.unscaledTime - cachedAt < 0.5f) return cache;
            cache = Compute(p); cachedPlayer = p.PlayerIndex; cachedAt = Time.unscaledTime;
            return cache;
        }

        static float[] Compute(PlayerAgent p)
        {
            var catalog = GameDatabase.Catalog;
            var dropOffs = new List<(float x, float z)>();
            var producers = new List<ProducerState>();
            foreach (var b in World.Buildings)
            {
                if (!b.Alive || b.OwnerIndex != p.PlayerIndex || !b.Completed) continue;
                if (b.Def.isDropOff) dropOffs.Add((b.transform.position.x, b.transform.position.z));
                if (b.Def.Produces) producers.Add(new ProducerState { BuildingType = b.TypeIndex, Workers = b.Workers });
            }
            var routes = new List<WorkerRoute>();
            foreach (var u in World.Units)
            {
                if (!u.Alive || u.OwnerIndex != p.PlayerIndex || !u.Def.IsWorker) continue;
                int r = u.AssignedResource;
                if (r < 0 || r >= catalog.ResourceCount || !catalog.Resources[r].IsGathered) continue;
                ResourceNode node = null; float best = float.MaxValue;
                foreach (var n in World.Nodes)
                {
                    if (!n.Alive || n.Resource != r) continue;
                    float d = World.FlatDistance(u.transform.position, n.transform.position);
                    if (d < best) { best = d; node = n; }
                }
                if (node == null) continue;
                routes.Add(new WorkerRoute
                {
                    Resource = r, Speed = u.Def.speed, HarvestSpeedMultiplier = GameRules.GatherMultiplier(p, u.Def),
                    Distance = EconomyMath.NearestDistance(node.transform.position.x, node.transform.position.z, dropOffs)
                });
            }
            return EconomyMath.IncomePerMinute(catalog, routes, producers);
        }
    }
}
