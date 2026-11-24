using System;
using System.Collections.Generic;
using UnityEngine;

namespace Zvezda.AI
{
    /// <summary>
    /// Structural (schema) check of an ActionPlan inside Unity - the last of three schema gates
    /// (MCP tool, agent runtime, here). It answers "is this a well-formed directive?", not "is it
    /// legal right now?"; that second question belongs to GameActionValidator.
    /// Free-form text is never interpreted as a command: only this typed structure can be executed.
    /// </summary>
    public static class ActionPlanSchema
    {
        public static string[] ActionTypes => PlanValidator.ActionTypes;

        public static bool TryParse(string json, out ActionPlan plan, out List<string> errors)
        {
            errors = new List<string>();
            plan = null;
            try { plan = JsonUtility.FromJson<ActionPlan>(json); }
            catch (Exception e) { errors.Add("not valid JSON: " + e.Message); return false; }
            if (plan == null) { errors.Add("plan is empty"); return false; }
            errors = Validate(plan);
            return errors.Count == 0;
        }

        /// <summary>The structural check lives in the Unity-free Sim assembly (and is unit-tested there).</summary>
        public static List<string> Validate(ActionPlan plan) => PlanValidator.Validate(plan, GameDatabase.Catalog);

        public static string Describe(AiAction a)
        {
            switch (a.action_type)
            {
                case "TRAIN_UNIT": { var u = GameDatabase.Unit(a.unit_type); return "Train " + a.count + " x " + (u != null ? u.name : a.unit_type); }
                case "BUILD": { var b = GameDatabase.Building(a.building_type); return "Build " + (b != null ? b.name : a.building_type) + (string.IsNullOrEmpty(a.target_zone) ? "" : " in " + ZoneName(a.target_zone)); }
                case "MOVE_GROUP": { var u = GameDatabase.Unit(a.unit_type); return "Move " + (u != null ? "all " + u.name + "s" : "the army") + " to " + ZoneName(a.target_zone); }
                case "RESEARCH": { var t = GameDatabase.Tech(a.tech_id); return "Research " + (t != null ? t.name : a.tech_id); }
                case "ASSIGN_WORKERS": return "Assign " + a.count + " Trudovik(s) to " + a.resource;
                case "ACTIVATE_MISSION": return "Activate the mission " + MissionName(a.mission_id);
                case "CLAIM_MISSION": return "Take the reward of the mission " + MissionName(a.mission_id);
                case "TRADE": return (a.direction == "buy" ? "Buy " : "Sell ") + a.count + " lot(s) of " + (a.resource ?? "").Replace('_', ' ') + " at the market";
                case "START_ROUTE": return "Send a caravan with " + a.count + " lot(s) of " + (a.resource ?? "").Replace('_', ' ') + " to the trade colony in " + ZoneName(a.target_zone);
            }
            return a.action_type;
        }

        public static ResourceSet CostOf(AiAction a)
        {
            switch (a.action_type)
            {
                case "TRAIN_UNIT": { var u = GameDatabase.Unit(a.unit_type); return u != null ? u.CostSet.Times(Mathf.Max(0, a.count)) : null; }
                case "BUILD": { var b = GameDatabase.Building(a.building_type); return b != null ? b.CostSet : null; }
                case "RESEARCH": { var t = GameDatabase.Tech(a.tech_id); return t != null ? t.CostSet : null; }
                case "START_ROUTE":
                {
                    int res = GameDatabase.ResourceIndex(a.resource);
                    var book = GameDatabase.Catalog.Trade;
                    if (res < 0 || book == null) return null;
                    var cargo = GameDatabase.Catalog.NewResourceSet(); cargo[res] = Mathf.Max(0, a.count) * book.LotSize;     // the cargo leaves the stockpile with the caravan
                    return cargo;
                }
            }
            return null;
        }

        static string MissionName(string id)
        {
            foreach (var t in GameDatabase.Catalog.MissionTrees) { var m = t.Get(id); if (m != null) return m.name; }
            return id;
        }

        static string ZoneName(string id) { var z = GameDatabase.Zone(id); return z != null ? z.name : id; }
    }
}
