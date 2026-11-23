using System;
using System.Collections.Generic;

namespace Zvezda.Bot
{
    /// <summary>The state of one decision round: the view, the personality, what has been spent and ordered so far, and the action allowance.</summary>
    public sealed class BotContext
    {
        public IWorldView V;
        public BotPersonality P;
        public BotMemory Memory;
        public Random Rng;
        public Budget Budget;
        public readonly List<GameCommand> Out = new List<GameCommand>();
        public float Tokens;
        public readonly Dictionary<int, int> PlannedQueue = new Dictionary<int, int>();
        // production remembers what it has been saving for (it persists between rounds)
        // what is held back for the next structure step while units and research are paid for (see BotMemory.ReservedTrade)
        ResourceSet applied;
        public void ApplyReserve()
        {
            var r = Memory.ReservedTrade;
            if (r == null || applied != null) return;
            applied = new ResourceSet(r.Count);
            for (int i = 0; i < r.Count; i++)
            {
                applied[i] = Math.Min(r[i], Math.Max(0, Budget.stock[i]));
                Budget.stock[i] -= applied[i];
            }
        }
        public void ReleaseReserve()
        {
            if (applied == null) return;
            Budget.stock.Add(applied);
            applied = null;
        }
        public int BlockedUnit = -1;
        public float BlockedSince;
        public int BuildsThisRound;                                     // buildings ordered this round (their spots are not on the map yet)
        public readonly HashSet<int> Claimed = new HashSet<int>();      // units already given an order this round

        public readonly List<BotUnit> Workers = new List<BotUnit>();
        public readonly List<BotUnit> Army = new List<BotUnit>();
        public readonly List<BotUnit> Scouts = new List<BotUnit>();
        public readonly List<BotUnit> Caravans = new List<BotUnit>();
        public BotBuilding Capital;

        public GameCatalog C => V.Catalog;

        /// <summary>One action (an order to a group counts once). False when the bot has used up its allowance for now.</summary>
        public bool Emit(GameCommand cmd)
        {
            if (Tokens < 1f) return false;
            Tokens -= 1f;
            Out.Add(cmd);
            return true;
        }

        /// <summary>
        /// An order to a group counts as one action. An `urgent` order (defending, pulling back) is never held up by the action
        /// allowance - a player reacts to an attack at once - but it is paid for: the allowance goes negative (at most one
        /// burst deep), so the bot is slower with everything else for a moment afterwards.
        /// </summary>
        public bool EmitGroup(GameCommand template, IList<int> ids, bool urgent = false)
        {
            if (ids.Count == 0 || (!urgent && Tokens < 1f)) return false;
            Tokens = System.Math.Max(-P.commandBurst, Tokens - 1f);
            Out.AddRange(GameCommand.Split(template, ids));
            foreach (int id in ids) Claimed.Add(id);
            return true;
        }

        public void Partition()
        {
            Workers.Clear(); Army.Clear(); Scouts.Clear(); Caravans.Clear(); Capital = null;
            foreach (var u in V.OwnUnits)
            {
                var def = C.UnitAt(u.Type);
                if (def == null) continue;
                if (def.IsWorker) Workers.Add(u);
                else if (def.role == "scout") Scouts.Add(u);
                else if (def.IsCaravan) Caravans.Add(u);
                else Army.Add(u);
            }
            var home = C.CapitalOf(C.Faction(V.FactionOf(V.Me)));      // the bloc's own headquarters (East: Assembly, West: Capitol)
            foreach (var b in V.OwnBuildings)
                if (b.Completed && (home == null || b.Type == home.index)) { Capital = b; break; }
            if (Capital == null)
                foreach (var b in V.OwnBuildings) if (b.Completed) { Capital = b; break; }
        }

        public float HomeX => Capital != null ? Capital.X : 0f;
        public float HomeZ => Capital != null ? Capital.Z : 0f;

        /// <summary>A point a little way from the base towards the middle of the map: where the army gathers.</summary>
        public void Rally(out float x, out float z)
        {
            float dx = -HomeX, dz = -HomeZ, len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len < 1f) { x = HomeX; z = HomeZ; return; }
            x = HomeX + dx / len * P.rallyDistance; z = HomeZ + dz / len * P.rallyDistance;
        }

        public int Planned(int buildingId) => PlannedQueue.TryGetValue(buildingId, out int n) ? n : 0;

        public static float Sum(ResourceSet s) { float t = 0; for (int i = 0; i < s.Count; i++) t += s[i]; return t; }
    }
}
