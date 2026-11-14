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
        static NetworkObject unitPrefab, buildingPrefab, nodePrefab, playerPrefab, matchPrefab;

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
                   Load(ref matchPrefab, "MatchState") != null;
        }

        public static void SpawnMatch(NetworkRunner runner)
        {
            runner.Spawn(Load(ref matchPrefab, "MatchState"), Vector3.zero, Quaternion.identity, null, (r, obj) =>
            {
                var m = obj.GetComponent<MatchState>();
                m.Phase = MatchState.PhaseWaiting; m.WinnerIndex = -1; m.GameTime = 0f;
            });
            GameDatabase.EnsureLoaded();
            foreach (var n in GameDatabase.Map.resourceNodes)
            {
                var type = (ResourceType)GameDatabase.ResourceIndex(n.type);
                int id = World.NextEntityId++;
                int amount = n.amount;
                var nodePos = new Vector3(n.x, 0f, n.z);
                runner.Spawn(Load(ref nodePrefab, "ResourceNode"), nodePos, Quaternion.identity, null,
                    (r, obj) => obj.GetComponent<ResourceNode>().Init(id, type, amount, nodePos));
            }
        }

        public static PlayerAgent SpawnPlayer(NetworkRunner runner, PlayerRef player, int index)
        {
            var start = GameDatabase.Map.startingResources;
            var obj = runner.Spawn(Load(ref playerPrefab, "PlayerAgent"), Vector3.zero, Quaternion.identity, player, (r, o) =>
            {
                var p = o.GetComponent<PlayerAgent>();
                p.PlayerIndex = index; p.Steel = start.steel; p.Coal = start.coal; p.Oil = start.oil;
                p.TechMask = 0; p.Defeated = 0; p.Pop = 0; p.PopCap = 0;
            });

            SpawnDef spawn = GameDatabase.Map.spawns[index % GameDatabase.Map.spawns.Length];
            Vector3 basePos = GridMap.ToWorldSnap(new Vector3(spawn.x, 0f, spawn.z));
            SpawnBuilding(runner, GameDatabase.Building("assembly"), index, basePos, true);
            var worker = GameDatabase.Unit("trudovik");
            Vector3 toCenter = (-basePos).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, toCenter);
            for (int i = 0; i < GameDatabase.Map.startingWorkers; i++)
                SpawnUnit(runner, worker, index, basePos + toCenter * 4.5f + side * ((i - 1.5f) * 1.4f));
            return obj.GetComponent<PlayerAgent>();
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
