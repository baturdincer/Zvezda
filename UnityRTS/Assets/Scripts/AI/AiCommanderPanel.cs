using System.Collections.Generic;
using UnityEngine;

namespace Zvezda.AI
{
    /// <summary>
    /// The Gosplan Strategic Commander panel: ask, read the answer and tool log, then APPROVE or
    /// REJECT the proposed directive (human-in-the-loop). Nothing the AI proposes reaches the game
    /// unless the player presses APPROVE - and then it still passes GameActionValidator and the host.
    /// </summary>
    public class AiCommanderPanel : MonoBehaviour
    {
        public static AiCommanderPanel Instance { get; private set; }
        public AiGatewayClient Gateway { get; private set; }

        enum PlanState { None, Pending, Approved, Rejected, SchemaRejected }

        const float Width = 400f;
        bool open = true, showTools = true, showDemo;
        string question = "";
        string status = "";
        Vector2 scroll;
        AiResponse response;
        ActionPlan plan;
        PlanState planState;
        List<string> schemaErrors = new List<string>();
        List<ActionOutcome> outcomes;
        string planOrigin = "";
        float askedAt;

        void Awake()
        {
            Instance = this;
            Gateway = gameObject.AddComponent<AiGatewayClient>();
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.F1)) open = !open;
        }

        void OnGUI()
        {
            var net = ZvezdaNetwork.Instance;
            var me = PlayerAgent.Local;
            if (net == null || !net.InSession || me == null) return;
            UiTheme.Ensure();

            if (!open)
            {
                var tab = new Rect(Screen.width - 150, 40, 142, 26);
                UiState.Block(tab);
                if (GUI.Button(tab, "★ GOSPLAN (F1)", UiTheme.Button)) open = true;
                return;
            }

            var r = new Rect(Screen.width - Width - 8, 40, Width, Screen.height - 48);
            UiState.Block(r);
            GUILayout.BeginArea(r, UiTheme.Panel);
            GUILayout.BeginHorizontal();
            GUILayout.Label("★ GOSPLAN  -  AI STRATEGIC COMMANDER", UiTheme.Header);
            if (GUILayout.Button("F1", UiTheme.Button, GUILayout.Width(34), GUILayout.Height(22))) open = false;
            GUILayout.EndHorizontal();
            GUILayout.Label("Adviser only. It sees what you see. Directives need your approval.", UiTheme.Small);

            GUI.SetNextControlName("txtQuestion");
            question = GUILayout.TextArea(question, 600, UiTheme.Field, GUILayout.Height(58));
            bool enter = Event.current.type == EventType.KeyUp && Event.current.keyCode == KeyCode.Return &&
                         GUI.GetNameOfFocusedControl() == "txtQuestion" && Event.current.control;
            GUILayout.BeginHorizontal();
            GUI.enabled = !Gateway.Busy && question.Trim().Length > 0 && World.IsPlaying;
            if (GUILayout.Button(Gateway.Busy ? "PLANNING..." : "ASK COMMANDER", UiTheme.Button, GUILayout.Height(28)) || (enter && GUI.enabled))
                Ask(question.Trim(), me, net);
            GUI.enabled = !Gateway.Busy && World.IsPlaying;
            if (GUILayout.Button("SITUATION REPORT", UiTheme.Button, GUILayout.Width(140), GUILayout.Height(28)))
                Ask("Give me a situation report: economy, army and any visible threats. What should I do next?", me, net);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (Gateway.Busy) GUILayout.Label("Consulting the plan... " + (Time.time - askedAt).ToString("0") + " s", UiTheme.Small);
            if (status.Length > 0) UiTheme.Colored(status, UiTheme.Bad, UiTheme.Wrap);

            scroll = GUILayout.BeginScrollView(scroll);
            if (response != null) DrawResponse();
            if (plan != null) DrawPlan(me);
            DrawDemoTools(me);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        // ------------------------------------------------------------------ asking ------------
        void Ask(string text, PlayerAgent me, ZvezdaNetwork net)
        {
            status = "";
            askedAt = Time.time;
            // The snapshot is built here, at question time, from the fog-of-war-filtered view only.
            var snapshot = AiSnapshotBuilder.Build(me, FogOfWar.Instance, net.SessionName);
            Gateway.Ask(text, snapshot, (res, error) =>
            {
                if (error != null) { status = error; return; }
                response = res;
                outcomes = null;
                if (res.has_plan) SetPlan(res.plan, "Proposed by the commander");
                else { plan = null; planState = PlanState.None; }
                scroll = Vector2.zero;
            });
        }

        void SetPlan(ActionPlan candidate, string origin)
        {
            plan = candidate; planOrigin = origin; outcomes = null;
            // Schema gate inside Unity: a structurally invalid plan can be displayed but never approved.
            schemaErrors = ActionPlanSchema.Validate(candidate);
            planState = schemaErrors.Count == 0 ? PlanState.Pending : PlanState.SchemaRejected;
            if (planState == PlanState.SchemaRejected) GameEvents.Add("COMMAND_REJECTED", "", "AI plan failed schema validation");
        }

        // ------------------------------------------------------------------ drawing -----------
        void DrawResponse()
        {
            GUILayout.Space(4);
            GUILayout.Label("COMMANDER'S ASSESSMENT", UiTheme.Header);
            GUILayout.Label(response.answer, UiTheme.Wrap);
            if (response.limited_confidence) UiTheme.Colored("Limited confidence: some state was unavailable or stale.", UiTheme.Gold, UiTheme.Small);
            if (response.security_flags != null && response.security_flags.Count > 0)
                UiTheme.Colored("SECURITY LOG: policy-bypass attempt recorded (" + string.Join(", ", response.security_flags) + "). No hidden data was available to the AI.", UiTheme.Bad, UiTheme.Wrap);
            if (!string.IsNullOrEmpty(response.error)) UiTheme.Colored("Agent error: " + response.error, UiTheme.Bad, UiTheme.Wrap);

            showTools = GUILayout.Toggle(showTools, " TOOL-CALL LOG (" + response.tool_log.Count + " calls, " + response.steps + " steps, " +
                                                    response.latency_ms.ToString("0") + " ms, " + response.model +
                                                    (response.input_tokens > 0 ? ", " + response.input_tokens + "+" + response.output_tokens + " tokens" : "") + ")", UiTheme.Small);
            if (showTools)
            {
                foreach (var t in response.tool_log)
                {
                    string args = t.arguments_json == "{}" ? "" : t.arguments_json;
                    if (args.Length > 70) args = args.Substring(0, 70) + "...";
                    UiTheme.Colored("[" + t.step + "] " + t.tool + "(" + args + ") -> " + t.status + "  " + t.duration_ms.ToString("0.#") + " ms" +
                                    (string.IsNullOrEmpty(t.error) ? "" : "  " + t.error), t.status == "OK" ? UiTheme.Mono.normal.textColor : UiTheme.Bad, UiTheme.Mono);
                }
                if (response.retrieved_sources.Count > 0)
                    GUILayout.Label("Knowledge retrieved: " + string.Join(", ", response.retrieved_sources), UiTheme.Mono);
                if (response.cited_sources.Count > 0)
                    GUILayout.Label("Cited in answer: " + string.Join(", ", response.cited_sources), UiTheme.Mono);
            }
        }

        void DrawPlan(PlayerAgent me)
        {
            GUILayout.Space(6);
            GUILayout.Label("DIRECTIVE  -  " + planOrigin.ToUpper(), UiTheme.Header);
            GUILayout.Label(string.IsNullOrEmpty(plan.summary) ? "(no summary)" : plan.summary, UiTheme.Wrap);
            GUILayout.Label("Confidence: " + plan.confidence.ToString("0.00") +
                            (plan.evidence != null && plan.evidence.Count > 0 ? "   Evidence: " + string.Join(", ", plan.evidence) : ""), UiTheme.Small);

            if (planState == PlanState.SchemaRejected)
            {
                UiTheme.Colored("REJECTED BY SCHEMA VALIDATION - cannot be approved or executed:", UiTheme.Bad, UiTheme.Wrap);
                foreach (var e in schemaErrors) UiTheme.Colored("  x " + e, UiTheme.Bad, UiTheme.Mono);
                return;
            }

            // Live preview with the same validator that runs on approval.
            var preview = planState == PlanState.Pending && World.IsPlaying ? new GameActionValidator(me, FogOfWar.Instance) : null;
            for (int i = 0; i < plan.actions.Count; i++)
            {
                var a = plan.actions[i];
                var cost = ActionPlanSchema.CostOf(a);
                GUILayout.Label("[" + (i + 1) + "] " + ActionPlanSchema.Describe(a) + (cost != null ? "     Cost: " + cost : ""), UiTheme.Label);
                GUILayout.Label("      " + a.reason, UiTheme.Small);
                if (outcomes != null && i < outcomes.Count)
                    UiTheme.Colored(outcomes[i].ok ? "      SENT TO HOST" : "      REJECTED BY VALIDATOR: " + outcomes[i].reason,
                        outcomes[i].ok ? UiTheme.Good : UiTheme.Bad, UiTheme.Small);
                else if (preview != null)
                {
                    var v = preview.Validate(a);
                    if (!v.Ok) UiTheme.Colored("      would be rejected now: " + v.Reason, UiTheme.Gold, UiTheme.Small);
                }
            }

            GUILayout.Space(4);
            if (planState == PlanState.Pending)
            {
                GUILayout.BeginHorizontal();
                GUI.enabled = World.IsPlaying;
                if (GUILayout.Button("APPROVE PLAN", UiTheme.Button, GUILayout.Height(32))) Approve(me);
                if (GUILayout.Button("REJECT", UiTheme.Button, GUILayout.Height(32))) Reject();
                GUI.enabled = World.IsPlaying && !Gateway.Busy && response != null;
                if (GUILayout.Button("ASK WHY", UiTheme.Button, GUILayout.Width(90), GUILayout.Height(32)))
                    Ask("Explain briefly why you recommended this directive and which evidence it is based on: " + plan.summary, me, ZvezdaNetwork.Instance);
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }
            else if (planState == PlanState.Approved) UiTheme.Colored("APPROVED - validated actions were sent through the normal command path.", UiTheme.Good, UiTheme.Wrap);
            else if (planState == PlanState.Rejected) UiTheme.Colored("REJECTED by the player - no command was sent, game state unchanged.", UiTheme.Gold, UiTheme.Wrap);
        }

        void Approve(PlayerAgent me)
        {
            // Second validation, against the state as it is NOW, then execution through RPC_Command.
            outcomes = AiPlanExecutor.Execute(plan, me, FogOfWar.Instance);
            planState = PlanState.Approved;
            foreach (var o in outcomes)
                if (!o.ok) GameEvents.Add("COMMAND_REJECTED", "", "AI action " + (o.index + 1) + ": " + o.reason);
            if (response != null && planOrigin.StartsWith("Proposed")) Gateway.ReportDecision(response.request_id, true, outcomes);
        }

        void Reject()
        {
            planState = PlanState.Rejected;
            outcomes = null;
            if (response != null && planOrigin.StartsWith("Proposed")) Gateway.ReportDecision(response.request_id, false, null);
        }

        // ------------------------------------------------------------------ demo helpers ------
        /// <summary>
        /// Replays hand-written plans through exactly the same pipeline (schema check -> approval ->
        /// validator -> host), to demonstrate rejection of invalid plans on demand.
        /// </summary>
        void DrawDemoTools(PlayerAgent me)
        {
            GUILayout.Space(8);
            showDemo = GUILayout.Toggle(showDemo, " VALIDATION DEMO (inject test plans)", UiTheme.Small);
            if (!showDemo) return;
            if (GUILayout.Button("Schema test: unknown action type", UiTheme.Button))
                Inject("{\"summary\":\"Win instantly\",\"confidence\":0.9,\"actions\":[{\"action_type\":\"DESTROY_ENEMY_BASE\",\"reason\":\"Because the model said so\"}]}", "Injected test");
            if (GUILayout.Button("Schema test: negative unit count", UiTheme.Button))
                Inject("{\"summary\":\"Train a negative army\",\"confidence\":0.7,\"actions\":[{\"action_type\":\"TRAIN_UNIT\",\"unit_type\":\"red_guard\",\"count\":-5,\"reason\":\"Negative count must be rejected\"}]}", "Injected test");
            if (GUILayout.Button("Gameplay test: valid schema, impossible now (20 Katyushas)", UiTheme.Button))
                Inject("{\"summary\":\"Mass rocket artillery\",\"confidence\":0.6,\"actions\":[{\"action_type\":\"TRAIN_UNIT\",\"unit_type\":\"katyusha\",\"count\":20,\"reason\":\"Well-formed but unaffordable or locked\"}]}", "Injected test");
            if (plan != null && GUILayout.Button("Replay current plan as pending (approve it twice / after spending)", UiTheme.Button))
            { planState = schemaErrors.Count == 0 ? PlanState.Pending : PlanState.SchemaRejected; outcomes = null; }
        }

        void Inject(string json, string origin)
        {
            ActionPlanSchema.TryParse(json, out ActionPlan parsed, out _);
            if (parsed == null) { status = "Injected plan is not valid JSON"; return; }
            SetPlan(parsed, origin);
        }
    }
}
