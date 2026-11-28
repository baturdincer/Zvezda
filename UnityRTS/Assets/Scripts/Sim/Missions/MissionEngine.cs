using System;
using System.Collections.Generic;

namespace Zvezda
{
    public static class MissionStatus
    {
        public const int Locked = 0, Available = 1, Active = 2, Completed = 3, Claimed = 4, Failed = 5, Excluded = 6;
        public static readonly string[] Names = { "Locked", "Available", "Active", "Completed", "Claimed", "Failed", "Excluded" };
    }

    /// <summary>
    /// Something that happened to a player, from the host (never from a client): what kind (the objective types), identifiers that can match a target (the unit
    /// id, its role, its armour class; the building id and category; the resource id ...) and how much.
    /// </summary>
    public struct MissionEvent
    {
        public int Player;
        public string Type;
        public string[] Keys;
        public int Amount;
        public MissionEvent(int player, string type, int amount, params string[] keys) { Player = player; Type = type; Amount = amount; Keys = keys; }
    }

    /// <summary>One player's progress in his tree: a status, a progress count and the time of activation per mission.</summary>
    public sealed class MissionState
    {
        public readonly int[] Status, Progress;
        public readonly float[] StartedAt;
        public MissionState(int count) { Status = new int[count]; Progress = new int[count]; StartedAt = new float[count]; }
        public int CountIn(int status) { int n = 0; foreach (int s in Status) if (s == status) n++; return n; }
    }

    public struct MissionChange { public int Index, From, To; }

    /// <summary>
    /// The mission rules (pure, deterministic). Lifecycle: Locked until every requirement has been Claimed; Available; the player Activates it (at most
    /// `maxActive` at a time); progress counts only while Active; Completed when the objective is met; Claimed when the player takes the reward. A time limit
    /// (seconds from activation) turns an unfinished mission into Failed (a penalty; it may be activated again). Activating, completing or claiming a mission
    /// closes the ones it excludes (Excluded). Nothing here spends a resource: a mission asks for results, never for payment.
    /// </summary>
    public sealed class MissionEngine
    {
        public readonly MissionTree Tree;
        public MissionEngine(MissionTree tree) { Tree = tree; }

        public MissionState NewState() { var s = new MissionState(Tree.Count); Refresh(s); return s; }

        static bool Holds(int status) => status == MissionStatus.Active || status == MissionStatus.Completed || status == MissionStatus.Claimed;

        /// <summary>Recomputes Locked / Available / Excluded from the requirements and the exclusions. Active, Completed, Claimed and Failed missions keep their status.</summary>
        public void Refresh(MissionState s)
        {
            foreach (var m in Tree.Missions)
            {
                int cur = s.Status[m.index];
                if (cur == MissionStatus.Active || cur == MissionStatus.Completed || cur == MissionStatus.Claimed || cur == MissionStatus.Failed) continue;
                bool excluded = false;
                foreach (int x in m.exclusiveIdx) if (Holds(s.Status[x])) { excluded = true; break; }
                bool met = true;
                foreach (int r in m.requiresIdx) if (s.Status[r] != MissionStatus.Claimed) { met = false; break; }
                s.Status[m.index] = excluded ? MissionStatus.Excluded : met ? MissionStatus.Available : MissionStatus.Locked;
            }
        }

        bool ExcludedByPartner(MissionState s, MissionDef m)
        {
            foreach (int x in m.exclusiveIdx) if (Holds(s.Status[x])) return true;
            return false;
        }

        // ---- legality (the host and the AI validator ask here) ------------------------------------------------------------------
        public string CheckActivate(MissionState s, int index, bool centreReady)
        {
            var m = Tree.At(index);
            if (m == null) return "Unknown mission";
            if (!centreReady) return "Required building missing: " + Tree.Def.centerBuilding;
            int st = s.Status[index];
            if (st == MissionStatus.Active) return "The mission is already active";
            if (st == MissionStatus.Completed || st == MissionStatus.Claimed) return "The mission is already done";
            if (st == MissionStatus.Locked) return "The mission is locked: finish its requirements first";
            if (st == MissionStatus.Excluded || ExcludedByPartner(s, m)) return "The mission is closed: you chose the other path";
            foreach (int r in m.requiresIdx) if (s.Status[r] != MissionStatus.Claimed) return "The mission is locked: finish its requirements first";
            if (s.CountIn(MissionStatus.Active) >= Tree.Def.maxActive) return "At most " + Tree.Def.maxActive + " missions can be active at once";
            return null;
        }

        public string CheckClaim(MissionState s, int index, bool centreReady)
        {
            var m = Tree.At(index);
            if (m == null) return "Unknown mission";
            if (!centreReady) return "Required building missing: " + Tree.Def.centerBuilding;
            if (s.Status[index] == MissionStatus.Claimed) return "The reward has been taken already";
            if (s.Status[index] != MissionStatus.Completed) return "The mission is not completed";
            return null;
        }

