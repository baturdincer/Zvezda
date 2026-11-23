using System;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Zvezda.MapGenTool
{
    /// <summary>dotnet run --project tools/mapgen -- [--preset large] [--seed 1] [--players 2] [--data DIR]  -> JSON on stdout.</summary>
    public static class Program
    {
        sealed class MapFile { public MapDef Map; }
        sealed class ZoneFile { public ZoneNameDef[] zones; }

        public static int Main(string[] args)
        {
            string preset = null, data = null; int seed = 1, players = 2;
            for (int i = 0; i < args.Length - 1; i += 2)
            {
                switch (args[i])
                {
                    case "--preset": preset = args[i + 1]; break;
                    case "--seed": seed = int.Parse(args[i + 1]); break;
                    case "--players": players = int.Parse(args[i + 1]); break;
                    case "--data": data = args[i + 1]; break;
                    default: Console.Error.WriteLine("unknown option " + args[i]); return 2;
                }
            }
            data ??= Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../UnityRTS/Assets/Resources/GameData"));
            var options = new JsonSerializerOptions { IncludeFields = true };
            var template = JsonSerializer.Deserialize<MapDef>(File.ReadAllText(Path.Combine(data, "map.json")), options);
            var zones = JsonSerializer.Deserialize<ZoneFile>(File.ReadAllText(Path.Combine(data, "zones.json")), options).zones;
            var m = MapGenerator.Generate(template, zones, preset, seed, players);
            var rows = new string[m.Size];
            for (int z = 0; z < m.Size; z++)
                rows[z] = new string(Enumerable.Range(0, m.Size).Select(x => (char)('0' + m.Obstacles[z * m.Size + x])).ToArray());
            var output = new
            {
                seed = m.Seed, size = m.Size, players = m.Players, preset = m.PresetId, warnings = m.Warnings,
                zones = m.Zones.Select(z => new { z.id, z.name, z.centerX, z.centerZ, z.halfSize }),
                spawns = m.Spawns.Select(s => new { s.playerIndex, s.x, s.z, s.zone }),
                nodes = m.Nodes.Select(n => new { n.type, n.x, n.z, n.amount }),
                villages = m.Villages.Select(v => new { v.Id, v.Orbit, v.X, v.Z, v.Zone }),
                colonies = m.Colonies.Select(v => new { v.Id, v.Orbit, v.X, v.Z, v.Zone }),
                rails = m.Rails.Select(r => new { r.X0, r.Z0, r.X1, r.Z1 }),
                obstacles = rows
            };
            Console.Out.Write(JsonSerializer.Serialize(output));
            return 0;
        }
    }
}
