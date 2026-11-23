using System;

namespace Zvezda
{
    /// <summary>An amount of one resource, as written in the JSON files: a cost is a sparse list of these.</summary>
    [Serializable] public class ResourceAmount { public string id; public int amount; }

    [Serializable]
    public class ResourceDef
    {
        public string id, name, shortName, color;
        public int startingAmount;
        [NonSerialized] public int index;
    }

    [Serializable] public class DamageBonus { public string vs; public float multiplier; }

    [Serializable]
    public class UnitDef
    {
        public string id, name, role, roleLabel, armorClass;
        public string[] tags;
        public ResourceAmount[] cost;
        public float hp, damage, range, cooldown, speed, sight;
        public int population;
        public float trainTime;
        public string trainedAt, requiresTech;
        public DamageBonus[] bonuses;
        public string[] strengths, weaknesses;
        public string description;
        [NonSerialized] public int index;
        [NonSerialized] public ResourceSet CostSet;
        public bool IsWorker => role == "worker";
        public bool HasTag(string tag) => tags != null && Array.IndexOf(tags, tag) >= 0;
    }

    [Serializable]
    public class BuildingDef
    {
        public string id, name, category;
        public ResourceAmount[] cost;
        public float hp, buildTime;
        public int populationProvided;
        public bool isDropOff;
        public string[] trains, researches;
        public string requiresBuilding;
        public int size;
        public float sight;
        public bool buildable;
        public string description;
        [NonSerialized] public int index;
        [NonSerialized] public ResourceSet CostSet;
        public bool IsHeadquarters => category == "hq";
    }

    [Serializable]
    public class TechDef
    {
        public string id, name;
        public ResourceAmount[] cost;
        public float researchTime;
        public string researchedAt, requiresTech, effectType, effectTarget;
        public float effectValue;
        public string effect;
        [NonSerialized] public int index;
        [NonSerialized] public ResourceSet CostSet;
    }

    [Serializable] public class ZoneDef { public string id, name; public float centerX, centerZ, halfSize; }
    [Serializable] public class ResourceNodeDef { public string type; public float x, z; public int amount; }
    [Serializable] public class SpawnDef { public int playerIndex; public float x, z; public string zone; }

    [Serializable]
    public class MapDef
    {
        public int mapSize;
        public float cellSize;
        public ZoneDef[] zones;
        public ResourceNodeDef[] resourceNodes;
        public SpawnDef[] spawns;
        public int maxPopulation, gatherAmount;
        public float gatherTime;
    }

    [Serializable] public class FactionPalette { public string primary, secondary, accent; }
    [Serializable] public class FactionUnitStart { public string id; public int count; }
    [Serializable] public class FactionStart { public string[] buildings; public FactionUnitStart[] units; }

    /// <summary>A bloc: its identity (names, colours, emblem, advisor) and how its players start. Content stays shared until phase 8.</summary>
    [Serializable]
    public class FactionDef
    {
        public string id, name, shortName, adjective, advisor, advisorShort, emblem;
        public FactionPalette palette, altPalette;
        public string capitalBuilding, workerUnit;
        public FactionStart start;
        public string tagline, playstyle;
        [NonSerialized] public int index;
    }
}
