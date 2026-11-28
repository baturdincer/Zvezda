namespace Zvezda
{
    /// <summary>
    /// The few fixed sizes that network state needs (Fusion arrays have a compile-time capacity). They are generous
    /// on purpose; the game data decides how much of each is used, and tools/validate_gamedata.py plus the Sim
    /// tests fail loudly when the data outgrows one of them.
    /// </summary>
    public static class GameLimits
    {
        /// <summary>Resource kinds a player can hold (resources.json may list up to this many).</summary>
        public const int MaxResources = 8;
        /// <summary>Production queue slots per building. One slot holds a unit type index + 1, so any number of unit types fits.</summary>
        public const int MaxQueue = 8;
        /// <summary>32-bit words of researched-technology flags: 8 words = 256 technologies.</summary>
        public const int TechWords = 8;
        public const int MaxTechnologies = TechWords * 32;
        /// <summary>Players (spawn points, team colours) the match code is prepared for.</summary>
        public const int MaxPlayers = 8;
        /// <summary>Most units one train command may order.</summary>
        public const int MaxTrainCount = 20;
        /// <summary>Missions in one bloc's tree (missions/{bloc}.json); three network arrays of this size per player.</summary>
        public const int MaxMissions = 24;
    }
}
