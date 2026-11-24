using System;
using System.Collections.Generic;

namespace Zvezda
{
    /// <summary>One bloc's mission tree (missions/{bloc}.json) checked against the game data and indexed (pure). Indexes are positions in the file and are what the network state stores.</summary>
    public sealed class MissionTree
    {
        public readonly MissionTreeDef Def;
        public readonly MissionDef[] Missions;
        public readonly int BuildingIndex;
        readonly Dictionary<string, MissionDef> byId = new Dictionary<string, MissionDef>();

        public int Count => Missions.Length;
        public string FactionId => Def.faction;

        public MissionTree(MissionFile file, GameCatalog catalog)
        {
            Def = file.tree; Missions = file.missions;
            if (Missions == null || Missions.Length < 1) throw new InvalidOperationException("mission tree without missions");
            if (Missions.Length > GameLimits.MaxMissions) throw new InvalidOperationException(Missions.Length + " missions; the network state holds " + GameLimits.MaxMissions + " (GameLimits.MaxMissions)");
            var b = catalog.Building(Def.centerBuilding);
            if (b == null) throw new InvalidOperationException("mission tree " + Def.id + ": centre building '" + Def.centerBuilding + "' does not exist");
            BuildingIndex = b.index;
            for (int i = 0; i < Missions.Length; i++)
            {
                var m = Missions[i]; m.index = i;
                if (m.requires == null) m.requires = new string[0];
                if (m.exclusiveWith == null) m.exclusiveWith = new string[0];
                if (m.reward == null) m.reward = new MissionRewardDef();
                if (m.reward.unlock == null) m.reward.unlock = new string[0];
                if (m.reward.modifiers == null) m.reward.modifiers = new MissionModifierDef[0];
                if (byId.ContainsKey(m.id)) throw new InvalidOperationException("mission id '" + m.id + "' twice");
                byId[m.id] = m;
                m.branchIndex = Array.FindIndex(Def.branches, br => br.id == m.branch);
                if (m.branchIndex < 0) throw new InvalidOperationException("mission " + m.id + ": unknown branch '" + m.branch + "'");
                m.RewardSet = ResourceSet.From(m.reward.resources, catalog.ResourceCount, catalog.ResourceIndex, "mission " + m.id);
                m.PenaltySet = ResourceSet.From(m.penalty != null ? m.penalty.resources : null, catalog.ResourceCount, catalog.ResourceIndex, "mission " + m.id + " penalty");
                m.unlockTechs = new int[m.reward.unlock.Length];
                for (int u = 0; u < m.unlockTechs.Length; u++)
                {
                    var t = catalog.Tech(m.reward.unlock[u]);
                    if (t == null) throw new InvalidOperationException("mission " + m.id + ": unlocks unknown technology '" + m.reward.unlock[u] + "'");
                    m.unlockTechs[u] = t.index;
                }
            }
            foreach (var m in Missions)
            {
                m.requiresIdx = Resolve(m, m.requires); m.exclusiveIdx = Resolve(m, m.exclusiveWith);
            }
            foreach (var m in Missions) m.depth = DepthOf(m, 0);
        }

        int[] Resolve(MissionDef m, string[] ids)
        {
            var r = new int[ids.Length];
            for (int i = 0; i < ids.Length; i++)
            {
                if (!byId.TryGetValue(ids[i], out var o)) throw new InvalidOperationException("mission " + m.id + " names unknown mission '" + ids[i] + "'");
                r[i] = o.index;
            }
            return r;
        }

        int DepthOf(MissionDef m, int guard)
        {
            if (guard > Missions.Length) throw new InvalidOperationException("requirement cycle at mission " + m.id);
            int d = 0;
            foreach (int r in m.requiresIdx) d = Math.Max(d, DepthOf(Missions[r], guard + 1) + 1);
            return d;
        }

        public MissionDef Get(string id) => id != null && byId.TryGetValue(id, out var m) ? m : null;
        public MissionDef At(int index) => index >= 0 && index < Missions.Length ? Missions[index] : null;
        public int MaxDepth { get { int d = 0; foreach (var m in Missions) d = Math.Max(d, m.depth); return d; } }
    }
}
