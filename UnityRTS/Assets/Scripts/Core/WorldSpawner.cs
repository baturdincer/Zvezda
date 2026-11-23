using Fusion;
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// HOST-ONLY factory. Only the state authority may create networked objects; everything in the
    /// match is spawned through these methods.
    /// </summary>
    public static class WorldSpawner
    {
        // Prefabs are created by the editor menu "Zvezda > Setup Project" (see Assets/Editor).
        const string Folder = "Net/";
        static NetworkObject unitPrefab, buildingPrefab, nodePrefab, playerPrefab, matchPrefab, villagePrefab, colonyPrefab, marketPrefab;

        static NetworkObject Load(ref NetworkObject cache, string name)
        {
            if (cache == null) cache = Resources.Load<NetworkObject>(Folder + name);
            if (cache == null) Debug.LogError("Missing prefab Resources/" + Folder + name + ". Run the menu Zvezda > Setup Project.");
            return cache;
        }

        public static bool PrefabsPresent()
        {
            return Load(ref unitPrefab, "Unit") != null && Load(ref buildingPrefab, "Building") != null &&
                   Load(ref nodePrefab, "ResourceNode") != null && Load(ref playerPrefab, "PlayerAgent") != null &&
                   Load(ref matchPrefab, "MatchState") != null && Load(ref villagePrefab, "Village") != null && Load(ref colonyPrefab, "TradeColony") != null && Load(ref marketPrefab, "Market") != null;
        }

        /// <summary>
        /// Host: chooses and puts in use the map of this match (preset and seed from the room, or the single-player seed), tells the clients through
        /// MatchState, and spawns the deposits, the neutral villages and the trade colonies of that map.
        /// </summary>
        public static void SpawnMatch(NetworkRunner runner)
        {
            GameDatabase.EnsureLoaded();
            var net = ZvezdaNetwork.Instance;
            int preset = net != null ? net.ChosenMapPreset() : MapRuntime.PresetIndex(null);
            int seed = MapRuntime.ChooseSeed(net != null ? net.ChosenMapSeed() : 0);
            int players = Mathf.Clamp(net != null ? net.PlayersForMap() : 2, 2, GameLimits.MaxPlayers);
            MapRuntime.Use(preset, seed, players);
            runner.Spawn(Load(ref matchPrefab, "MatchState"), Vector3.zero, Quaternion.identity, null, (r, obj) =>
            {
                var m = obj.GetComponent<MatchState>();
                m.Phase = MatchState.PhaseWaiting; m.WinnerIndex = -1; m.GameTime = 0f;
                m.MapPreset = preset; m.MapSeed = seed; m.MapPlayers = players;       // the clients generate the same map from these
            });
            if (GameDatabase.Catalog.Trade != null) runner.Spawn(Load(ref marketPrefab, "Market"), Vector3.zero, Quaternion.identity, null, (r, obj) => { });       // prices, quotas
            foreach (var n in GameDatabase.Map.resourceNodes)
            {
                int type = GameDatabase.ResourceIndex(n.type);
                if (type < 0) { Debug.LogError("map: resource node of unknown resource '" + n.type + "'"); continue; }
                int id = World.NextEntityId++;
                int amount = n.amount;
                var nodePos = new Vector3(n.x, 0f, n.z);
                runner.Spawn(Load(ref nodePrefab, "ResourceNode"), nodePos, Quaternion.identity, null,
                    (r, obj) => obj.GetComponent<ResourceNode>().Init(id, type, amount, nodePos));
            }
            var generated = GameDatabase.Catalog.Generated;
            for (int i = 0; i < generated.Villages.Length; i++)
            {
                int id = World.NextEntityId++, spot = i;
                var pos = new Vector3(generated.Villages[i].X, 0f, generated.Villages[i].Z);
                runner.Spawn(Load(ref villagePrefab, "Village"), pos, Quaternion.identity, null, (r, obj) => obj.GetComponent<Village>().Init(id, spot, pos));
            }
            for (int i = 0; i < generated.Colonies.Length; i++)
            {
                int id = World.NextEntityId++, spot = i;
                var pos = new Vector3(generated.Colonies[i].X, 0f, generated.Colonies[i].Z);
                runner.Spawn(Load(ref colonyPrefab, "TradeColony"), pos, Quaternion.identity, null, (r, obj) => obj.GetComponent<TradeColony>().Init(id, spot, pos));
            }
        }

        public static PlayerAgent SpawnPlayer(NetworkRunner runner, PlayerRef player, int index)
        {
            var start = GameDatabase.Catalog.StartingResources();
            var obj = runner.Spawn(Load(ref playerPrefab, "PlayerAgent"), Vector3.zero, Quaternion.identity, player, (r, o) =>
            {
                var p = o.GetComponent<PlayerAgent>();
                p.PlayerIndex = index; p.SetStock(start);
                p.Defeated = 0; p.Pop = 0; p.PopCap = 0;   // researched-technology bits start cleared (networked arrays start zeroed)
            });

            return obj.GetComponent<PlayerAgent>();
        }

        /// <summary>
        /// Host (or single player): the computer opponent's player object. It has no input authority, so no RPC can ever
        /// speak for it; its commands are executed by the BotController through CommandProcessor, like any player's.
        /// </summary>
        public static PlayerAgent SpawnBot(NetworkRunner runner, int index, int factionIndex)
        {
            var start = GameDatabase.Catalog.StartingResources();
            var obj = runner.Spawn(Load(ref playerPrefab, "PlayerAgent"), Vector3.zero, Quaternion.identity, (PlayerRef?)null, (r, o) =>
            {
                var p = o.GetComponent<PlayerAgent>();
                p.PlayerIndex = index; p.SetStock(start);
                p.Defeated = 0; p.Pop = 0; p.PopCap = 0;
                p.FactionIndex = factionIndex; p.Ready = 1; p.IsBot = 1;
            });
            return obj.GetComponent<PlayerAgent>();
        }

        /// <summary>
        /// Host: places what the player's bloc starts with (factions.json: start.buildings and start.units) at the
        /// player's spawn point. Called when the match begins, after every player has chosen a bloc.
        /// </summary>
        public static void SpawnStartingForces(NetworkRunner runner, PlayerAgent agent)
        {
            var faction = agent.Faction ?? GameDatabase.FactionAt(0);
            int index = agent.PlayerIndex;
            SpawnDef spawn = GameDatabase.Map.spawns[index % GameDatabase.Map.spawns.Length];
            Vector3 basePos = GridMap.ToWorldSnap(new Vector3(spawn.x, 0f, spawn.z));
            Vector3 toCenter = (-basePos).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, toCenter);

            // the capital stands on the spawn point; further starting buildings beside it
            var buildings = new System.Collections.Generic.List<string>(faction.start.buildings);
            buildings.Remove(faction.capitalBuilding);
            buildings.Insert(0, faction.capitalBuilding);
            for (int i = 0; i < buildings.Count; i++)
            {
                var def = GameDatabase.Building(buildings[i]);
                Vector3 pos = i == 0 ? basePos : GridMap.NearestFree(basePos + side * (8f * i));
                SpawnBuilding(runner, def, index, pos, true);
            }

            int total = 0;
            foreach (var u in faction.start.units) total += u.count;
            int n = 0;
            foreach (var u in faction.start.units)
            {
                var def = GameDatabase.Unit(u.id);
                for (int k = 0; k < u.count; k++, n++)
                    SpawnUnit(runner, def, index, basePos + toCenter * 4.5f + side * ((n - (total - 1) * 0.5f) * 1.4f));
            }
        }

        public static UnitEntity SpawnUnit(NetworkRunner runner, UnitDef def, int owner, Vector3 pos)
        {
            int id = World.NextEntityId++;
            pos.y = 0f;
            var obj = runner.Spawn(Load(ref unitPrefab, "Unit"), pos, Quaternion.identity, null,
                (r, o) => o.GetComponent<UnitEntity>().Init(id, def, owner, pos));
            return obj.GetComponent<UnitEntity>();
        }

        public static BuildingEntity SpawnBuilding(NetworkRunner runner, BuildingDef def, int owner, Vector3 pos, bool completed)
        {
            int id = World.NextEntityId++;
            pos.y = 0f;
            var obj = runner.Spawn(Load(ref buildingPrefab, "Building"), pos, Quaternion.identity, null,
                (r, o) => o.GetComponent<BuildingEntity>().Init(id, def, owner, pos, completed));
            GridMap.MarkDirty();
            return obj.GetComponent<BuildingEntity>();
        }
    }
}
