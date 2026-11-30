using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// Unity side of the game rules: reads the live world (buildings, the player's networked state) and hands it to
    /// the pure rules in the Sim assembly (<see cref="Rules"/>). The three callers - the UI, GameActionValidator and the
    /// host's CommandProcessor - go through here, so they can never disagree.
    /// A null return value means "legal"; otherwise the string is the rejection reason.
    /// </summary>
    public static class GameRules
    {
        public const int MaxQueue = Rules.MaxQueue;
        public const int MaxTrainCount = Rules.MaxTrainCount;

        sealed class LiveWorld : IRulesWorld
        {
            public bool HasCompletedBuilding(int owner, string buildingId) => GameRules.HasCompletedBuilding(owner, buildingId);
            public bool HasTech(int owner, int techIndex)
            {
                var p = World.Player(owner);
                return p != null && p.HasTech(techIndex);
            }
            public bool IsResearching(int owner, int techIndex) => GameRules.IsResearching(owner, techIndex);
            public string FactionOf(int owner) => World.Player(owner)?.Faction?.id;
            public float MissionEffect(int owner, string effectType, string unitId, string armorClass) => MissionSystem.Modifier(owner, effectType, unitId, armorClass);
        }

        static readonly IRulesWorld live = new LiveWorld();

        /// <summary>A copy of the player's stockpile and free population to run purchases against.</summary>
        public static Budget BudgetOf(PlayerAgent p) => new Budget(p.StockSet(), p.PopCap - p.Pop);

        public static bool HasCompletedBuilding(int owner, string buildingId)
        {
            foreach (var b in World.Buildings)
                if (b.Alive && b.OwnerIndex == owner && b.Completed && b.Def.id == buildingId) return true;
            return false;
        }

        public static bool HasTech(PlayerAgent p, string techId) => Rules.HasTech(GameDatabase.Catalog, live, p.PlayerIndex, techId);

        public static bool IsResearching(int owner, int techIndex)
        {
            foreach (var b in World.Buildings)
                if (b.Alive && b.OwnerIndex == owner && b.ResearchTech == techIndex) return true;
            return false;
        }

        public static string CheckTrain(PlayerAgent p, Budget budget, UnitDef unit, int count)
            => Rules.CheckTrain(GameDatabase.Catalog, live, p.PlayerIndex, budget, unit, count);

        public static string CheckBuild(PlayerAgent p, Budget budget, BuildingDef building)
            => Rules.CheckBuild(GameDatabase.Catalog, live, p.PlayerIndex, budget, building);

        public static string CheckResearch(PlayerAgent p, Budget budget, TechDef tech)
            => Rules.CheckResearch(GameDatabase.Catalog, live, p.PlayerIndex, budget, tech);

        /// <summary>The live match as a rules world (the AI plan validator wraps it in a PlannedWorld).</summary>
        public static IRulesWorld Live => live;

        // The same checks against another rules world: the AI plan validator passes a PlannedWorld, which also counts the buildings that earlier
        // actions of the same plan put up (phase 14, plans in two steps).
        public static string CheckTrain(PlayerAgent p, Budget budget, UnitDef unit, int count, IRulesWorld world)
            => Rules.CheckTrain(GameDatabase.Catalog, world, p.PlayerIndex, budget, unit, count);

        public static string CheckBuild(PlayerAgent p, Budget budget, BuildingDef building, IRulesWorld world)
            => Rules.CheckBuild(GameDatabase.Catalog, world, p.PlayerIndex, budget, building);

        public static string CheckResearch(PlayerAgent p, Budget budget, TechDef tech, IRulesWorld world)
            => Rules.CheckResearch(GameDatabase.Catalog, world, p.PlayerIndex, budget, tech);

        // ---- technology effects -------------------------------------------------------------
        static float Effect(PlayerAgent p, string effectType, UnitDef u)
            => p == null ? 0f : Rules.Effect(GameDatabase.Catalog, live, p.PlayerIndex, effectType, u.id, u.armorClass);

        public static float HpMultiplier(PlayerAgent p, UnitDef u) => 1f + Effect(p, "hp_bonus", u);
        public static float DamageMultiplier(PlayerAgent p, UnitDef u) => 1f + Effect(p, "damage_bonus", u);
        public static float GatherMultiplier(PlayerAgent p, UnitDef u) => 1f + Effect(p, "gather_rate", u);

        public static float ArmorBonus(UnitDef attacker, string targetArmorClass) => Rules.ArmorBonus(attacker, targetArmorClass);

        public static float ComputeDamage(UnitDef attacker, PlayerAgent owner, Entity target)
        {
            return Mathf.Max(1f, attacker.damage * ArmorBonus(attacker, target.ArmorClass) * DamageMultiplier(owner, attacker));
        }
    }
}
