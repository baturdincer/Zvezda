using System;

namespace Zvezda
{
    /// <summary>One size of map (map.json "presets"): how big, and how many neutral settlements and obstacles it gets.</summary>
    [Serializable]
    public class MapPresetDef
    {
        public string id, name;
        public int size = 192;
        public int villages = 6, colonies = 4;          // totals; the generator rounds down to a multiple of the number of players
        public int lakes = 2, rocks = 5, forests = 5;   // groups (each is repeated once per player, so the map stays fair)
    }

    /// <summary>
    /// One kind of deposit placement. `count` deposits per player at a distance of minDist..maxDist from the player's spawn (home),
    /// or `count` groups spread around the middle at minRing..maxRing of the half map size (shared; each group is repeated once
    /// per player). Distances are for a 96 map; with `scales` they grow with the map size.
    /// </summary>
    [Serializable]
    public class ResourceSlotDef
    {
        public int count = 1, amount = 1000;
        public float minDist, maxDist;
        public bool scales;
        public float minRing, maxRing;
    }

    [Serializable]
    public class ResourcePlanDef
    {
        public string type;
        public ResourceSlotDef[] home, shared;
    }

    /// <summary>The neutral village (map.json "village"): what it costs to take, what it yields, how it defends itself while neutral.</summary>
    [Serializable]
    public class VillageDef
    {
        public ResourceAmount[] tributeCost;
        public ResourceAmount[] yield;
        public float interval = 10f;                     // seconds between yields
        public float hp = 400f, sight = 9f, size = 3f;
        public float damage = 6f, range = 7f, cooldown = 1.2f;   // the neutral militia: fires at any unit in range while the village is neutral
        public float tributeRange = 9f;                  // a unit of the payer must be this close
        public float holdRange = 12f;                    // a village cannot be taken from its owner while one of his units is this close
    }

    [Serializable]
    public class ColonyDef
    {
        public float hp = 600f, sight = 10f, size = 3f;
    }

    /// <summary>One entry of zones.json: the name of the zone in column `col` (0 = west) and row `row` (0 = south) of the 5 x 5 grid.</summary>
    [Serializable]
    public class ZoneNameDef { public string id, name; public int col, row; }

    /// <summary>A place chosen by the generator for a village or a trade colony.</summary>
    public sealed class SettlementSpot
    {
        public int Id;                 // 0.. in generation order
        public int Orbit;              // villages/colonies of one orbit are the images of each other (one per player)
        public int Owner;              // for an orbit: the player whose side it was placed on first (0), only informative
        public float X, Z;
        public string Zone;
        public string Name;
    }

    /// <summary>A visual railway segment (never blocks anything).</summary>
    public sealed class RailSegment { public float X0, Z0, X1, Z1; }
}
