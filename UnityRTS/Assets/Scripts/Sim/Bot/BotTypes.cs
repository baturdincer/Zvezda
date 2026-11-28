using System;
using System.Collections.Generic;

namespace Zvezda.Bot
{
    // Plain data the bot sees. The Unity side fills these from the world, keeping only what the bot's own units can see.
    public sealed class BotUnit
    {
        public int Id, Type;
        public float X, Z, HpFrac = 1f;
        public int State;            // UnitState
        public int Resource = -1;    // resource a worker is assigned to (-1 none)
        public int Carry;
        /// <summary>A trade caravan's trip (RouteStates; 0 = idle) and what it carries (units of goods, or the money it brings home).</summary>
        public int Route, Cargo;
    }

    public sealed class BotBuilding
    {
        public int Id, Type;
        public float X, Z, HpFrac = 1f;
        public bool Completed = true;
        /// <summary>Unit type indexes waiting in the production queue (slot 0 is in production).</summary>
        public readonly List<int> Queue = new List<int>();
        public int QueueCount => Queue.Count;
        public int ResearchTech = -1;
        /// <summary>Workers working at this building (a farm), so the bot knows how many slots are free.</summary>
        public int Workers;
    }

    public sealed class BotNode
    {
        public int Id, Resource, Amount;
        public float X, Z;
    }

    /// <summary>A neutral village or trade colony in the bot's sight (kind "village" or "trade_colony"); `Owner` is -1 while nobody holds it.</summary>
    public sealed class BotNeutral
    {
        public int Id, Owner = -1;
        public string Kind;
        public float X, Z;
        /// <summary>A trade colony: its kind in trade.json and how much more of each demanded good it will take (per demand slot) when last seen.</summary>
        public int ColonyKind = -1;
        public float[] Room;
    }

    /// <summary>
    /// Everything the bot may know about the match, from ITS OWN point of view. There is deliberately no way to ask for an
    /// entity that is not visible: enemies, deposits and the like arrive here only when one of the bot's own units or
    /// buildings can see them right now. (IRulesWorld answers for the bot's own player: its buildings and technologies.)
    /// </summary>
    public interface IWorldView : IRulesWorld
    {
        GameCatalog Catalog { get; }
        int Me { get; }
        float Time { get; }
        ResourceSet Stock { get; }
        int Pop { get; }
        int PopCap { get; }
        IReadOnlyList<BotUnit> OwnUnits { get; }
        IReadOnlyList<BotBuilding> OwnBuildings { get; }
        IReadOnlyList<BotUnit> VisibleEnemyUnits { get; }
        IReadOnlyList<BotBuilding> VisibleEnemyBuildings { get; }
        IReadOnlyList<BotNode> VisibleNodes { get; }
        /// <summary>Villages and trade colonies in sight right now (the bot remembers the ones it has seen, like a player does).</summary>
        IReadOnlyList<BotNeutral> VisibleNeutrals { get; }
        /// <summary>The market of the match (prices, quotas); null when the view has none (a test that does not trade).</summary>
        MarketSim Market => null;
        /// <summary>The bot's own mission tree and state (phase 11); null when the view has none.</summary>
        MissionEngine MissionEngine => null;
        MissionState MissionState => null;
        /// <summary>True when a point is inside the sight of one of the bot's own units or buildings.</summary>
        bool IsVisible(float x, float z);
        /// <summary>A free, buildable place near a point that the bot can see; false when there is none.</summary>
        bool FindBuildSpot(BuildingDef def, float nearX, float nearZ, out float x, out float z);
    }

    /// <summary>The sight rule shared by the game and the tests: a point is visible when it lies inside the sight radius of an own eye.</summary>
    public static class Sight
    {
        public struct Eye { public float X, Z, Radius; }

        public static bool Sees(IReadOnlyList<Eye> eyes, float x, float z)
        {
            for (int i = 0; i < eyes.Count; i++)
            {
                float dx = eyes[i].X - x, dz = eyes[i].Z - z;
                if (dx * dx + dz * dz <= eyes[i].Radius * eyes[i].Radius) return true;
            }
            return false;
        }
    }

    public static class BotMath
    {
        public static float Dist(float ax, float az, float bx, float bz)
        {
            float dx = ax - bx, dz = az - bz;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }
    }
}
