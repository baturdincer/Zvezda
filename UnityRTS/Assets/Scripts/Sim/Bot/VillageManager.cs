using System.Collections.Generic;

namespace Zvezda.Bot
{
    /// <summary>
    /// Takes villages. Only villages the bot has SEEN (BotMemory.Neutrals, filled from what its own units can see) are ever considered: the nearest
    /// one to its base that is not its own. It needs the currency of the tribute (beyond what the next structure steps and research hold back),
    /// and a group of army units to bring along, because the neutral militia shoots. The group walks to the village; once one of its units stands
    /// next to it the Tribute command is sent (validated by the same VillageRules the host uses). Difficulty decides whether and when
    /// (personality: takeVillages, villageNotBefore, villageMinArmy).
    /// </summary>
    public static class VillageManager
    {
        public static void Run(BotContext c)
        {
            var def = c.C.Map.village;
            if (!c.P.takeVillages || def == null || c.V.Time < c.P.villageNotBefore || c.Capital == null) return;
            var cost = VillageRules.TributeCost(def, c.C);
            if (!c.Budget.CanAfford(cost)) return;

            BotNeutral target = null; float bestD = float.MaxValue;
            foreach (var n in c.Memory.Neutrals.Values)
            {
                if (n.Kind != "village" || n.Owner == c.V.Me) continue;
                float d = BotMath.Dist(n.X, n.Z, c.HomeX, c.HomeZ);
                if (d < bestD || (d == bestD && target != null && n.Id < target.Id)) { bestD = d; target = n; }
            }
            if (target == null) return;

            // the army units free to go, nearest to the village first
            var free = new List<BotUnit>();
            foreach (var u in c.Army) if (!c.Claimed.Contains(u.Id) && u.HpFrac > 0.5f) free.Add(u);
            free.Sort((a, b) => BotMath.Dist(a.X, a.Z, target.X, target.Z).CompareTo(BotMath.Dist(b.X, b.Z, target.X, target.Z)));

            float reach = def.tributeRange + def.size * 0.5f + 0.4f;
            var near = new List<int>();
            foreach (var u in free) if (BotMath.Dist(u.X, u.Z, target.X, target.Z) <= reach - 0.5f) near.Add(u.Id);
            if (near.Count > 0)
            {
                bool ownersNear = false;
                if (target.Owner >= 0)
                    foreach (var e in c.V.VisibleEnemyUnits) if (BotMath.Dist(e.X, e.Z, target.X, target.Z) <= def.holdRange + def.size * 0.5f + 0.4f) { ownersNear = true; break; }
                if (VillageRules.CheckTribute(c.V.Me, target.Owner, true, ownersNear, cost, c.Budget) != null) return;
                if (near.Count > GameCommand.MaxIds) near.RemoveRange(GameCommand.MaxIds, near.Count - GameCommand.MaxIds);
                if (!c.Emit(new GameCommand { Kind = CommandKind.Tribute, A = target.Id, Ids = near.ToArray() })) return;
                c.Budget.Spend(cost);
                foreach (int id in near) c.Claimed.Add(id);
                c.Memory.Neutrals[target.Id] = new BotNeutral { Id = target.Id, Kind = target.Kind, X = target.X, Z = target.Z, Owner = c.V.Me };   // assume it worked; the next sighting corrects it
                c.Memory.VillageTarget = 0;
                return;
            }

            // nobody there yet: send a group (not before there are enough, and not again every round)
            if (free.Count < c.P.villageMinArmy) return;
            if (c.Memory.VillageTarget == target.Id && c.V.Time - c.Memory.VillageOrderAt < 6f) return;
            int take = System.Math.Min(c.P.villageMaxGroup, free.Count);
            var ids = new int[take];
            for (int i = 0; i < take; i++) ids[i] = free[i].Id;
            // stand just outside the militia's reach is not possible (it fires at 7): walk straight in, the group is big enough to win the exchange
            float dx = c.HomeX - target.X, dz = c.HomeZ - target.Z, len = System.Math.Max(1f, (float)System.Math.Sqrt(dx * dx + dz * dz));
            float sx = target.X + dx / len * 3.2f, sz = target.Z + dz / len * 3.2f;
            if (!c.Emit(new GameCommand { Kind = CommandKind.Move, X = sx, Z = sz, Ids = ids })) return;
            foreach (int id in ids) c.Claimed.Add(id);
            c.Memory.VillageTarget = target.Id; c.Memory.VillageOrderAt = c.V.Time;
        }
    }
}
