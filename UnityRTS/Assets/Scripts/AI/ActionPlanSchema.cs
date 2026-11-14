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
        public static readonly string[] ActionTypes = { "TRAIN_UNIT", "BUILD", "MOVE_GROUP", "RESEARCH", "ASSIGN_WORKERS" };
        const int MaxActions = 8, MaxCount = 20, MaxReason = 250, MaxSummary = 400;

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

        public static List<string> Validate(ActionPlan plan)
        {
            var errors = new List<string>();
            if (plan == null) { errors.Add("plan is missing"); return errors; }
            if (string.IsNullOrEmpty(plan.summary) || plan.summary.Length > MaxSummary) errors.Add("summary: required, at most " + MaxSummary + " characters");
            if (float.IsNaN(plan.confidence) || plan.confidence < 0f || plan.confidence > 1f) errors.Add("confidence: must be between 0 and 1");
            if (plan.actions == null || plan.actions.Count < 1 || plan.actions.Count > MaxActions)
            {
                errors.Add("actions: between 1 and " + MaxActions + " actions required");
                return errors;
            }
            for (int i = 0; i < plan.actions.Count; i++)
            {
                var a = plan.actions[i];
                string at = "actions/" + i + ": ";
                if (a == null) { errors.Add(at + "missing"); continue; }
                if (Array.IndexOf(ActionTypes, a.action_type) < 0) { errors.Add(at + "unknown action type '" + a.action_type + "'"); continue; }
                if (string.IsNullOrEmpty(a.reason) || a.reason.Length > MaxReason) errors.Add(at + "reason: required, at most " + MaxReason + " characters");

                bool unit = false, building = false, tech = false, resource = false, zone = false, count = false;
                switch (a.action_type)
                {
                    case "TRAIN_UNIT":
                        unit = count = true;
                        if (GameDatabase.Unit(a.unit_type) == null) errors.Add(at + "unit_type: unknown unit '" + a.unit_type + "'");
                        break;
                    case "BUILD":
                        building = zone = true;
                        var b = GameDatabase.Building(a.building_type);
                        if (b == null || !b.buildable) errors.Add(at + "building_type: unknown or not buildable '" + a.building_type + "'");
                        if (!string.IsNullOrEmpty(a.target_zone) && GameDatabase.Zone(a.target_zone) == null) errors.Add(at + "target_zone: unknown zone");
                        break;
                    case "MOVE_GROUP":
                        unit = zone = true;
                        if (GameDatabase.Zone(a.target_zone) == null) errors.Add(at + "target_zone: unknown zone '" + a.target_zone + "'");
                        if (!string.IsNullOrEmpty(a.unit_type) && GameDatabase.Unit(a.unit_type) == null) errors.Add(at + "unit_type: unknown unit");
                        break;
                    case "RESEARCH":
                        tech = true;
                        if (GameDatabase.Tech(a.tech_id) == null) errors.Add(at + "tech_id: unknown technology '" + a.tech_id + "'");
                        break;
                    case "ASSIGN_WORKERS":
                        resource = count = true;
                        if (GameDatabase.ResourceIndex(a.resource) < 0) errors.Add(at + "resource: must be steel, coal or oil");
                        break;
                }
                if (count && (a.count < 1 || a.count > MaxCount)) errors.Add(at + "count: must be between 1 and " + MaxCount + " (got " + a.count + ")");
                // additionalProperties: false - a field that does not belong to this action type is an error
                if (!unit && !string.IsNullOrEmpty(a.unit_type)) errors.Add(at + "unexpected field unit_type");
                if (!building && !string.IsNullOrEmpty(a.building_type)) errors.Add(at + "unexpected field building_type");
                if (!tech && !string.IsNullOrEmpty(a.tech_id)) errors.Add(at + "unexpected field tech_id");
                if (!resource && !string.IsNullOrEmpty(a.resource)) errors.Add(at + "unexpected field resource");
                if (!zone && !string.IsNullOrEmpty(a.target_zone)) errors.Add(at + "unexpected field target_zone");
                if (!count && a.count != 0) errors.Add(at + "unexpected field count");
            }
            return errors;
        }

        public static string Describe(AiAction a)
        {
            switch (a.action_type)
            {
                case "TRAIN_UNIT": { var u = GameDatabase.Unit(a.unit_type); return "Train " + a.count + " x " + (u != null ? u.name : a.unit_type); }
                case "BUILD": { var b = GameDatabase.Building(a.building_type); return "Build " + (b != null ? b.name : a.building_type) + (string.IsNullOrEmpty(a.target_zone) ? "" : " in " + ZoneName(a.target_zone)); }
                case "MOVE_GROUP": { var u = GameDatabase.Unit(a.unit_type); return "Move " + (u != null ? "all " + u.name + "s" : "the army") + " to " + ZoneName(a.target_zone); }
                case "RESEARCH": { var t = GameDatabase.Tech(a.tech_id); return "Research " + (t != null ? t.name : a.tech_id); }
                case "ASSIGN_WORKERS": return "Assign " + a.count + " Trudovik(s) to " + a.resource;
            }
            return a.action_type;
        }

        public static Cost CostOf(AiAction a)
        {
            switch (a.action_type)
            {
                case "TRAIN_UNIT": { var u = GameDatabase.Unit(a.unit_type); return u != null ? u.cost.Times(Mathf.Max(0, a.count)) : null; }
                case "BUILD": { var b = GameDatabase.Building(a.building_type); return b != null ? b.cost : null; }
                case "RESEARCH": { var t = GameDatabase.Tech(a.tech_id); return t != null ? t.cost : null; }
            }
            return null;
        }

        static string ZoneName(string id) { var z = GameDatabase.Zone(id); return z != null ? z.name : id; }
    }
}
