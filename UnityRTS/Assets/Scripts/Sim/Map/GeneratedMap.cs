using System;
using System.Collections.Generic;

namespace Zvezda
{
    /// <summary>
    /// The result of <see cref="MapGenerator"/>: everything about one map that comes from a seed. Pure data, identical on every machine
    /// for the same (settings, seed, players). Cell (x, z) of the obstacle grid is the world square [x - Size/2, x - Size/2 + 1).
    /// </summary>
    public sealed class GeneratedMap
    {
        public const byte None = 0, Lake = 1, Rock = 2, Forest = 3;

        public int Seed, Size, Players;
        public string PresetId;
        public ZoneDef[] Zones;
        public SpawnDef[] Spawns;
        public ResourceNodeDef[] Nodes;
        public SettlementSpot[] Villages, Colonies;
        public RailSegment[] Rails;
        public byte[] Obstacles;
        public readonly List<string> Warnings = new List<string>();

        public float Half => Size * 0.5f;
        public int CellOf(float world) => (int)Math.Floor(world + Half);
        public float CenterOf(int cell) => cell - Half + 0.5f;
        public bool InBounds(int x, int z) => x >= 0 && z >= 0 && x < Size && z < Size;
        public byte ObstacleAt(int x, int z) => InBounds(x, z) ? Obstacles[z * Size + x] : (byte)Lake;
        public bool Blocked(int x, int z) => !InBounds(x, z) || Obstacles[z * Size + x] != None;

        /// <summary>A copy of the settings template (map.json) with the generated zones, deposits and spawn points filled in.</summary>
        public MapDef ToMapDef(MapDef template)
        {
            return new MapDef
            {
                mapSize = Size, cellSize = template.cellSize <= 0f ? 1f : template.cellSize,
                zones = Zones, resourceNodes = Nodes, spawns = Spawns,
                maxPopulation = template.maxPopulation, gatherAmount = template.gatherAmount, gatherTime = template.gatherTime,
                defaultPreset = template.defaultPreset, presets = template.presets, resourcePlan = template.resourcePlan,
                village = template.village, colony = template.colony
            };
        }

        public int CountObstacleCells(byte kind)
        {
            int n = 0;
            foreach (byte b in Obstacles) if (b == kind) n++;
            return n;
        }
    }
}
