using System;

namespace Zvezda
{
    /// <summary>What the rules need to know about the live match. The game implements it over the world; tests over a list.</summary>
    public interface IRulesWorld
    {
        bool HasCompletedBuilding(int owner, string buildingId);
        bool HasTech(int owner, int techIndex);
        bool IsResearching(int owner, int techIndex);
        /// <summary>The owner's bloc id; null = unknown, which turns the bloc filter off (default so older implementers keep working).</summary>
        string FactionOf(int owner) => null;
        /// <summary>Permanent modifiers earned by the owner's claimed missions (phase 11), added to the technology effects of the same type.</summary>
        float MissionEffect(int owner, string effectType, string unitId, string armorClass) => 0f;
    }

    /// <summary>
    /// The deterministic game rules, free of Unity. Used by three callers so they can never disagree: the UI (to grey
    /// out buttons), the AI plan validator (re-checking an approved plan against live state) and the host's command
    /// processor (the authority). A null result means "legal"; otherwise the string is the rejection reason.
    /// </summary>
    public static class Rules
    {
        public const int MaxQueue = GameLimits.MaxQueue;
        public const int MaxTrainCount = GameLimits.MaxTrainCount;

        public static bool HasTech(GameCatalog catalog, IRulesWorld world, int owner, string techId)
        {
            if (string.IsNullOrEmpty(techId)) return true;
            var t = catalog.Tech(techId);
            return t != null && world.HasTech(owner, t.index);
        }

        /// <summary>True when content marked for `contentFaction` ("any" or a bloc id) may be used by a player of `ownerFaction`.</summary>
        public static bool IsAvailable(string contentFaction, string ownerFaction)
            => string.IsNullOrEmpty(contentFaction) || contentFaction == "any" || ownerFaction == null || contentFaction == ownerFaction;

        public static string CheckTrain(GameCatalog catalog, IRulesWorld world, int owner, Budget budget, UnitDef unit, int count)
        {
            if (unit == null) return "Unknown unit type";
            if (count < 1 || count > MaxTrainCount) return "Invalid count";
            if (!IsAvailable(unit.faction, world.FactionOf(owner))) return "Not available to your bloc";
            if (!world.HasCompletedBuilding(owner, unit.trainedAt)) return "Required building missing: " + unit.trainedAt;
            if (!HasTech(catalog, world, owner, unit.requiresTech)) return "Required technology missing: " + unit.requiresTech;
            if (!budget.CanAfford(unit.CostSet.Times(count))) return "Insufficient resources";
            if (unit.population * count > budget.popFree) return "Population cap exceeded";
            return null;
        }

        public static string CheckBuild(GameCatalog catalog, IRulesWorld world, int owner, Budget budget, BuildingDef building)
        {
            if (building == null) return "Unknown building type";
            if (!building.buildable) return "Building type is not buildable";
            if (!IsAvailable(building.faction, world.FactionOf(owner))) return "Not available to your bloc";
            if (!string.IsNullOrEmpty(building.requiresBuilding) && !world.HasCompletedBuilding(owner, building.requiresBuilding))
                return "Required building missing: " + building.requiresBuilding;
            if (!budget.CanAfford(building.CostSet)) return "Insufficient resources";
            return null;
        }

        public static string CheckResearch(GameCatalog catalog, IRulesWorld world, int owner, Budget budget, TechDef tech)
        {
            if (tech == null) return "Unknown technology";
            if (!world.HasCompletedBuilding(owner, tech.researchedAt)) return "Required building missing: " + tech.researchedAt;
            if (!IsAvailable(tech.faction, world.FactionOf(owner))) return "Not available to your bloc";
            if (world.HasTech(owner, tech.index)) return "Technology already researched";
            if (world.IsResearching(owner, tech.index)) return "Technology already being researched";
            if (!HasTech(catalog, world, owner, tech.requiresTech)) return "Required technology missing: " + tech.requiresTech;
            if (!budget.CanAfford(tech.CostSet)) return "Insufficient resources";
            return null;
        }

        // ---- technology effects -------------------------------------------------------------
        /// <summary>Sum of the effectValue of the player's researched technologies of one effect type aimed at a unit or its armour class.</summary>
        public static float Effect(GameCatalog catalog, IRulesWorld world, int owner, string effectType, string unitId, string armorClass)
        {
            float total = 0f;
            foreach (var t in catalog.Techs)
            {
                if (t.effectType != effectType || !world.HasTech(owner, t.index)) continue;
                if (t.Targets(unitId, armorClass)) total += t.effectValue;
            }
            return total + world.MissionEffect(owner, effectType, unitId, armorClass);
        }

        public static float ArmorBonus(UnitDef attacker, string targetArmorClass) => ArmorBonus(attacker.bonuses, targetArmorClass);

        public static float ArmorBonus(DamageBonus[] bonuses, string targetArmorClass)
        {
            if (bonuses != null)
                foreach (var b in bonuses)
                    if (b.vs == targetArmorClass) return b.multiplier;
            return 1f;
        }
    }

    /// <summary>Who has won, from which players are defeated. Works for any number of players.</summary>
    public static class MatchRules
    {
        public const int Undecided = -2, Draw = -1;

        /// <summary>The index of the single player still standing, Draw when nobody is left, Undecided while two or more remain.</summary>
        public static int Winner(bool[] defeated)
        {
            int standing = -1, count = 0;
            for (int i = 0; i < defeated.Length; i++) if (!defeated[i]) { standing = i; count++; }
            return count == 0 ? Draw : count == 1 ? standing : Undecided;
        }
    }
}
