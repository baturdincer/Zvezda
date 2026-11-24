using System.Collections.Generic;
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// The "explore the whole map" order for scouts. It runs on the player's own machine and uses only what that player's fog of war knows: while a scout is
    /// standing idle it is sent (with an ordinary Move command, validated by the host like any click) to the nearest spot of a coarse grid that is still
    /// unexplored, and so on until the map is uncovered. Any other order given to the scout (move, stop, attack ...) ends the exploring for it.
    /// </summary>
    public static class AutoExplore
    {
        const float Step = 16f, Edge = 6f;
        static readonly Dictionary<int, float> exploring = new Dictionary<int, float>();      // scout id -> time of its last order
        static readonly Dictionary<long, int> attempts = new Dictionary<long, int>();         // spot -> times a scout was sent there
        static readonly Dictionary<int, long> target = new Dictionary<int, long>();           // scout id -> the spot it is heading for

        public static bool IsExploring(int id) => exploring.ContainsKey(id);

        public static void Start(IEnumerable<int> ids)
        {
            foreach (int id in ids) { exploring[id] = -10f; target.Remove(id); }
        }

        public static void Cancel(IEnumerable<int> ids)
        {
            if (ids == null) return;
            foreach (int id in ids) { exploring.Remove(id); target.Remove(id); }
        }

        public static void Clear() { exploring.Clear(); attempts.Clear(); target.Clear(); }

        static long Key(int ix, int iz) => ((long)ix << 20) ^ (uint)iz;

        public static void Tick()
        {
            var local = PlayerAgent.Local; var fog = FogOfWar.Instance;
            if (exploring.Count == 0 || local == null || fog == null || !World.IsPlaying) return;
            var gone = new List<int>();
            foreach (var kv in new List<KeyValuePair<int, float>>(exploring))
            {
                var u = World.Get(kv.Key) as UnitEntity;
                if (u == null || !u.IsMine) { gone.Add(kv.Key); continue; }
                if (u.UnitState != UnitState.Idle || Time.time - kv.Value < 1.5f) continue;
                if (target.TryGetValue(u.EntityId, out long last)) attempts[last] = attempts.TryGetValue(last, out int n) ? n + 1 : 1;     // it arrived (or could not get there)
                if (!Pick(u, fog, out Vector3 spot, out long key)) { gone.Add(kv.Key); GameEvents.Toast("The map is explored."); continue; }
                target[u.EntityId] = key;
                exploring[u.EntityId] = Time.time;
                local.Send(new GameCommand { Kind = CommandKind.Move, X = spot.x, Z = spot.z, Ids = new[] { u.EntityId } });
            }
            Cancel(gone);
        }

        static bool Pick(UnitEntity u, FogOfWar fog, out Vector3 spot, out long key)
        {
            float half = GameDatabase.HalfMap - Edge;
            int cells = Mathf.FloorToInt(half * 2f / Step);
            float best = float.MaxValue; spot = Vector3.zero; key = 0; bool found = false;
            for (int ix = 0; ix <= cells; ix++)
                for (int iz = 0; iz <= cells; iz++)
                {
                    long k = Key(ix, iz);
                    if (attempts.TryGetValue(k, out int tries) && tries >= 2) continue;
                    var p = new Vector3(-half + ix * Step, 0f, -half + iz * Step);
                    if (fog.IsExplored(p)) continue;
                    bool taken = false;
                    foreach (var t in target) if (t.Key != u.EntityId && t.Value == k) { taken = true; break; }
                    if (taken) continue;
                    float d = World.FlatDistance(u.transform.position, p);
                    if (d < best) { best = d; spot = GridMap.NearestFree(p); key = k; found = true; }
                }
            return found;
        }
    }
}