        // ---- transitions ----------------------------------------------------------------------------------------------------------
        public void Activate(MissionState s, int index, float now)
        {
            s.Status[index] = MissionStatus.Active; s.Progress[index] = 0; s.StartedAt[index] = now;
            Refresh(s);          // the missions this one excludes close now
        }

        /// <summary>Takes the reward: the mission becomes Claimed (and unlocks what requires it). The caller applies the returned definition's reward.</summary>
        public MissionDef Claim(MissionState s, int index)
        {
            s.Status[index] = MissionStatus.Claimed;
            Refresh(s);
            return Tree.Missions[index];
        }

        static bool Matches(MissionObjectiveDef o, MissionEvent e)
        {
            if (o.type != e.Type) return false;
            if (o.target == "any") return true;
            if (e.Keys != null) foreach (var k in e.Keys) if (k == o.target) return true;
            return false;
        }

        void Complete(MissionState s, MissionDef m, List<MissionChange> changes)
        {
            changes.Add(new MissionChange { Index = m.index, From = MissionStatus.Active, To = MissionStatus.Completed });
            s.Status[m.index] = MissionStatus.Completed;
        }

        /// <summary>Counts an event for the Active missions it matches (an objective that counts things: build, train, gather_total, kill, research, capture_village, trade_profit).</summary>
        public List<MissionChange> Handle(MissionState s, MissionEvent e)
        {
            var changes = new List<MissionChange>();
            if (e.Amount <= 0) return changes;
            foreach (var m in Tree.Missions)
            {
                if (s.Status[m.index] != MissionStatus.Active || !Matches(m.objective, e)) continue;
                if (m.objective.type == "own" || m.objective.type == "hold_zone" || m.objective.type == "survive") continue;     // measured, not counted from events
                s.Progress[m.index] = (int)Math.Min((long)m.objective.count, (long)s.Progress[m.index] + e.Amount);
                if (s.Progress[m.index] >= m.objective.count) Complete(s, m, changes);
            }
            return changes;
        }

        /// <summary>Sets the progress of a measured objective (own: how many the player owns now) or adds time to a timed one (hold_zone, survive: seconds).</summary>
        public List<MissionChange> Measure(MissionState s, int index, int value, bool add)
        {
            var changes = new List<MissionChange>();
            var m = Tree.At(index);
            if (m == null || s.Status[index] != MissionStatus.Active) return changes;
            s.Progress[index] = Math.Max(0, Math.Min(m.objective.count, add ? s.Progress[index] + value : value));
            if (s.Progress[index] >= m.objective.count) Complete(s, m, changes);
            return changes;
        }

        /// <summary>Time limits: an Active mission past its limit fails. The caller applies the penalty of the returned missions.</summary>
        public List<MissionChange> Expire(MissionState s, float now)
        {
            var changes = new List<MissionChange>();
            foreach (var m in Tree.Missions)
            {
                if (s.Status[m.index] != MissionStatus.Active || m.objective.timeLimit <= 0) continue;
                if (now - s.StartedAt[m.index] < m.objective.timeLimit) continue;
                changes.Add(new MissionChange { Index = m.index, From = MissionStatus.Active, To = MissionStatus.Failed });
                s.Status[m.index] = MissionStatus.Failed;
            }
            return changes;
        }

        /// <summary>Seconds left on an Active mission's limit (-1 when it has none).</summary>
        public float TimeLeft(MissionState s, int index, float now)
        {
            var m = Tree.At(index);
            if (m == null || s.Status[index] != MissionStatus.Active || m.objective.timeLimit <= 0) return -1f;
            return Math.Max(0f, m.objective.timeLimit - (now - s.StartedAt[index]));
        }

        // ---- modifiers ----------------------------------------------------------------------------------------------------------
        /// <summary>The sum of the permanent modifiers of an effect type earned by the Claimed missions for a unit or its armour class (trade_bonus: every caravan).</summary>
        public float ModifierTotal(MissionState s, string effectType, string unitId, string armorClass)
        {
            float total = 0f;
            foreach (var m in Tree.Missions)
            {
                if (s.Status[m.index] != MissionStatus.Claimed) continue;
                foreach (var mod in m.reward.modifiers)
                {
                    if (mod.effectType != effectType) continue;
                    if (effectType == "trade_bonus") { total += mod.effectValue; continue; }
                    foreach (var part in mod.effectTarget.Split(','))
                        if (part == unitId || part == armorClass) { total += mod.effectValue; break; }
                }
            }
            return total;
        }
    }
}
