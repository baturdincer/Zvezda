using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Zvezda;

namespace Zvezda.SimTests
{
    /// <summary>An IIntSlots over a plain array (what a Fusion NetworkArray is in the game).</summary>
    public sealed class ArraySlots : IIntSlots
    {
        readonly int[] data;
        public ArraySlots(int length) { data = new int[length]; }
        public int Length => data.Length;
        public int this[int index] { get => data[index]; set => data[index] = value; }
    }

    /// <summary>A rules world made of lists, to test the rules without a scene.</summary>
    public sealed class FakeWorld : IRulesWorld
    {
        public readonly HashSet<(int owner, string building)> Buildings = new HashSet<(int, string)>();
        public readonly HashSet<(int owner, int tech)> Techs = new HashSet<(int, int)>();
        public readonly HashSet<(int owner, int tech)> Researching = new HashSet<(int, int)>();
        public bool HasCompletedBuilding(int owner, string id) => Buildings.Contains((owner, id));
        public bool HasTech(int owner, int tech) => Techs.Contains((owner, tech));
        public bool IsResearching(int owner, int tech) => Researching.Contains((owner, tech));
        public string Faction;     // the bloc of every owner; null = the bloc filter is off
        public string FactionOf(int owner) => Faction;
    }

    /// <summary>Loads the real game data files the way the game does, and builds modified copies of them.</summary>
    public static class Data
    {
        public static readonly string Dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../UnityRTS/Assets/Resources/GameData"));
        static readonly JsonSerializerOptions Options = new JsonSerializerOptions { IncludeFields = true, PropertyNameCaseInsensitive = false };

        public static JsonObject ReadJson(string name) => JsonNode.Parse(File.ReadAllText(Path.Combine(Dir, name + ".json"))).AsObject();

        public sealed class Docs
        {
            public JsonObject Resources, Factions, Units, Buildings, Techs, Map, Zones, Trade;
            public readonly List<JsonObject> Missions = new List<JsonObject>();
        }

        public static Docs ReadAll()
        {
            var d = ReadAllBase();
            foreach (var f in Directory.GetFiles(Path.Combine(Dir, "missions"), "*.json").OrderBy(x => x)) d.Missions.Add(JsonNode.Parse(File.ReadAllText(f)).AsObject());
            return d;
        }

        static Docs ReadAllBase() => new Docs
        {
            Resources = ReadJson("resources"), Factions = ReadJson("factions"), Units = ReadJson("units"), Buildings = ReadJson("buildings"),
            Techs = ReadJson("technologies"), Map = ReadJson("map"), Zones = ReadJson("zones"), Trade = ReadJson("trade"),
        };

        sealed class ResourceFile { public ResourceDef[] resources; }
        sealed class FactionFile { public FactionDef[] factions; }
        sealed class UnitFile { public UnitDef[] units; }
        sealed class BuildingFile { public BuildingDef[] buildings; }
        sealed class TechFile { public TechDef[] technologies; }
        sealed class ZoneFile { public ZoneNameDef[] zones; }

        public static GameCatalog Build(Docs d) => new GameCatalog(
            JsonSerializer.Deserialize<ResourceFile>(d.Resources.ToJsonString(), Options).resources,
            JsonSerializer.Deserialize<FactionFile>(d.Factions.ToJsonString(), Options).factions,
            JsonSerializer.Deserialize<UnitFile>(d.Units.ToJsonString(), Options).units,
            JsonSerializer.Deserialize<BuildingFile>(d.Buildings.ToJsonString(), Options).buildings,
            JsonSerializer.Deserialize<TechFile>(d.Techs.ToJsonString(), Options).technologies,
            JsonSerializer.Deserialize<MapDef>(d.Map.ToJsonString(), Options),
            JsonSerializer.Deserialize<ZoneFile>(d.Zones.ToJsonString(), Options).zones,
            JsonSerializer.Deserialize<TradeDef>(d.Trade.ToJsonString(), Options),
            d.Missions.Select(m => JsonSerializer.Deserialize<MissionFile>(m.ToJsonString(), Options)).ToArray());

        public static GameCatalog Real() => Build(ReadAll());

        public static Zvezda.Bot.BotPersonality Bot(string id) =>
            JsonSerializer.Deserialize<Zvezda.Bot.BotPersonality>(File.ReadAllText(Path.Combine(Dir, "bots", id + ".json")), Options);

        // ---- modified copies ------------------------------------------------------------------
        public static void AddResource(Docs d, string id, int start)
        {
            d.Resources["resources"].AsArray().Add(new JsonObject { ["id"] = id, ["name"] = id, ["shortName"] = id.ToUpper(), ["color"] = "#c9a227", ["startingAmount"] = start, ["collect"] = "gather" });
        }

        static JsonObject Clone(JsonNode n) => JsonNode.Parse(n.ToJsonString()).AsObject();

        /// <summary>Adds n units trained at the first non-HQ production building, each costing `resource` and coal.</summary>
        public static List<string> AddUnits(Docs d, int n, string resource)
        {
            var units = d.Units["units"].AsArray();
            var template = units.First(u => (string)u["id"] == "red_guard");
            var foundry = d.Buildings["buildings"].AsArray().First(b => (string)b["id"] == "enlistment_office");
            var ids = new List<string>();
            for (int i = 0; i < n; i++)
            {
                var u = Clone(template);
                u["id"] = "extra_unit_" + i; u["name"] = "Extra Unit " + i; u["role"] = "line_infantry";
                u["cost"] = new JsonArray(new JsonObject { ["id"] = resource, ["amount"] = 10 + i }, new JsonObject { ["id"] = "coal", ["amount"] = 5 });
                units.Add(u);
                foundry["trains"].AsArray().Add(u["id"].ToString());
                ids.Add("extra_unit_" + i);
            }
            return ids;
        }

        /// <summary>Adds n technologies researched at the design bureau; every fourth starts a chain that requires the previous one.</summary>
        public static List<string> AddTechs(Docs d, int n)
        {
            var techs = d.Techs["technologies"].AsArray();
            var template = techs.First(t => (string)t["id"] == "ap_rounds");
            var bureau = d.Buildings["buildings"].AsArray().First(b => (string)b["id"] == "design_bureau");
            var ids = new List<string>();
            for (int i = 0; i < n; i++)
            {
                var t = Clone(template);
                t["id"] = "extra_tech_" + i; t["name"] = "Extra Tech " + i; t["requiresTech"] = i % 4 == 0 ? "" : "extra_tech_" + (i - 1);
                techs.Add(t);
                bureau["researches"].AsArray().Add(t["id"].ToString());
                ids.Add("extra_tech_" + i);
            }
            return ids;
        }
    }
}
