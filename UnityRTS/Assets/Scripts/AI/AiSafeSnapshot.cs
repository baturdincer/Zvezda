using System;
using System.Collections.Generic;

namespace Zvezda.AI
{
    // Field names are snake_case on purpose: JsonUtility writes them verbatim and the gateway's
    // strict model (ai/common/models.py) rejects anything it does not know.

    /// <summary>One resource and an amount. Resources are a list (ids from resources.json), never fixed fields.</summary>
    [Serializable] public class AiResourceAmount { public string id; public int amount; }
    [Serializable]
    public class AiWorkerSummary
    {
        public int total, idle, building;
        public List<AiResourceAmount> on_resource = new List<AiResourceAmount>();   // workers gathering each resource
    }
    [Serializable] public class AiUnitGroup { public string type; public int count; public string zone; public int avg_hp_pct; }
    [Serializable] public class AiQueueItem { public string unit_type; public int count; }
    [Serializable] public class AiOwnBuilding
    {
        public string type, zone; public int hp_pct; public bool under_construction;
        public List<AiQueueItem> queue = new List<AiQueueItem>(); public string researching = "";
    }
    [Serializable] public class AiVisibleEnemy { public string kind, type; public int count; public string zone; public int avg_hp_pct; }
    [Serializable] public class AiVisibleResource { public string type, zone; public int remaining; }
    /// <summary>Neutral villages and trade colonies the player has found: how many, of which kind, in which zone, in whose hands (see NeutralReport).</summary>
    [Serializable] public class AiVisibleNeutral { public string kind, zone, owner; public int count; }
    /// <summary>One good at the player's own market; prices are public. quota_left is -1 when the market has no quota.</summary>
    [Serializable] public class AiMarketRow { public string resource, trend; public float buy_price, sell_price; public int quota_left = -1; }
    [Serializable]
    public class AiMarketInfo
    {
        public string mode = "planned";
        public int lot_size = 1, max_lots = 1, commission_pct;
        public bool building_ready;
        public List<AiMarketRow> rows = new List<AiMarketRow>();
    }
    [Serializable] public class AiColonyDemand { public string resource; public float price_per_unit; public int room_pct; }
    /// <summary>A trade colony the player has found: kind, zone, the road length from the player's depot and what it buys. No position.</summary>
    [Serializable] public class AiKnownColony { public string kind, zone; public int distance; public List<AiColonyDemand> buys = new List<AiColonyDemand>(); }
    [Serializable] public class AiCaravan { public string unit_type, state, resource = "", colony_zone = ""; public int amount, proceeds, hp_pct; }
    /// <summary>The player's OWN state of one mission of their own bloc's tree: status word, progress count, seconds left of a time limit (-1 = none).</summary>
    [Serializable] public class AiMission { public string id, status; public int progress, time_left = -1; }
    [Serializable] public class AiResearch { public string tech; public int progress_pct; }
    [Serializable] public class AiRecentEvent { public string type, zone; public float seconds_ago; public string detail; }

    /// <summary>
    /// The ONLY game state that ever leaves Unity for the AI. It is built from the local player's
    /// own entities plus what FogOfWar says that player can currently see.
    ///
    /// Deliberately absent: enemy units/buildings outside vision, exact coordinates, the opponent's
    /// resources, population, production queues and research, and unexplored map contents.
    /// </summary>
    [Serializable]
    public class AiSafeSnapshot
    {
        public string match_id;
        public int player_index;
        /// <summary>The player's OWN bloc id. The opponent's bloc is hidden information and has no field here.</summary>
        public string faction;
        public float game_time;
        public List<AiResourceAmount> resources = new List<AiResourceAmount>();
        public int population, population_cap;
        public AiWorkerSummary workers = new AiWorkerSummary();
        public List<AiUnitGroup> own_units = new List<AiUnitGroup>();
        public List<AiOwnBuilding> own_buildings = new List<AiOwnBuilding>();
        public List<AiVisibleEnemy> visible_enemies = new List<AiVisibleEnemy>();
        public List<AiVisibleResource> visible_resources = new List<AiVisibleResource>();
        /// <summary>Only settlements the player has seen (never the ones in the fog); owners only while in sight.</summary>
        public List<AiVisibleNeutral> visible_neutrals = new List<AiVisibleNeutral>();
        /// <summary>The market of the player's own bloc (public prices), the trade colonies found so far, and the player's own caravans.</summary>
        public AiMarketInfo market = new AiMarketInfo();
        public List<AiKnownColony> trade_colonies = new List<AiKnownColony>();
        public List<AiCaravan> caravans = new List<AiCaravan>();
        /// <summary>The player's own mission tree state; there is deliberately nothing about anybody else's.</summary>
        public List<AiMission> missions = new List<AiMission>();
        /// <summary>Two fog-safe facts for the gateway's picture of the situation: enemy units or buildings this player destroyed in the last two minutes, and seconds since an enemy soldier was in sight (-1 = never).</summary>
        public int enemy_kills_recent;
        public int seconds_since_enemy_seen = -1;
        public List<string> researched_tech = new List<string>();
        public List<AiResearch> researching = new List<AiResearch>();
        public List<AiRecentEvent> recent_events = new List<AiRecentEvent>();
        public List<string> explored_zones = new List<string>();
        /// <summary>Estimated income per minute of the player's own economy (see IncomeEstimator).</summary>
        public List<AiResourceAmount> income_per_min = new List<AiResourceAmount>();
    }
}
