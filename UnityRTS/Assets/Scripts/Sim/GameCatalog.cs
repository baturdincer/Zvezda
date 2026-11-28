using System;
using System.Collections.Generic;

namespace Zvezda
{
    /// <summary>
    /// The loaded game data with its lookups: resources, units, buildings, technologies and the map. Pure C# (no Unity):
    /// the game fills it from the JSON files through JsonUtility, the Sim tests through System.Text.Json, and both see
    /// the same rules. Indexes are positions in the JSON lists and are what the network state stores.
    /// </summary>
    public sealed class GameCatalog
    {
        public readonly ResourceDef[] Resources;
        public readonly FactionDef[] Factions;
        public readonly UnitDef[] Units;
        public readonly BuildingDef[] Buildings;
        public readonly TechDef[] Techs;
        /// <summary>The active map: the rules and settings of map.json plus the zones, deposits and spawn points of the generated map in use.</summary>
        public MapDef Map { get; private set; }
        /// <summary>The generated map in use (villages, colonies, obstacles ...). Until a match chooses one, the default preset with seed 1.</summary>
        public GeneratedMap Generated { get; private set; }
        /// <summary>Bumped whenever another map is put in use, so the ground, grid and fog know to rebuild.</summary>
        public int MapVersion { get; private set; }
        public readonly ZoneNameDef[] ZoneNames;
        /// <summary>Markets, colony kinds and caravans (trade.json); null when the data has no trade file.</summary>
        public readonly TradeBook Trade;
        /// <summary>The mission tree of each bloc (missions/{bloc}.json); empty when the data has none.</summary>
        public readonly MissionTree[] MissionTrees;
        readonly MapDef mapSettings;
        public readonly string[] ResourceIds;

        readonly Dictionary<string, int> resourceIndex = new Dictionary<string, int>();
        readonly Dictionary<string, FactionDef> factionById = new Dictionary<string, FactionDef>();
        readonly Dictionary<string, UnitDef> unitById = new Dictionary<string, UnitDef>();
        readonly Dictionary<string, BuildingDef> buildingById = new Dictionary<string, BuildingDef>();
        readonly Dictionary<string, TechDef> techById = new Dictionary<string, TechDef>();

        public GameCatalog(ResourceDef[] resources, FactionDef[] factions, UnitDef[] units, BuildingDef[] buildings, TechDef[] techs, MapDef map, ZoneNameDef[] zoneNames = null, TradeDef trade = null, MissionFile[] missions = null)
        {
            if (factions == null || factions.Length < 1) throw new InvalidOperationException("factions.json lists no faction");
            if (resources == null || resources.Length < 1) throw new InvalidOperationException("resources.json lists no resource");
            if (resources.Length > GameLimits.MaxResources)
                throw new InvalidOperationException("resources.json lists " + resources.Length + " resources; the network state holds " + GameLimits.MaxResources + " (GameLimits.MaxResources)");
            if (techs.Length > GameLimits.MaxTechnologies)
                throw new InvalidOperationException(techs.Length + " technologies; the network state holds " + GameLimits.MaxTechnologies + " (GameLimits.TechWords)");
            Resources = resources; Factions = factions; Units = units; Buildings = buildings; Techs = techs;
            mapSettings = map; ZoneNames = zoneNames;
            UseMap(map.defaultPreset, 1, 2);
            ResourceIds = new string[resources.Length];
            for (int i = 0; i < resources.Length; i++)
            {
                resources[i].index = i; ResourceIds[i] = resources[i].id; resourceIndex[resources[i].id] = i;
            }
            for (int i = 0; i < units.Length; i++)
            {
                units[i].index = i; unitById[units[i].id] = units[i];
                units[i].CostSet = ResourceSet.From(units[i].cost, resources.Length, ResourceIndex, "unit " + units[i].id);
            }
            for (int i = 0; i < buildings.Length; i++)
            {
                buildings[i].index = i; buildingById[buildings[i].id] = buildings[i];
                buildings[i].CostSet = ResourceSet.From(buildings[i].cost, resources.Length, ResourceIndex, "building " + buildings[i].id);
                if (buildings[i].produces != null)
                    foreach (var p in buildings[i].produces)
                        if (ResourceIndex(p.resource) < 0) throw new InvalidOperationException("building " + buildings[i].id + ": produces unknown resource '" + p.resource + "'");
            }
            for (int i = 0; i < factions.Length; i++)
            {
                var f = factions[i];
                f.index = i; factionById[f.id] = f;
                if (Building(f.capitalBuilding) == null) throw new InvalidOperationException("faction " + f.id + ": capital building '" + f.capitalBuilding + "' does not exist");
                if (Unit(f.workerUnit) == null) throw new InvalidOperationException("faction " + f.id + ": worker unit '" + f.workerUnit + "' does not exist");
                foreach (var b in f.start.buildings) if (Building(b) == null) throw new InvalidOperationException("faction " + f.id + ": starting building '" + b + "' does not exist");
                foreach (var u in f.start.units) if (Unit(u.id) == null) throw new InvalidOperationException("faction " + f.id + ": starting unit '" + u.id + "' does not exist");
            }
            for (int i = 0; i < techs.Length; i++)
            {
                techs[i].index = i; techById[techs[i].id] = techs[i];
                techs[i].CostSet = ResourceSet.From(techs[i].cost, resources.Length, ResourceIndex, "technology " + techs[i].id);
            }
            if (trade != null) Trade = new TradeBook(trade, this);
            var trees = new List<MissionTree>();
            if (missions != null) foreach (var f in missions) trees.Add(new MissionTree(f, this));
            MissionTrees = trees.ToArray();
        }

