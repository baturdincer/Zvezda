using System;
using System.Collections.Generic;
using UnityEngine;

namespace Zvezda
{
    public enum ResourceType { Steel = 0, Coal = 1, Oil = 2 }

    [Serializable]
    public class Cost
    {
        public int steel;
        public int coal;
        public int oil;

        public Cost Times(int n) => new Cost { steel = steel * n, coal = coal * n, oil = oil * n };
        public override string ToString()
        {
            var parts = new List<string>();
            if (steel > 0) parts.Add(steel + " steel");
            if (coal > 0) parts.Add(coal + " coal");
            if (oil > 0) parts.Add(oil + " oil");
            return parts.Count == 0 ? "free" : string.Join(", ", parts);
        }
    }

    [Serializable] public class DamageBonus { public string vs; public float multiplier; }

    [Serializable]
    public class UnitDef
    {
        public string id, name, role, armorClass;
        public Cost cost;
        public float hp, damage, range, cooldown, speed, sight;
        public int population;
        public float trainTime;
        public string trainedAt, requiresTech;
        public DamageBonus[] bonuses;
        public string[] strengths, weaknesses;
        public string description;
        [NonSerialized] public int index;
        public bool IsWorker => role == "worker";
    }

    [Serializable]
    public class BuildingDef
    {
        public string id, name;
        public Cost cost;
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
    }

    [Serializable]
    public class TechDef
    {
        public string id, name;
        public Cost cost;
        public float researchTime;
        public string researchedAt, requiresTech, effectType, effectTarget;
        public float effectValue;
        public string effect;
        [NonSerialized] public int index;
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
        public Cost startingResources;
        public int startingWorkers, maxPopulation, gatherAmount;
        public float gatherTime;
    }

    [Serializable] class UnitFile { public UnitDef[] units; }
    [Serializable] class BuildingFile { public BuildingDef[] buildings; }
    [Serializable] class TechFile { public TechDef[] technologies; }

    /// <summary>
    /// Balance data, loaded from Resources/GameData/*.json. The AI stack reads the very same files
    /// (cost estimation, whitelists, RAG index), so the knowledge base cannot drift from the game.
    /// </summary>
    public static class GameDatabase
    {
        public static UnitDef[] Units;
        public static BuildingDef[] Buildings;
        public static TechDef[] Techs;
        public static MapDef Map;
        public static readonly string[] ResourceIds = { "steel", "coal", "oil" };

        static readonly Dictionary<string, UnitDef> unitById = new Dictionary<string, UnitDef>();
        static readonly Dictionary<string, BuildingDef> buildingById = new Dictionary<string, BuildingDef>();
        static readonly Dictionary<string, TechDef> techById = new Dictionary<string, TechDef>();
        static bool loaded;

        public static void EnsureLoaded()
        {
            if (loaded) return;
            Units = JsonUtility.FromJson<UnitFile>(Text("units")).units;
            Buildings = JsonUtility.FromJson<BuildingFile>(Text("buildings")).buildings;
            Techs = JsonUtility.FromJson<TechFile>(Text("technologies")).technologies;
            Map = JsonUtility.FromJson<MapDef>(Text("map"));
            for (int i = 0; i < Units.Length; i++) { Units[i].index = i; unitById[Units[i].id] = Units[i]; }
            for (int i = 0; i < Buildings.Length; i++) { Buildings[i].index = i; buildingById[Buildings[i].id] = Buildings[i]; }
            for (int i = 0; i < Techs.Length; i++) { Techs[i].index = i; techById[Techs[i].id] = Techs[i]; }
            loaded = true;
        }

        static string Text(string name)
        {
            var asset = Resources.Load<TextAsset>("GameData/" + name);
            if (asset == null) throw new InvalidOperationException("Missing Resources/GameData/" + name + ".json");
            return asset.text;
        }

        public static UnitDef Unit(string id) { EnsureLoaded(); return id != null && unitById.TryGetValue(id, out var d) ? d : null; }
        public static BuildingDef Building(string id) { EnsureLoaded(); return id != null && buildingById.TryGetValue(id, out var d) ? d : null; }
        public static TechDef Tech(string id) { EnsureLoaded(); return id != null && techById.TryGetValue(id, out var d) ? d : null; }
        public static UnitDef UnitAt(int index) { EnsureLoaded(); return index >= 0 && index < Units.Length ? Units[index] : null; }
        public static BuildingDef BuildingAt(int index) { EnsureLoaded(); return index >= 0 && index < Buildings.Length ? Buildings[index] : null; }
        public static TechDef TechAt(int index) { EnsureLoaded(); return index >= 0 && index < Techs.Length ? Techs[index] : null; }

        public static int ResourceIndex(string id) => Array.IndexOf(ResourceIds, id);

        public static ZoneDef ZoneAt(Vector3 p)
        {
            EnsureLoaded();
            ZoneDef best = null; float bestD = float.MaxValue;
            foreach (var z in Map.zones)
            {
                float d = Mathf.Max(Mathf.Abs(p.x - z.centerX), Mathf.Abs(p.z - z.centerZ));
                if (d < bestD) { bestD = d; best = z; }
            }
            return best;
        }

        public static ZoneDef Zone(string id)
        {
            EnsureLoaded();
            foreach (var z in Map.zones) if (z.id == id) return z;
            return null;
        }

        public static float HalfMap => Map.mapSize * 0.5f;
    }
}
