using System;
using UnityEngine;

namespace Zvezda
{
    [Serializable] class ResourceFile { public ResourceDef[] resources; }
    [Serializable] class FactionFile { public FactionDef[] factions; }
    [Serializable] class UnitFile { public UnitDef[] units; }
    [Serializable] class BuildingFile { public BuildingDef[] buildings; }
    [Serializable] class TechFile { public TechDef[] technologies; }
    [Serializable] class ZoneFile { public ZoneNameDef[] zones; }

    /// <summary>
    /// Balance data, loaded from Resources/GameData/*.json into a pure GameCatalog (Sim assembly). The AI stack reads the
    /// very same files (cost estimation, whitelists, generated contract, RAG index), so the knowledge base cannot drift
    /// from the game. This class is only the Unity side: reading the files and the Vector3 helpers.
    /// </summary>
    public static class GameDatabase
    {
        public static GameCatalog Catalog { get; private set; }

        public static ResourceDef[] ResourceDefs { get { EnsureLoaded(); return Catalog.Resources; } }
        public static FactionDef[] Factions { get { EnsureLoaded(); return Catalog.Factions; } }
        public static UnitDef[] Units { get { EnsureLoaded(); return Catalog.Units; } }
        public static BuildingDef[] Buildings { get { EnsureLoaded(); return Catalog.Buildings; } }
        public static TechDef[] Techs { get { EnsureLoaded(); return Catalog.Techs; } }
        public static MapDef Map { get { EnsureLoaded(); return Catalog.Map; } }
        public static string[] ResourceIds { get { EnsureLoaded(); return Catalog.ResourceIds; } }
        public static int ResourceCount { get { EnsureLoaded(); return Catalog.ResourceCount; } }

        public static void EnsureLoaded()
        {
            if (Catalog != null) return;
            Catalog = new GameCatalog(
                JsonUtility.FromJson<ResourceFile>(Text("resources")).resources,
                JsonUtility.FromJson<FactionFile>(Text("factions")).factions,
                JsonUtility.FromJson<UnitFile>(Text("units")).units,
                JsonUtility.FromJson<BuildingFile>(Text("buildings")).buildings,
                JsonUtility.FromJson<TechFile>(Text("technologies")).technologies,
                JsonUtility.FromJson<MapDef>(Text("map")),
                JsonUtility.FromJson<ZoneFile>(Text("zones")).zones,
                JsonUtility.FromJson<TradeDef>(Text("trade")),
                LoadMissions());
        }

        static MissionFile[] LoadMissions()
        {
            var list = new System.Collections.Generic.List<MissionFile>();
            foreach (var asset in Resources.LoadAll<TextAsset>("GameData/missions")) list.Add(JsonUtility.FromJson<MissionFile>(asset.text));
            return list.ToArray();
        }

        static string Text(string name)
        {
            var asset = Resources.Load<TextAsset>("GameData/" + name);
            if (asset == null) throw new InvalidOperationException("Missing Resources/GameData/" + name + ".json");
            return asset.text;
        }

        public static FactionDef FactionAt(int index) { EnsureLoaded(); return Catalog.FactionAt(index); }
        public static UnitDef Unit(string id) { EnsureLoaded(); return Catalog.Unit(id); }
        public static BuildingDef Building(string id) { EnsureLoaded(); return Catalog.Building(id); }
        public static TechDef Tech(string id) { EnsureLoaded(); return Catalog.Tech(id); }
        public static UnitDef UnitAt(int index) { EnsureLoaded(); return Catalog.UnitAt(index); }
        public static BuildingDef BuildingAt(int index) { EnsureLoaded(); return Catalog.BuildingAt(index); }
        public static TechDef TechAt(int index) { EnsureLoaded(); return Catalog.TechAt(index); }

        public static int ResourceIndex(string id) { EnsureLoaded(); return Catalog.ResourceIndex(id); }

        public static ZoneDef ZoneAt(Vector3 p) { EnsureLoaded(); return Catalog.ZoneAt(p.x, p.z); }
        public static ZoneDef Zone(string id) { EnsureLoaded(); return Catalog.Zone(id); }

        public static float HalfMap => Map.mapSize * 0.5f;
    }
}
