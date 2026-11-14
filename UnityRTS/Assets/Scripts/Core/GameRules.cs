using UnityEngine;

namespace Zvezda
{
    /// <summary>Running stockpile used while checking one or several purchases in sequence.</summary>
    public class Budget
    {
        public int steel, coal, oil, popFree;

        public static Budget From(PlayerAgent p)
        {
            return new Budget { steel = p.Steel, coal = p.Coal, oil = p.Oil, popFree = p.PopCap - p.Pop };
        }

        public bool CanAfford(Cost c) => c.steel <= steel && c.coal <= coal && c.oil <= oil;
        public void Spend(Cost c) { steel -= c.steel; coal -= c.coal; oil -= c.oil; }
    }

    /// <summary>
    /// The deterministic game rules. Used by three callers so they can never disagree:
    ///  - the UI (to grey out buttons),
    ///  - GameActionValidator (re-checking an approved AI plan against the live state),
    ///  - CommandProcessor on the host (the authority; the final word).
    /// A null return value means "legal"; otherwise the string is the rejection reason.
    /// </summary>
    public static class GameRules
    {
        public const int MaxQueue = 8;
        public const int MaxTrainCount = 20;

        public static bool HasCompletedBuilding(int owner, string buildingId)
        {
            foreach (var b in World.Buildings)
                if (b.Alive && b.OwnerIndex == owner && b.Completed && b.Def.id == buildingId) return true;
            return false;
        }

        public static bool HasTech(PlayerAgent p, string techId)
        {
            if (string.IsNullOrEmpty(techId)) return true;
            var t = GameDatabase.Tech(techId);
            return t != null && (p.TechMask & (1 << t.index)) != 0;
        }

        public static bool IsResearching(int owner, int techIndex)
        {
            foreach (var b in World.Buildings)
                if (b.Alive && b.OwnerIndex == owner && b.ResearchTech == techIndex) return true;
            return false;
        }

        public static string CheckTrain(PlayerAgent p, Budget budget, UnitDef unit, int count)
        {
            if (unit == null) return "Unknown unit type";
            if (count < 1 || count > MaxTrainCount) return "Invalid count";
            if (!HasCompletedBuilding(p.PlayerIndex, unit.trainedAt)) return "Required building missing: " + unit.trainedAt;
            if (!HasTech(p, unit.requiresTech)) return "Required technology missing: " + unit.requiresTech;
            if (!budget.CanAfford(unit.cost.Times(count))) return "Insufficient resources";
            if (unit.population * count > budget.popFree) return "Population cap exceeded";
            return null;
        }

        public static string CheckBuild(PlayerAgent p, Budget budget, BuildingDef building)
        {
            if (building == null) return "Unknown building type";
            if (!building.buildable) return "Building type is not buildable";
            if (!string.IsNullOrEmpty(building.requiresBuilding) && !HasCompletedBuilding(p.PlayerIndex, building.requiresBuilding))
                return "Required building missing: " + building.requiresBuilding;
            if (!budget.CanAfford(building.cost)) return "Insufficient resources";
            return null;
        }

        public static string CheckResearch(PlayerAgent p, Budget budget, TechDef tech)
        {
            if (tech == null) return "Unknown technology";
            if (!HasCompletedBuilding(p.PlayerIndex, tech.researchedAt)) return "Required building missing: " + tech.researchedAt;
            if (HasTech(p, tech.id)) return "Technology already researched";
            if (IsResearching(p.PlayerIndex, tech.index)) return "Technology already being researched";
            if (!HasTech(p, tech.requiresTech)) return "Required technology missing: " + tech.requiresTech;
            if (!budget.CanAfford(tech.cost)) return "Insufficient resources";
            return null;
        }

        // ---- technology effects -------------------------------------------------------------
        static float Effect(PlayerAgent p, string effectType, string unitId, string armorClass)
        {
            float total = 0f;
            if (p == null) return total;
            foreach (var t in GameDatabase.Techs)
            {
                if (t.effectType != effectType || (p.TechMask & (1 << t.index)) == 0) continue;
                if (t.effectTarget == unitId || t.effectTarget == armorClass) total += t.effectValue;
            }
            return total;
        }

        public static float HpMultiplier(PlayerAgent p, UnitDef u) => 1f + Effect(p, "hp_bonus", u.id, u.armorClass);
        public static float DamageMultiplier(PlayerAgent p, UnitDef u) => 1f + Effect(p, "damage_bonus", u.id, u.armorClass);
        public static float GatherMultiplier(PlayerAgent p, UnitDef u) => 1f + Effect(p, "gather_rate", u.id, u.armorClass);

        public static float ArmorBonus(UnitDef attacker, string targetArmorClass)
        {
            if (attacker.bonuses != null)
                foreach (var b in attacker.bonuses)
                    if (b.vs == targetArmorClass) return b.multiplier;
            return 1f;
        }

        public static float ComputeDamage(UnitDef attacker, PlayerAgent owner, Entity target)
        {
            return Mathf.Max(1f, attacker.damage * ArmorBonus(attacker, target.ArmorClass) * DamageMultiplier(owner, attacker));
        }
    }
}
