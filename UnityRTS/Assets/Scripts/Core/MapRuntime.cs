using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// The map of the match in progress. The host chooses a preset and a seed (the room settings, or the seed typed for a single-player game),
    /// puts the generated map in use and tells the clients through <see cref="MatchState"/>; each client then generates THE SAME map from the same
    /// two numbers (pure integer code in Sim/Map), so neither the ground nor the obstacles ever travel over the network.
    /// Until a match picks one, the default preset with seed 1 is in use, so the lobby background and every lookup have a map.
    /// </summary>
    public static class MapRuntime
    {
        public static int Preset { get; private set; } = -1;
        public static int Seed { get; private set; } = -1;
        public static int Players { get; private set; } = 2;

        /// <summary>The index of a preset in map.json (the "Small / Standard / Large" of the room settings); the default one when unknown.</summary>
        public static int PresetIndex(string id)
        {
            var presets = GameDatabase.Catalog.Presets;
            for (int i = 0; i < presets.Length; i++) if (presets[i].id == id) return i;
            for (int i = 0; i < presets.Length; i++) if (presets[i].id == GameDatabase.Map.defaultPreset) return i;
            return 0;
        }

        public static GeneratedMap Current { get { GameDatabase.EnsureLoaded(); return GameDatabase.Catalog.Generated; } }

        /// <summary>Puts the map of (preset, seed, players) in use and rebuilds everything drawn from it. Does nothing if it already is.</summary>
        public static void Use(int preset, int seed, int players)
        {
            GameDatabase.EnsureLoaded();
            var presets = GameDatabase.Catalog.Presets;
            preset = Mathf.Clamp(preset, 0, presets.Length - 1);
            if (preset == Preset && seed == Seed && players == Players && Current != null) return;
            Preset = preset; Seed = seed; Players = players;
            GameDatabase.Catalog.UseMap(presets[preset].id, seed, players);
            GridMap.Reset();
            TerrainView.Rebuild();
        }

        /// <summary>A seed of 0 or less means "pick one": host and single player draw a random one once, so every client gets the same.</summary>
        public static int ChooseSeed(int requested) => requested > 0 ? requested : Random.Range(1, 999999);
    }
}
