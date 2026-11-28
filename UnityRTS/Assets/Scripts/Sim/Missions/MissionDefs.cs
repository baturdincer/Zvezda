using System;

namespace Zvezda
{
    [Serializable] public class MissionBranchDef { public string id, name; }

    [Serializable]
    public class MissionTreeDef
    {
        public string id, name, faction, centerBuilding, description;
        public int maxActive = 3;
        public MissionBranchDef[] branches;
    }

    /// <summary>What a mission asks for (missions/{bloc}.json): an objective of one of ten types, a target (id, role, class, category or "any"), a count and an optional time limit in seconds from activation.</summary>
    [Serializable] public class MissionObjectiveDef { public string type, target; public int count = 1, timeLimit; }

    [Serializable] public class MissionModifierDef { public string effectType, effectTarget; public float effectValue; }

    /// <summary>A reward: resources, technologies granted for free (unlock) and permanent modifiers (like technology effects, plus trade_bonus on caravan revenue).</summary>
    [Serializable]
    public class MissionRewardDef
    {
        public ResourceAmount[] resources;
        public string[] unlock;
        public MissionModifierDef[] modifiers;
    }

    [Serializable] public class MissionPenaltyDef { public ResourceAmount[] resources; }

    [Serializable]
    public class MissionDef
    {
        public string id, name, branch, description;
        public string[] requires, exclusiveWith;
        public MissionObjectiveDef objective;
        public MissionRewardDef reward;
        public MissionPenaltyDef penalty;
        [NonSerialized] public int index, depth, branchIndex;
        [NonSerialized] public int[] requiresIdx, exclusiveIdx;
        [NonSerialized] public ResourceSet RewardSet, PenaltySet;
        [NonSerialized] public int[] unlockTechs;
    }

    [Serializable] public class MissionFile { public MissionTreeDef tree; public MissionDef[] missions; }
}
