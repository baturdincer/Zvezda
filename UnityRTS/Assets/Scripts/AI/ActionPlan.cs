using System;
using System.Collections.Generic;

namespace Zvezda.AI
{
    [Serializable]
    public class AiAction
    {
        public string action_type;
        public string unit_type, building_type, tech_id, resource, target_zone;
        public int count;
        public string reason;
    }

    /// <summary>Typed mirror of ai/agent/schemas/action_plan.schema.json.</summary>
    [Serializable]
    public class ActionPlan
    {
        public string summary;
        public float confidence;
        public List<string> evidence = new List<string>();
        public List<AiAction> actions = new List<AiAction>();
    }

    [Serializable] public class AiPrecheck { public int index; public bool ok; public string reason; }

    [Serializable]
    public class AiToolLogEntry
    {
        public int step; public string tool, arguments_json, status; public float duration_ms;
        public int result_count; public string error;
    }

    /// <summary>Response of POST /commander/ask.</summary>
    [Serializable]
    public class AiResponse
    {
        public string request_id, answer;
        public bool has_plan;
        public ActionPlan plan;
        public List<AiPrecheck> plan_precheck = new List<AiPrecheck>();
        public List<AiToolLogEntry> tool_log = new List<AiToolLogEntry>();
        public List<string> retrieved_sources = new List<string>();
        public List<string> cited_sources = new List<string>();
        public List<string> security_flags = new List<string>();
        public bool limited_confidence;
        public int steps, input_tokens, output_tokens;
        public float latency_ms;
        public string provider, model, error;
    }

    public struct ValidationResult
    {
        public bool Ok;
        public string Reason;
        public static ValidationResult Pass() => new ValidationResult { Ok = true, Reason = "" };
        public static ValidationResult Fail(string reason) => new ValidationResult { Ok = false, Reason = reason };
    }
}