        /// <summary>Puts another generated map in use (a match: the preset and seed of the room, the number of players).</summary>
        public GeneratedMap UseMap(string presetId, int seed, int players)
        {
            Generated = MapGenerator.Generate(mapSettings, ZoneNames, presetId, seed, players);
            Map = Generated.ToMapDef(mapSettings);
            MapVersion++;
            return Generated;
        }

        public MapPresetDef Preset(string id) => MapGenerator.FindPreset(mapSettings, id);
        public MapPresetDef[] Presets => mapSettings.presets;

        public int ResourceCount => Resources.Length;
        public int ResourceIndex(string id) => id != null && resourceIndex.TryGetValue(id, out int i) ? i : -1;

        public FactionDef Faction(string id) => id != null && factionById.TryGetValue(id, out var d) ? d : null;
        public FactionDef FactionAt(int index) => index >= 0 && index < Factions.Length ? Factions[index] : null;
        public int FactionIndex(string id) => Faction(id)?.index ?? -1;

        public UnitDef Unit(string id) => id != null && unitById.TryGetValue(id, out var d) ? d : null;
        public BuildingDef Building(string id) => id != null && buildingById.TryGetValue(id, out var d) ? d : null;
        public TechDef Tech(string id) => id != null && techById.TryGetValue(id, out var d) ? d : null;
        public UnitDef UnitAt(int index) => index >= 0 && index < Units.Length ? Units[index] : null;
        public BuildingDef BuildingAt(int index) => index >= 0 && index < Buildings.Length ? Buildings[index] : null;
        public TechDef TechAt(int index) => index >= 0 && index < Techs.Length ? Techs[index] : null;

        /// <summary>The mission tree of a bloc (by bloc id), or null when it has none.</summary>
        public MissionTree MissionTreeOf(string factionId)
        {
            foreach (var t in MissionTrees) if (t.FactionId == factionId) return t;
            return null;
        }

        public ZoneDef Zone(string id)
        {
            foreach (var z in Map.zones) if (z.id == id) return z;
            return null;
        }

        public ZoneDef ZoneAt(float x, float z)
        {
            ZoneDef best = null; float bestD = float.MaxValue;
            foreach (var zone in Map.zones)
            {
                float d = Math.Max(Math.Abs(x - zone.centerX), Math.Abs(z - zone.centerZ));
                if (d < bestD) { bestD = d; best = zone; }
            }
            return best;
        }

        public ResourceSet NewResourceSet() => new ResourceSet(Resources.Length);

        /// <summary>What every player owns when the match starts: the startingAmount of each resource.</summary>
        public ResourceSet StartingResources()
        {
            var set = new ResourceSet(Resources.Length);
            for (int i = 0; i < Resources.Length; i++) set[i] = Resources[i].startingAmount;
            return set;
        }

        /// <summary>The building every player starts with and loses the match without: the first headquarters that cannot be built.</summary>
        public BuildingDef StartingBuilding()
        {
            foreach (var b in Buildings) if (b.IsHeadquarters && !b.buildable) return b;
            foreach (var b in Buildings) if (!b.buildable) return b;
            return null;
        }

        /// <summary>The headquarters of a bloc (factions.json `capitalBuilding`); the first starting building when the bloc is unknown.</summary>
        public BuildingDef CapitalOf(FactionDef faction) => faction != null ? Building(faction.capitalBuilding) ?? StartingBuilding() : StartingBuilding();

        /// <summary>The worker that players start with: the first unit with the role "worker" trained at the starting building.</summary>
        public UnitDef StartingWorker()
        {
            var home = StartingBuilding();
            UnitDef any = null;
            foreach (var u in Units)
            {
                if (!u.IsWorker) continue;
                if (home != null && u.trainedAt == home.id) return u;
                if (any == null) any = u;
            }
            return any;
        }

        public string Describe(ResourceSet cost) => cost.Describe(ResourceIds);

        /// <summary>What a resource is called for a player of this bloc: the currency is the bloc's own (Ruble, Dollar), the rest are shared.</summary>
        public string ResourceName(int resource, FactionDef faction = null)
        {
            var r = Resources[resource];
            return r.IsTradeOnly && faction != null && !string.IsNullOrEmpty(faction.currencyName) ? faction.currencyName : r.name;
        }

        public string ResourceShortName(int resource, FactionDef faction = null)
        {
            var r = Resources[resource];
            return r.IsTradeOnly && faction != null && !string.IsNullOrEmpty(faction.currencyShortName) ? faction.currencyShortName : r.shortName;
        }

        /// <summary>"120 steel, 80 coal, 50 Ruble" in resource order, with the bloc's currency name, or "free".</summary>
        public string Describe(ResourceSet cost, FactionDef faction)
        {
            var names = new string[Resources.Length];
            for (int i = 0; i < names.Length; i++)
                names[i] = Resources[i].IsTradeOnly ? ResourceName(i, faction) : Resources[i].id.Replace('_', ' ');     // "rare metals", "Ruble"
            return cost.Describe(names);
        }

        /// <summary>Buildings that make a resource by themselves (farms for grain, a tax office for currency).</summary>
        public System.Collections.Generic.List<BuildingDef> ProducersOf(int resource)
        {
            var list = new System.Collections.Generic.List<BuildingDef>();
            foreach (var b in Buildings)
            {
                if (b.produces == null) continue;
                foreach (var p in b.produces) if (ResourceIndex(p.resource) == resource) { list.Add(b); break; }
            }
            return list;
        }

        /// <summary>Resources a worker can be put to work on: gathered from deposits or produced in a building (never the trade-only currency).</summary>
        public bool IsWorkable(int resource) => resource >= 0 && resource < Resources.Length && !Resources[resource].IsTradeOnly;
    }
}
