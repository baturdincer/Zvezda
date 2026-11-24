using System.Collections.Generic;

namespace Zvezda.Bot
{
    public enum MilitaryMode { Gather, Attack, Retreat }

    public sealed class MilitaryState
    {
        public MilitaryMode Mode = MilitaryMode.Gather;
        public int WaveStart, Waves, Threshold;
        public float TargetX, TargetZ;
        public float CooldownUntil, LastDefendAt = -100f, LastOrderAt = -100f;
    }

    /// <summary>Gathers the army, defends the base, sends an attack wave when the army is big enough and pulls back when it is losing.</summary>
    public static class MilitaryManager
    {
        public static void Run(BotContext c, MilitaryState st)
        {
            if (st.Threshold == 0) st.Threshold = c.P.attackArmySize;
            float now = c.V.Time;
            var army = c.Army.FindAll(u => !c.Claimed.Contains(u.Id));
            if (army.Count == 0) { if (st.Mode == MilitaryMode.Attack) st.Mode = MilitaryMode.Gather; return; }
            var ids = new List<int>(); float cx = 0, cz = 0;
            foreach (var u in army) { ids.Add(u.Id); cx += u.X; cz += u.Z; }
            cx /= army.Count; cz /= army.Count;
            c.Rally(out float rx, out float rz);

            // ---- defence: enemies near any of our buildings -----------------------------------------------------------
            var intruders = new List<BotUnit>();
            foreach (var e in c.V.VisibleEnemyUnits)
            {
                var def = c.C.UnitAt(e.Type);
                if (def == null) continue;
                foreach (var b in c.V.OwnBuildings)
                    if (BotMath.Dist(e.X, e.Z, b.X, b.Z) <= c.P.defenseRadius) { intruders.Add(e); break; }
            }
            if (intruders.Count > 0)
            {
                if (st.Mode == MilitaryMode.Attack) { st.Mode = MilitaryMode.Gather; }       // call the wave home
                if (now - st.LastDefendAt >= 3f)
                {
                    float ix = 0, iz = 0; foreach (var e in intruders) { ix += e.X; iz += e.Z; }
                    ix /= intruders.Count; iz /= intruders.Count;
                    if (c.EmitGroup(new GameCommand { Kind = CommandKind.AttackMove, X = ix, Z = iz }, ids, urgent: true)) st.LastDefendAt = now;
                }
                return;
            }

            switch (st.Mode)
            {
                case MilitaryMode.Gather:
                    if (now - st.LastOrderAt >= 5f)
                    {
                        var far = new List<int>();
                        foreach (var u in army) if (u.State == (int)UnitState.Idle && BotMath.Dist(u.X, u.Z, rx, rz) > 6f) far.Add(u.Id);
                        if (far.Count > 0 && c.EmitGroup(new GameCommand { Kind = CommandKind.AttackMove, X = rx, Z = rz }, far)) st.LastOrderAt = now;
                    }
                    if (army.Count >= st.Threshold && now >= c.P.attackNotBefore && now >= st.CooldownUntil && ChooseTarget(c, out float tx, out float tz))
                    {
                        if (c.EmitGroup(new GameCommand { Kind = CommandKind.AttackMove, X = tx, Z = tz }, ids))
                        {
                            st.Mode = MilitaryMode.Attack; st.WaveStart = army.Count; st.Waves++;
                            st.TargetX = tx; st.TargetZ = tz; st.LastOrderAt = now;
                        }
                    }
                    break;

                case MilitaryMode.Attack:
                {
                    int nearEnemies = 0;
                    foreach (var e in c.V.VisibleEnemyUnits)
                    {
                        var def = c.C.UnitAt(e.Type);
                        if (def != null && !def.IsWorker && !def.IsCaravan && BotMath.Dist(e.X, e.Z, cx, cz) <= 18f) nearEnemies++;
                    }
                    bool losing = army.Count <= st.WaveStart * (1f - c.P.retreatLossRatio);
                    bool outnumbered = nearEnemies > army.Count * c.P.retreatOutnumbered;
                    if (losing || outnumbered)
                    {
                        if (c.EmitGroup(new GameCommand { Kind = CommandKind.Move, X = rx, Z = rz }, ids, urgent: true))
                        {
                            st.Mode = MilitaryMode.Retreat; st.CooldownUntil = now + c.P.retreatCooldown;
                            st.Threshold += c.P.waveGrowth; st.LastOrderAt = now;
                        }
                        break;
                    }
                    bool arrived = BotMath.Dist(cx, cz, st.TargetX, st.TargetZ) < 10f;
                    bool targetStanding = false;
                    foreach (var b in c.V.VisibleEnemyBuildings) if (BotMath.Dist(b.X, b.Z, st.TargetX, st.TargetZ) <= 12f) { targetStanding = true; break; }
                    if (arrived && !targetStanding)
                    {
                        if (ChooseTarget(c, out float nx, out float nz))
                        {
                            st.TargetX = nx; st.TargetZ = nz;
                            c.EmitGroup(new GameCommand { Kind = CommandKind.AttackMove, X = nx, Z = nz }, ids); st.LastOrderAt = now;
                        }
                        else st.Mode = MilitaryMode.Gather;                          // nothing left to find
                        break;
                    }
                    if (now - st.LastOrderAt >= 6f)
                    {
                        var idle = new List<int>();
                        foreach (var u in army) if (u.State == (int)UnitState.Idle) idle.Add(u.Id);
                        if (idle.Count > 0 && c.EmitGroup(new GameCommand { Kind = CommandKind.AttackMove, X = st.TargetX, Z = st.TargetZ }, idle)) st.LastOrderAt = now;
                    }
                    break;
                }

                case MilitaryMode.Retreat:
                    if (BotMath.Dist(cx, cz, rx, rz) < 8f) { st.Mode = MilitaryMode.Gather; break; }
                    if (now - st.LastOrderAt >= 6f)
                    {
                        var idle = new List<int>();
                        foreach (var u in army) if (u.State == (int)UnitState.Idle) idle.Add(u.Id);
                        if (idle.Count > 0 && c.EmitGroup(new GameCommand { Kind = CommandKind.Move, X = rx, Z = rz }, idle)) st.LastOrderAt = now;
                    }
                    break;
            }
        }

