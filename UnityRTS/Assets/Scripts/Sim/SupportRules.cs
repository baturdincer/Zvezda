using System;
using System.Collections.Generic;

namespace Zvezda
{
    /// <summary>
    /// A special ability of a unit type (units.json "abilities"). Four kinds exist; content only picks numbers:
    ///   repair  - restores hit points of a friendly building or vehicle for a share of its price (rate = hp per second)
    ///   heal    - restores hit points of friendly infantry for free (rate = hp per second)
    ///   capture - takes over an enemy building that is badly damaged (rate = capture points per second)
    ///   aura    - passive: friendly units of the `targets` classes within `range` get a bonus to `stat` (damage, speed
    ///             or armor); `value` is the fraction (0.15 = +15% damage / +15% speed / 15% less damage taken). Bonuses
    ///             of one stat do not add up: the best one in range counts.
    /// `range` is how close the unit must be (repair, heal, capture) or how far the aura reaches.
    /// </summary>
    [Serializable]
    public class AbilityDef
    {
        public string kind, stat;
        public float rate, range, value;
        public string[] targets;
    }

    public static class AbilityKinds
    {
        public const string Repair = "repair", Heal = "heal", Capture = "capture", Aura = "aura";
        public static readonly string[] All = { Repair, Heal, Capture, Aura };
        public static readonly string[] AuraStats = { "damage", "speed", "armor" };
    }

    /// <summary>What the support rules need to know about the thing an order is aimed at (the game fills it from an entity, tests by hand).</summary>
    public struct SupportTarget
    {
        public bool exists, isBuilding, completed, isHq;
        public int owner;              // -1 = neutral
        public string armorClass;
        public float hp, maxHp;
        public ResourceSet cost;       // price of the building or unit (for the repair bill and the demolish refund)
    }

    /// <summary>
    /// Pure rules of the shared support mechanics (repair, heal, aura, capture, demolish). The host's CommandProcessor, the
    /// UI (to show or grey out buttons) and the tests all go through this, so they cannot disagree. A null result means
    /// "legal"; otherwise the string is the rejection reason - the same convention as <see cref="Rules"/>.
    /// </summary>
    public static class SupportRules
    {
        /// <summary>Repairing a target from nothing to full costs this share of its price (paid out as the hit points come back).</summary>
        public const float RepairCostFraction = 0.4f;
        /// <summary>Demolishing a finished building gives back this share of its price; cancelling a construction site, more.</summary>
        public const float DemolishRefund = 0.4f, CancelSiteRefund = 0.75f;
        /// <summary>Only a building at or below this share of its hit points can be captured.</summary>
        public const float CaptureHpFraction = 0.5f;
        /// <summary>Capture points a building needs: a base amount plus a share of its hit points.</summary>
        public const float CaptureBasePoints = 40f, CapturePointsPerHp = 0.05f;
        /// <summary>Progress lost per second while nobody is capturing (the old owner wins it back).</summary>
        public const float CaptureDecayPerSecond = 0.08f;

        public static AbilityDef Find(UnitDef unit, string kind)
        {
            if (unit?.abilities == null) return null;
            foreach (var a in unit.abilities) if (a.kind == kind) return a;
            return null;
        }

        public static bool HasAbility(UnitDef unit, string kind) => Find(unit, kind) != null;

        /// <summary>True when the ability aims at that armour class (an empty list means everything).</summary>
        public static bool Targets(AbilityDef ability, string armorClass)
        {
            if (ability.targets == null || ability.targets.Length == 0) return true;
            return Array.IndexOf(ability.targets, armorClass) >= 0;
        }

        // ---- orders: who may do what to whom ---------------------------------------------------------
        public static string CheckRepair(UnitDef actor, int actorOwner, SupportTarget t)
        {
            var a = Find(actor, AbilityKinds.Repair);
            if (a == null) return "This unit cannot repair";
            if (!t.exists) return "Invalid target";
            if (t.owner != actorOwner) return "Only your own buildings and vehicles can be repaired";
            if (t.isBuilding && !t.completed) return "Finish building it first";
            if (!Targets(a, t.armorClass)) return "This unit cannot repair that";
            if (t.hp >= t.maxHp - 0.01f) return "Already at full health";
            return null;
        }

