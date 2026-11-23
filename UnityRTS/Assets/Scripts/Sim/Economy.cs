using System;
using System.Collections.Generic;

namespace Zvezda
{
    /// <summary>One worker's trip: which resource, how far the deposit is from the nearest drop-off, how fast the unit walks.</summary>
    public struct WorkerRoute
    {
        public int Resource;
        public float Distance, Speed, HarvestSpeedMultiplier;
    }

    /// <summary>A building that produces by itself and how many workers it has.</summary>
    public struct ProducerState
    {
        public int BuildingType, Workers;
    }

    /// <summary>
    /// The arithmetic of income, shared by the host's production tick, the interface's income tooltip and the AI's economy
    /// report - so what the player is told is what the game does. Pure and tested in tools/simtests.
    /// </summary>
    public static class EconomyMath
    {
        /// <summary>How long one trip takes: the harvest, then a walk to the drop-off and back.</summary>
        public static float TripSeconds(float gatherTime, float distance, float speed, float harvestSpeedMultiplier = 1f)
            => gatherTime / Math.Max(0.1f, harvestSpeedMultiplier) + 2f * Math.Max(0f, distance) / Math.Max(0.1f, speed);

        /// <summary>Resource units per minute one worker brings in on a route. A depot beside the deposit shortens `distance` and so raises this.</summary>
        public static float GatherPerMinute(float gatherAmount, float gatherTime, float distance, float speed, float harvestSpeedMultiplier = 1f)
            => 60f * gatherAmount / TripSeconds(gatherTime, distance, speed, harvestSpeedMultiplier);

        /// <summary>Units per second a building makes of one resource with this many workers on it.</summary>
        public static float ProductionPerSecond(ResourceProduction p, int workers)
            => p.perSecond + p.perWorker * Math.Max(0, Math.Min(workers, p.maxWorkers));

        /// <summary>Income per minute for every resource, from the workers on routes and the producing buildings. Index = resource index.</summary>
        public static float[] IncomePerMinute(GameCatalog catalog, IEnumerable<WorkerRoute> routes, IEnumerable<ProducerState> producers)
        {
            var income = new float[catalog.ResourceCount];
            foreach (var r in routes)
                if (r.Resource >= 0 && r.Resource < income.Length)
                    income[r.Resource] += GatherPerMinute(catalog.Map.gatherAmount, catalog.Map.gatherTime, r.Distance, r.Speed, r.HarvestSpeedMultiplier <= 0f ? 1f : r.HarvestSpeedMultiplier);
            foreach (var p in producers)
            {
                var def = catalog.BuildingAt(p.BuildingType);
                if (def == null || def.produces == null) continue;
                foreach (var prod in def.produces)
                {
                    int i = catalog.ResourceIndex(prod.resource);
                    if (i >= 0) income[i] += 60f * ProductionPerSecond(prod, p.Workers);
                }
            }
            return income;
        }

        public static float NearestDistance(float x, float z, IReadOnlyList<(float x, float z)> dropOffs)
        {
            float best = float.MaxValue;
            foreach (var d in dropOffs)
            {
                float dx = d.x - x, dz = d.z - z, dist = (float)Math.Sqrt(dx * dx + dz * dz);
                if (dist < best) best = dist;
            }
            return best == float.MaxValue ? 0f : best;
        }
    }

    /// <summary>
    /// Turns a continuous rate into whole units: the host adds production to a player's stock once a tick, and a farm that makes
    /// 0.4 per second must not lose the fraction every tick. Remembers the remainder.
    /// </summary>
    public sealed class ProductionAccumulator
    {
        double carry;

        public int Add(float ratePerSecond, float deltaSeconds)
        {
            carry += (double)ratePerSecond * deltaSeconds;
            int whole = (int)Math.Floor(carry + 1e-6);          // 1.4f is really 1.39999998: a whole unit that is exactly due must not wait a tick
            carry = Math.Max(0.0, carry - whole);
            return whole;
        }
    }
}
