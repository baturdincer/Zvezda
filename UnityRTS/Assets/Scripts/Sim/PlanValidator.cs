using System;
using System.Collections.Generic;

namespace Zvezda.AI
{
    /// <summary>
    /// Structural (schema) check of an ActionPlan - the last of three schema gates (MCP tool, agent runtime, Unity).
    /// It answers "is this a well-formed directive?", not "is it legal right now?" (that is the live validator's job).
    /// The allowed unit, building, technology, zone and resource ids come from the loaded GameCatalog, so the check
    /// follows the JSON data exactly like the generated action_plan.schema.json does. Free-form text is never
    /// interpreted as a command: only this typed structure can be executed.
    /// </summary>
    public static class PlanValidator
    {
        public static readonly string[] ActionTypes = { "TRAIN_UNIT", "BUILD", "MOVE_GROUP", "RESEARCH", "ASSIGN_WORKERS", "TRADE", "START_ROUTE", "ACTIVATE_MISSION", "CLAIM_MISSION" };
        public const int MaxActions = 8, MaxCount = 20, MaxReason = 250, MaxSummary = 400;

        public static List<string> Validate(ActionPlan plan, GameCatalog catalog)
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

                bool unit = false, building = false, tech = false, resource = false, zone = false, count = false, direction = false, mission = false;
                switch (a.action_type)
                {
                    case "TRAIN_UNIT":
                        unit = count = true;
                        if (catalog.Unit(a.unit_type) == null) errors.Add(at + "unit_type: unknown unit '" + a.unit_type + "'");
                        break;
                    case "BUILD":
                        building = zone = true;
                        var b = catalog.Building(a.building_type);
                        if (b == null || !b.buildable) errors.Add(at + "building_type: unknown or not buildable '" + a.building_type + "'");
                        if (!string.IsNullOrEmpty(a.target_zone) && catalog.Zone(a.target_zone) == null) errors.Add(at + "target_zone: unknown zone");
                        break;
                    case "MOVE_GROUP":
                        unit = zone = true;
                        if (catalog.Zone(a.target_zone) == null) errors.Add(at + "target_zone: unknown zone '" + a.target_zone + "'");
                        if (!string.IsNullOrEmpty(a.unit_type) && catalog.Unit(a.unit_type) == null) errors.Add(at + "unit_type: unknown unit");
                        break;
                    case "RESEARCH":
                        tech = true;
                        if (catalog.Tech(a.tech_id) == null) errors.Add(at + "tech_id: unknown technology '" + a.tech_id + "'");
                        break;
                    case "ASSIGN_WORKERS":
                        resource = count = true;
                        if (!catalog.IsWorkable(catalog.ResourceIndex(a.resource)))
                        {
                            var workable = new List<string>();
                            for (int r = 0; r < catalog.ResourceCount; r++) if (catalog.IsWorkable(r)) workable.Add(catalog.ResourceIds[r]);
                            errors.Add(at + "resource: must be one of " + string.Join(", ", workable));      // the trade-only currency cannot be worked
                        }
                        break;
                    case "TRADE":
                        resource = count = direction = true;
                        if (catalog.Trade == null || catalog.Trade.TradableIndex(a.resource) < 0) errors.Add(at + "resource: must be a tradable good");
                        if (a.direction != "buy" && a.direction != "sell") errors.Add(at + "direction: must be buy or sell");
                        break;
                    case "ACTIVATE_MISSION":
                    case "CLAIM_MISSION":
                        mission = true;
                        bool known = false;
                        foreach (var tree in catalog.MissionTrees) if (tree.Get(a.mission_id) != null) known = true;
                        if (!known) errors.Add(at + "mission_id: unknown mission '" + a.mission_id + "'");
                        break;
                    case "START_ROUTE":
                        resource = count = zone = true;
                        if (catalog.Trade == null || catalog.Trade.TradableIndex(a.resource) < 0) errors.Add(at + "resource: must be a tradable good");
                        if (catalog.Zone(a.target_zone) == null) errors.Add(at + "target_zone: unknown zone '" + a.target_zone + "'");
                        break;
                }
                if (count && (a.count < 1 || a.count > MaxCount)) errors.Add(at + "count: must be between 1 and " + MaxCount + " (got " + a.count + ")");
                // additionalProperties: false - a field that does not belong to this action type is an error
                if (!unit && !string.IsNullOrEmpty(a.unit_type)) errors.Add(at + "unexpected field unit_type");
                if (!building && !string.IsNullOrEmpty(a.building_type)) errors.Add(at + "unexpected field building_type");
                if (!tech && !string.IsNullOrEmpty(a.tech_id)) errors.Add(at + "unexpected field tech_id");
                if (!resource && !string.IsNullOrEmpty(a.resource)) errors.Add(at + "unexpected field resource");
                if (!zone && !string.IsNullOrEmpty(a.target_zone)) errors.Add(at + "unexpected field target_zone");
                if (!direction && !string.IsNullOrEmpty(a.direction)) errors.Add(at + "unexpected field direction");
                if (!mission && !string.IsNullOrEmpty(a.mission_id)) errors.Add(at + "unexpected field mission_id");
                if (!count && a.count != 0) errors.Add(at + "unexpected field count");
            }
            return errors;
        }
    }
}
