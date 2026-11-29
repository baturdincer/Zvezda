using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// HOST-ONLY glue between the match and the pure <see cref="MissionHub"/>. It implements what the missions ask of the match (owned counts, zones held, rewards),
    /// feeds the hub the events the host sees (a building finished, a unit trained, goods gathered, a kill, a trade profit ...), advances time, and mirrors every
    /// player's state into the player's networked arrays so the owner's screen can show it. Clients never run it.
    /// </summary>
    public static class MissionSystem
    {
        public static MissionHub Hub { get; private set; }
        static readonly World_ world = new World_();

        public static void Begin()
        {
            Hub = null;
            GameDatabase.EnsureLoaded();
            World.Stats = new MatchStats(GameLimits.MaxPlayers, GameDatabase.Catalog.ResourceCount);
            if (GameDatabase.Catalog.MissionTrees.Length == 0) return;
            Hub = new MissionHub(GameDatabase.Catalog, world, GameLimits.MaxPlayers, p => World.Player(p)?.Faction?.id);
            foreach (var p in World.Players) if (p != null && p.IsSpawned) Publish(p.PlayerIndex);
        }

        public static void End() { Hub = null; }

        /// <summary>Called every host tick.</summary>
        public static void Tick(float now, float dt)
        {
            if (Hub == null) return;
            Hub.Tick(now, dt);
            if (Hub.Changed.Count == 0) return;
            foreach (int p in Hub.Changed.ToArray()) Publish(p);
            Hub.Changed.Clear();
        }

        static void Publish(int playerIndex)
        {
            var player = World.Player(playerIndex);
            var s = Hub?.StateOf(playerIndex);
            if (player == null || s == null) return;
            for (int i = 0; i < s.Status.Length; i++)
            {
                if (player.MissionStatus.Get(i) != s.Status[i]) player.MissionStatus.Set(i, s.Status[i]);
                if (player.MissionProgress.Get(i) != s.Progress[i]) player.MissionProgress.Set(i, s.Progress[i]);
                int started = Mathf.RoundToInt(s.StartedAt[i]);
                if (player.MissionStarted.Get(i) != started) player.MissionStarted.Set(i, started);
            }
        }

        // ---- commands -----------------------------------------------------------------------------------------------------------------
        public static string Activate(PlayerAgent player, int index)
        {
            if (Hub == null) return "Missions are not available";
            return Hub.Activate(player.PlayerIndex, index, World.Match != null ? World.Match.GameTime : 0f);
        }

        public static string Claim(PlayerAgent player, int index)
        {
            if (Hub == null) return "Missions are not available";
            string error = Hub.Claim(player.PlayerIndex, index);
            if (error == null) { RefreshHitPoints(player); World.Stats?.Claim(player.PlayerIndex); }
            return error;
        }

        /// <summary>A claimed hit-point modifier also applies to the units that already stand (like a researched technology does).</summary>
        static void RefreshHitPoints(PlayerAgent player)
        {
            foreach (var u in World.Units)
            {
                if (!u.Alive || u.OwnerIndex != player.PlayerIndex) continue;
                float ratio = u.Hp / u.MaxHp;
                u.MaxHp = u.Def.hp * GameRules.HpMultiplier(player, u.Def);
                u.Hp = u.MaxHp * ratio;
            }
        }

        // ---- events (host) ---------------------------------------------------------------------------------------------------------
        public static void Built(int owner, BuildingDef def) { World.Stats?.Build(owner); Hub?.Emit(new MissionEvent(owner, "build", 1, def.id, def.category)); }
        public static void Trained(int owner, UnitDef def) { World.Stats?.Train(owner); Hub?.Emit(new MissionEvent(owner, "train", 1, def.id, def.role, def.armorClass)); }
        public static void Gathered(int owner, int resource, int amount) { World.Stats?.Gather(owner, resource, amount); if (amount > 0) Hub?.Emit(new MissionEvent(owner, "gather_total", amount, GameDatabase.Catalog.Resources[resource].id)); }
        public static void Researched(int owner, TechDef tech) { Hub?.Emit(new MissionEvent(owner, "research", 1, tech.id)); }
        public static void VillageCaptured(int owner) { World.Stats?.Village(owner); Hub?.Emit(new MissionEvent(owner, "capture_village", 1, "any")); }
        public static void TradeProfit(int owner, int profit) { World.Stats?.Profit(owner, profit); if (profit > 0) Hub?.Emit(new MissionEvent(owner, "trade_profit", profit, "any")); }

        /// <summary>The killer's owner gets the credit for destroying an enemy unit or building (never for a neutral or an own one).</summary>
        public static void Killed(Entity killer, Entity victim)
        {
            if (killer == null || killer.OwnerIndex < 0 || victim.OwnerIndex < 0 || killer.OwnerIndex == victim.OwnerIndex) return;
            World.Stats?.Kill(killer.OwnerIndex);
            World.Player(killer.OwnerIndex)?.NotifyTrade("ENEMY_DESTROYED", victim.TypeId);          // the owner of the killer learns it: the AI snapshot counts these
            if (Hub == null) return;
            if (victim is UnitEntity u) Hub.Emit(new MissionEvent(killer.OwnerIndex, "kill", 1, u.Def.id, u.Def.armorClass, "unit", "any"));
            else if (victim is BuildingEntity b) Hub.Emit(new MissionEvent(killer.OwnerIndex, "kill", 1, b.Def.id, "building", b.Def.category, "any"));
        }

        public static float Modifier(int owner, string effectType, string unitId, string armorClass) => Hub != null ? Hub.Modifier(owner, effectType, unitId, armorClass) : 0f;

        // ---- the match as the missions see it ------------------------------------------------------------------------------------------
        sealed class World_ : IMissionWorld
        {
            public bool CentreReady(int player, string buildingId) => GameRules.HasCompletedBuilding(player, buildingId);
            public void AddResource(int player, int resource, int amount) { World.Player(player)?.AddResource(resource, amount); }
            public int Stock(int player, int resource) { var p = World.Player(player); return p != null ? p.Stock(resource) : 0; }
            public void GrantTech(int player, int tech)
            {
                var p = World.Player(player); var def = GameDatabase.TechAt(tech);
                if (p != null && def != null && !p.HasTech(tech)) p.CompleteTech(def);
            }
            public void Notify(int player, string type, string text) { World.Player(player)?.NotifyTrade(type, text); }

            public int Owned(int player, string target)
            {
                var catalog = GameDatabase.Catalog;
                int n = 0;
                if (target == "village") { foreach (var v in World.Villages) if (v.Alive && v.OwnerIndex == player) n++; return n; }
                if (target == "population") { var p = World.Player(player); return p != null ? p.Pop : 0; }
                var unitDef = catalog.Unit(target);
                var buildingDef = catalog.Building(target);
                foreach (var u in World.Units)
                {
                    if (!u.Alive || u.OwnerIndex != player) continue;
                    if (target == "army" ? u.IsMilitary : target == "caravan" ? u.IsCaravan : unitDef != null && u.Def.id == target) n++;
                }
                if (buildingDef != null)
                    foreach (var b in World.Buildings) if (b.Alive && b.OwnerIndex == player && b.Completed && b.Def.id == target) n++;
                return n;
            }

            public bool HoldingZone(int player, string zone)
            {
                int mine = 0;
                foreach (var u in World.Units)
                {
                    if (!u.Alive || GameDatabase.ZoneAt(u.transform.position).id != zone) continue;
                    if (u.OwnerIndex == player) { if (u.IsMilitary) mine++; }
                    else if (u.IsMilitary) return false;                       // an enemy soldier in the zone: not held
                }
                return mine >= 3;
            }
        }
    }
}
