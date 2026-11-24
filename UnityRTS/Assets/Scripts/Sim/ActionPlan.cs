using System;
using System.Collections.Generic;

namespace Zvezda.AI
{
    [Serializable]
    public class AiAction
    {
        public string action_type;
        public string unit_type, building_type, tech_id, resource, target_zone, direction, mission_id;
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
}
