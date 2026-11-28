using System;
using System.Collections.Generic;

namespace Zvezda
{
    /// <summary>What the missions need from the match (the game implements it over the world, the tests over a fake).</summary>
    public interface IMissionWorld
    {
        bool CentreReady(int player, string buildingId);
        /// <summary>Adds (amount &gt; 0) or takes (amount &lt; 0, never below zero) resources.</summary>
        void AddResource(int player, int resource, int amount);
        int Stock(int player, int resource);
        void GrantTech(int player, int tech);
        void Notify(int player, string type, string text);
        /// <summary>How many a player owns now of a target of an `own` objective (unit id, building id, army, village, population, caravan).</summary>
        int Owned(int player, string target);
        /// <summary>True while the player holds the zone: enough of his army stands in it and no enemy unit does.</summary>
        bool HoldingZone(int player, string zone);
    }

    /// <summary>
    /// The mission system of a match (pure): one state per player in the player's bloc's tree, fed by host events. Routes every event to the player it belongs to
    /// (an event never counts for anybody else), measures the objectives that are not counted from events (own, hold_zone, survive), expires time limits and
    /// applies rewards and penalties. The game keeps one and mirrors its state into the network arrays.
    /// </summary>
    public sealed class MissionHub
    {
        readonly GameCatalog catalog;
        readonly IMissionWorld world;
        readonly MissionEngine[] engines;
        readonly MissionState[] states;
        readonly float[] seconds;                  // fractional seconds toward the timed objectives of each player
        float measureClock;
        public readonly List<int> Changed = new List<int>();     // players whose state changed since the last time the game published it

        public MissionHub(GameCatalog catalog, IMissionWorld world, int players, Func<int, string> factionOf)
        {
            this.catalog = catalog; this.world = world;
            engines = new MissionEngine[players]; states = new MissionState[players]; seconds = new float[players];
            for (int p = 0; p < players; p++)
            {
                var tree = catalog.MissionTreeOf(factionOf(p));
                if (tree == null) continue;
                engines[p] = new MissionEngine(tree); states[p] = engines[p].NewState();
            }
        }

        public MissionEngine EngineOf(int player) => player >= 0 && player < engines.Length ? engines[player] : null;
        public MissionState StateOf(int player) => player >= 0 && player < states.Length ? states[player] : null;
        public int Players => engines.Length;

        void Touch(int player) { if (!Changed.Contains(player)) Changed.Add(player); }

        // ---- commands ---------------------------------------------------------------------------------------------------------------
        public string Activate(int player, int index, float now)
        {
            var e = EngineOf(player);
            if (e == null) return "Your bloc has no mission tree";
            string error = e.CheckActivate(states[player], index, world.CentreReady(player, e.Tree.Def.centerBuilding));
            if (error != null) return error;
            e.Activate(states[player], index, now);
            Measure(player, true);                     // an `own` objective may be met the moment it starts
            Touch(player);
            return null;
        }

        public string Claim(int player, int index)
        {
            var e = EngineOf(player);
            if (e == null) return "Your bloc has no mission tree";
            string error = e.CheckClaim(states[player], index, world.CentreReady(player, e.Tree.Def.centerBuilding));
            if (error != null) return error;
            var m = e.Claim(states[player], index);
            for (int r = 0; r < m.RewardSet.Count; r++) if (m.RewardSet[r] > 0) world.AddResource(player, r, m.RewardSet[r]);
            foreach (int t in m.unlockTechs) world.GrantTech(player, t);
            world.Notify(player, "MISSION_CLAIMED", "Reward taken: " + m.name);
            Touch(player);
            return null;
        }

        // ---- events and time --------------------------------------------------------------------------------------------------------
        public void Emit(MissionEvent ev)
        {
            var e = EngineOf(ev.Player);
            if (e == null) return;
            Report(ev.Player, e.Handle(states[ev.Player], ev));
        }

        void Report(int player, List<MissionChange> changes)
        {
            if (changes.Count == 0) return;
            var e = engines[player];
            foreach (var c in changes)
            {
                var m = e.Tree.Missions[c.Index];
                if (c.To == MissionStatus.Completed) world.Notify(player, "MISSION_COMPLETED", "Mission completed: " + m.name + " - take the reward");
                else if (c.To == MissionStatus.Failed)
                {
                    for (int r = 0; r < m.PenaltySet.Count; r++)
                        if (m.PenaltySet[r] > 0) world.AddResource(player, r, -Math.Min(m.PenaltySet[r], Math.Max(0, world.Stock(player, r))));
                    world.Notify(player, "MISSION_FAILED", "Mission failed (time ran out): " + m.name + (m.PenaltySet.IsFree ? "" : " - a penalty was taken") + ". You may try again.");
                }
            }
            Touch(player);
        }

        /// <summary>Advances time: time limits, and once a second the measured objectives.</summary>
        public void Tick(float now, float dt)
        {
            for (int p = 0; p < engines.Length; p++)
            {
                if (engines[p] == null) continue;
                Report(p, engines[p].Expire(states[p], now));
            }
            measureClock += dt;
            if (measureClock < 1f) return;
            float step = measureClock; measureClock = 0f;
            for (int p = 0; p < engines.Length; p++)
            {
                if (engines[p] == null) continue;
                seconds[p] += step;
                int whole = (int)seconds[p]; seconds[p] -= whole;
                Measure(p, false, whole);
            }
        }

        void Measure(int player, bool atStart, int wholeSeconds = 0)
        {
            var e = engines[player]; var s = states[player];
            foreach (var m in e.Tree.Missions)
            {
                if (s.Status[m.index] != MissionStatus.Active) continue;
                var o = m.objective;
                List<MissionChange> changes = null;
                if (o.type == "own") changes = e.Measure(s, m.index, world.Owned(player, o.target), false);
                else if (!atStart && o.type == "survive") changes = e.Measure(s, m.index, wholeSeconds, true);
                else if (!atStart && o.type == "hold_zone" && world.HoldingZone(player, o.target)) changes = e.Measure(s, m.index, wholeSeconds, true);
                if (changes != null) { Touch(player); Report(player, changes); }
            }
        }

        // ---- modifiers ------------------------------------------------------------------------------------------------------------------
        public float Modifier(int player, string effectType, string unitId, string armorClass)
        {
            var e = EngineOf(player);
            return e == null ? 0f : e.ModifierTotal(states[player], effectType, unitId, armorClass);
        }
    }
}
