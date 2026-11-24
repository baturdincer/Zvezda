using System;

namespace Zvezda
{
    /// <summary>An amount of one resource, as written in the JSON files: a cost is a sparse list of these.</summary>
    [Serializable] public class ResourceAmount { public string id; public int amount; }

    [Serializable]
    public class ResourceDef
    {
        public string id, name, shortName, color, collect, description;
        public int startingAmount;
        [NonSerialized] public int index;
        public bool IsGathered => collect == "gather";
        public bool IsProduced => collect == "produce";
        public bool IsTradeOnly => collect == "trade_only";
    }

    /// <summary>
    /// What a building makes by itself: `perSecond` always, plus `perWorker` for each worker assigned to it (at most `maxWorkers`).
    /// A farm makes grain this way; a tax office makes currency with nobody working (maxWorkers 0).
    /// </summary>
    [Serializable] public class ResourceProduction { public string resource; public float perSecond, perWorker; public int maxWorkers; }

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
        /// <summary>"any" = both blocs; otherwise the id of the one bloc that may train it (phase 8).</summary>
        public string faction = "any";
        public AbilityDef[] abilities;
        public DamageBonus[] bonuses;
        public string[] strengths, weaknesses;
        public string description;
        [NonSerialized] public int index;
        [NonSerialized] public ResourceSet CostSet;
        public bool IsWorker => role == "worker";
        /// <summary>A trade caravan (phase 10): unarmed, carries goods to colonies; never part of the army.</summary>
        public bool IsCaravan => role == "trader";
        public bool HasTag(string tag) => tags != null && Array.IndexOf(tags, tag) >= 0;
    }

    [Serializable]
    public class BuildingDef
    {
        public string id, name, category;
        public ResourceAmount[] cost;
        public ResourceProduction[] produces;
        public float hp, buildTime;
        public int populationProvided;
        public bool isDropOff;
        public string[] trains, researches;
        public string requiresBuilding;
        public string faction = "any";
        public int size;
        public float sight;
        public bool buildable;
        /// <summary>A building that shoots (defence): damage per shot, range and seconds between shots; `bonuses` as for a unit.</summary>
        public float damage, range, cooldown;
        public DamageBonus[] bonuses;
        public string description;
        [NonSerialized] public int index;
        [NonSerialized] public ResourceSet CostSet;
        public bool IsHeadquarters => category == "hq";
        public bool Produces => produces != null && produces.Length > 0;
        public bool CanShoot => damage > 0f && range > 0f && cooldown > 0f;
    }

    [Serializable]
    public class TechDef
    {
        public string id, name;
        public ResourceAmount[] cost;
        public float researchTime;
        public string researchedAt, requiresTech, effectType, effectTarget;
        public string faction = "any";
        public float effectValue;
        public string effect;
        [NonSerialized] public int index;
        [NonSerialized] public ResourceSet CostSet;

        /// <summary>effectTarget is one id or armour class, or a comma list of them ("medium_tank,heavy_tank").</summary>
        public bool Targets(string unitId, string armorClass)
        {
            if (string.IsNullOrEmpty(effectTarget)) return false;
            foreach (var part in effectTarget.Split(','))
                if (part == unitId || part == armorClass) return true;
            return false;
        }
    }

    [Serializable] public class ZoneDef { public string id, name; public float centerX, centerZ, halfSize; }
    [Serializable] public class ResourceNodeDef { public string type; public float x, z; public int amount; }
    [Serializable] public class SpawnDef { public int playerIndex; public float x, z; public string zone; }

    /// <summary>
    /// The map: rules that never change (population cap, gathering) and the generator's settings come from map.json; `zones`,
    /// `resourceNodes` and `spawns` are FILLED IN by <see cref="MapGenerator"/> for the chosen preset and seed (and are absent from the file).
    /// </summary>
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
        // generator settings (map.json)
        public string defaultPreset;
        public MapPresetDef[] presets;
        public ResourcePlanDef[] resourcePlan;
        public VillageDef village;
        public ColonyDef colony;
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
        public string currencyName, currencyShortName;
        [NonSerialized] public int index;
    }
}