        public static string CheckHeal(UnitDef actor, int actorOwner, SupportTarget t)
        {
            var a = Find(actor, AbilityKinds.Heal);
            if (a == null) return "This unit cannot heal";
            if (!t.exists || t.isBuilding) return "Invalid target";
            if (t.owner != actorOwner) return "Only your own units can be healed";
            if (!Targets(a, t.armorClass)) return "This unit cannot heal that";
            if (t.hp >= t.maxHp - 0.01f) return "Already at full health";
            return null;
        }

        public static string CheckCapture(UnitDef actor, int actorOwner, SupportTarget t)
        {
            if (Find(actor, AbilityKinds.Capture) == null) return "This unit cannot capture";
            if (!t.exists || !t.isBuilding) return "Only buildings can be captured";
            if (t.owner == actorOwner) return "That building is already yours";
            if (!t.completed) return "A construction site cannot be captured";
            if (t.isHq) return "A headquarters cannot be captured";
            if (t.hp > t.maxHp * CaptureHpFraction) return "Damage the building below half its hit points first";
            return null;
        }

        /// <summary>The owner pulls a building down (no unit needed). The starting headquarters stays: losing it would be a surrender button.</summary>
        public static string CheckDemolish(int player, SupportTarget t)
        {
            if (!t.exists || !t.isBuilding) return "Not a building";
            if (t.owner != player) return "Not your building";
            if (t.isHq) return "The headquarters cannot be demolished";
            return null;
        }

        // ---- numbers ---------------------------------------------------------------------------------
        /// <summary>The refund for demolishing a building: whole units, rounded down.</summary>
        public static ResourceSet DemolishRefundFor(ResourceSet cost, bool completed)
        {
            float f = completed ? DemolishRefund : CancelSiteRefund;
            var r = new ResourceSet(cost.Count);
            for (int i = 0; i < cost.Count; i++) r[i] = (int)Math.Floor(cost[i] * f + 1e-6);
            return r;
        }

        public static float CapturePoints(float maxHp) => CaptureBasePoints + maxHp * CapturePointsPerHp;

        /// <summary>New capture progress (0..1; 1 = taken). `totalRate` is the sum of the capture rates of the units at the building.</summary>
        public static float CaptureStep(float progress, float maxHp, float totalRate, float dt)
        {
            float p = totalRate > 0f
                ? progress + totalRate * dt / CapturePoints(maxHp)
                : progress - CaptureDecayPerSecond * dt;
            return Math.Max(0f, Math.Min(1f, p));
        }

        /// <summary>
        /// The best aura bonus for one stat on a unit of the given armour class, from the aura carriers in range. `sources[i]`
        /// is at `distances[i]` from the unit; carriers that are not friendly are the caller's to leave out. Not additive.
        /// </summary>
        public static float AuraValue(IList<UnitDef> sources, IList<float> distances, string stat, string targetArmorClass)
        {
            float best = 0f;
            for (int i = 0; i < sources.Count; i++)
            {
                var a = Find(sources[i], AbilityKinds.Aura);
                if (a == null || a.stat != stat || distances[i] > a.range || !Targets(a, targetArmorClass)) continue;
                if (a.value > best) best = a.value;
            }
            return best;
        }
    }

    /// <summary>
    /// Turns hit points restored into a price paid in whole resource units: repairing is not free, but the cost comes out
    /// a little at a time as the building heals. Fractions carry over, so nothing is lost to rounding.
    /// </summary>
    public sealed class RepairBill
    {
        double[] carry;

        /// <summary>The whole units to charge now for restoring `hp` hit points of a target with `maxHp` that costs `fullCost`.</summary>
        public ResourceSet Add(ResourceSet fullCost, float hp, float maxHp)
        {
            if (carry == null || carry.Length != fullCost.Count) carry = new double[fullCost.Count];
            var charge = new ResourceSet(fullCost.Count);
            if (maxHp <= 0f || hp <= 0f) return charge;
            double share = Math.Min(1.0, hp / maxHp) * SupportRules.RepairCostFraction;
            for (int i = 0; i < carry.Length; i++)
            {
                carry[i] += fullCost[i] * share;
                int whole = (int)Math.Floor(carry[i] + 1e-6);
                charge[i] = whole;
                carry[i] -= whole;
            }
            return charge;
        }
    }
}
