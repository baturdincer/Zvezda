using System;

namespace Zvezda.Bot
{
    [Serializable] public class ResourceTarget { public string resource; public int workers; }
    /// <summary>Build `count` buildings of a category (in total) once there are at least `minWorkers` workers; steps are taken in order.</summary>
    [Serializable] public class StructureStep { public string category; public int count; public int minWorkers; }
    [Serializable] public class RoleShare { public string role; public float share; }

    /// <summary>
    /// How a bot plays, loaded from GameData/bots/{bloc}_{difficulty}.json. The bot names resources (data ids), unit
    /// roles, building categories and technology effect types - never a particular unit, building or technology -
    /// so new content does not break it. All times are seconds of match time.
    /// </summary>
    [Serializable]
    public class BotPersonality
    {
        public string id, faction, difficulty;

        // pace: how often it thinks and how many actions per second it may take (a human cannot click faster)
        public float decisionInterval = 0.75f;
        public float commandsPerSecond = 1.0f;
        public int commandBurst = 3;

        // economy
        public int workerCap = 16;
        public ResourceTarget[] workerTargets;
        public int maxQueuePerBuilding = 2;

        // building
        public int housingPopMargin = 2;
        public int maxConcurrentBuilds = 2;
        public StructureStep[] structures;

        // army
        public RoleShare[] army;
        public float counterShare = 0.6f;
        public int scoutCount = 1;
        public string[] researchEffects;
        public int researchMinWorkers = 10;

        // villages (phase 9): take the villages it has found by paying the tribute, once it has an army to bring along
        public bool takeVillages;
        public float villageNotBefore = 300f;
        public int villageMinArmy = 5, villageMaxGroup = 6;

        // trade (phase 10): sell what it has too much of at the market; Normal and Hard also run a caravan to a trade colony it has found
        public int sellAbove;                    // sell a good of which it holds more than this (0 = never)
        public int sellMaxLots = 4;
        public bool runCaravans;
        public float caravanNotBefore = 300f;
        public int caravanLots = 4, caravanKeep = 200;       // lots per trip, and how much of the good it keeps

        // missions (phase 11): the ids it works on, in this order (empty = none: Easy ignores the tree)
        public string[] missionPriority;

        // war
        public int attackArmySize = 14;
        public float attackNotBefore = 360f;
        public float retreatLossRatio = 0.5f;
        public float retreatOutnumbered = 2.0f;
        public float retreatCooldown = 60f;
        public int waveGrowth = 4;
        public float defenseRadius = 24f;
        public float rallyDistance = 14f;
    }
}