        /// <summary>
        /// Where the army goes: the nearest enemy building it remembers seeing; else the zone it has not looked at yet that is
        /// farthest from home (the enemy is more likely there). Nothing here uses information the bot does not have.
        /// </summary>
        public static bool ChooseTarget(BotContext c, out float x, out float z)
        {
            x = z = 0f;
            BotMemory.Seen best = null; float bestD = float.MaxValue;
            foreach (var s in c.Memory.EnemyBuildings.Values)
            {
                float d = BotMath.Dist(s.X, s.Z, c.HomeX, c.HomeZ);
                if (d < bestD || (d == bestD && best != null && s.Id < best.Id)) { bestD = d; best = s; }
            }
            if (best != null) { x = best.X; z = best.Z; return true; }
            var zones = c.C.Map.zones; int pick = -1; float far = -1f;
            for (int i = 0; i < zones.Length; i++)
            {
                if (c.Memory.VisitedZones.Contains(i)) continue;
                float d = BotMath.Dist(zones[i].centerX, zones[i].centerZ, c.HomeX, c.HomeZ);
                if (d > far) { far = d; pick = i; }
            }
            if (pick < 0) return false;
            x = zones[pick].centerX; z = zones[pick].centerZ;
            return true;
        }
    }

    /// <summary>Sends scouts to the zones nobody has looked at yet, nearest first.</summary>
    public static class ScoutManager
    {
        public static void Run(BotContext c)
        {
            var zones = c.C.Map.zones;
            var targeted = new HashSet<int>();
            foreach (var s in c.Scouts)
            {
                if (c.Claimed.Contains(s.Id) || s.State != (int)UnitState.Idle) continue;
                int pick = -1; float bestD = float.MaxValue;
                for (int i = 0; i < zones.Length; i++)
                {
                    if (c.Memory.VisitedZones.Contains(i) || targeted.Contains(i)) continue;
                    float d = BotMath.Dist(s.X, s.Z, zones[i].centerX, zones[i].centerZ);
                    if (d < bestD) { bestD = d; pick = i; }
                }
                if (pick < 0) pick = c.Rng.Next(zones.Length);                       // everything seen: patrol
                targeted.Add(pick);
                if (!c.Emit(new GameCommand { Kind = CommandKind.Move, X = zones[pick].centerX, Z = zones[pick].centerZ, Ids = new[] { s.Id } })) return;
                c.Claimed.Add(s.Id);
            }
        }
    }
}
