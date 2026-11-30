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

        /// <summary>Panel width in GUI units; it follows the logical screen so it stays proportionate.</summary>
        public static float PanelWidth => Mathf.Clamp(UiScale.W * 0.30f, 330f, 460f);
        /// <summary>Room taken on the right of the screen; the selection panel at the bottom leaves it free.</summary>
        public static float OccupiedWidth => Instance != null && Instance.open ? PanelWidth + UiLayout.Margin : 0f;

        const float Gap = 4f;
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
        // What the gateway reports while a question is being worked on (cleared when the final result arrives).
        readonly List<string> liveLog = new List<string>();
        readonly List<bool> liveOk = new List<bool>();
        string liveAnswer = "";
        bool liveStarted;

        void Awake()
        {
            Instance = this;
            Gateway = gameObject.AddComponent<AiGatewayClient>();
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.F1)) open = !open;
            // second steps of approved plans ("build a Kolkhoz, then assign the workers") run when their building is finished
            AiDeferredActions.Tick(PlayerAgent.Local, FogOfWar.Instance);
        }

        void OnGUI()
        {
            var net = ZvezdaNetwork.Instance;
            var me = PlayerAgent.Local;
            if (net == null || !net.InSession || me == null) return;
            GUI.depth = -1;                    // in front of the HUD (depth 0), so its tooltips are not covered
            UiFit.BeginTooltipFrame();
            UiTheme.Ensure();
            using (UiScale.Begin())
            {
                if (open) DrawPanel(net, me); else DrawTab();
                UiFit.DrawTooltip();
            }
        }

        /// <summary>The adviser's short name for the player's bloc (GOSPLAN for the Eastern Bloc, STAFF for the Western).</summary>
        static string Advisor(PlayerAgent p)
        {
            var f = p != null ? p.Faction : null;
            return (f != null ? f.advisorShort : "GOSPLAN").ToUpper();
        }

        void DrawTab()
        {
            string label = Advisor(PlayerAgent.Local) + " (F1)";
            float tw = UiFit.ButtonWidth(label, 142f);
            var tab = new Rect(UiScale.W - tw - UiLayout.Margin, UiLayout.TopBarH + 6f, tw, 26f);
            UiState.Block(tab);
            if (GUI.Button(tab, label, UiTheme.Button)) open = true;
        }

        void DrawPanel(ZvezdaNetwork net, PlayerAgent me)
        {
            float top = UiLayout.TopBarH + 6f;
            var r = new Rect(UiScale.W - PanelWidth - UiLayout.Margin, top, PanelWidth, UiScale.H - top - UiLayout.Margin);
            var panel = UiPanel.Begin("ai-panel", r);
            float w = panel.InnerWidth;

            float closeW = UiFit.ButtonWidth("F1", 34f);
            GUILayout.BeginHorizontal();
            UiFit.Label(Advisor(me) + "  -  AI STRATEGIC COMMANDER", UiTheme.Header, w - closeW - Gap, 1);
            if (UiFit.Button("F1", "", closeW, 22f)) open = false;
            GUILayout.EndHorizontal();
            UiFit.Label("Adviser only. It sees what you see. Directives need your approval.", UiTheme.Small, w, 2);

            GUI.SetNextControlName("txtQuestion");
            question = GUILayout.TextArea(question, 600, UiTheme.Field, GUILayout.Width(w), GUILayout.Height(58f));
            bool enter = Event.current.type == EventType.KeyUp && Event.current.keyCode == KeyCode.Return &&
                         GUI.GetNameOfFocusedControl() == "txtQuestion" && Event.current.control;
            const float reportW = 128f;
            GUILayout.BeginHorizontal();
            GUI.enabled = !Gateway.Busy && question.Trim().Length > 0 && World.IsPlaying;
            if (UiFit.Button(Gateway.Busy ? "PLANNING..." : "ASK COMMANDER", "", w - reportW - Gap, 28f) || (enter && GUI.enabled))
                Ask(question.Trim(), me, net);
            GUI.enabled = !Gateway.Busy && World.IsPlaying;
            if (UiFit.Button("SITUATION REPORT", "", reportW, 28f))
                Ask("Give me a situation report: economy, army and any visible threats. What should I do next?", me, net);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (Gateway.Busy)
            {
                GUILayout.BeginHorizontal();
                UiFit.Label((liveStarted ? "Working... " : "Contacting the commander... ") + (Time.time - askedAt).ToString("0.0") + " s", UiTheme.Small, w - 84f - Gap, 1);
                if (UiFit.Button("CANCEL", "Stop this question; nothing is executed.", 84f, 22f)) Gateway.Cancel();
                GUILayout.EndHorizontal();
            }
            if (status.Length > 0) UiFit.TextColored(status, UiTheme.Bad, UiTheme.Wrap, w);

            // Everything below scrolls: the answer, the tool log and the directive can be arbitrarily long.
            float cw = w - UiFit.ScrollBarWidth - Gap;
            scroll = UiFit.BeginScroll(scroll, 0f);
            bool stress = UiStress.Active;
            var res = stress ? UiStress.Response : response;
            if (Gateway.Busy && !stress) DrawLive(cw);
            else if (res != null) DrawResponse(res, cw);
            if (stress)
            {
                DrawPlan(me, UiStress.Plan, PlanState.Pending, null, null, "Proposed by the commander", cw, false);
                DrawPlan(me, UiStress.Plan, PlanState.SchemaRejected, UiStress.SchemaErrors, null, "Injected test", cw, false);
            }
            else if (plan != null) DrawPlan(me, plan, planState, schemaErrors, outcomes, planOrigin, cw, true);
            DrawDemoTools(me, cw);
            UiFit.EndScroll();
            panel.End();
        }

        // ------------------------------------------------------------------ asking ------------
        void Ask(string text, PlayerAgent me, ZvezdaNetwork net)
        {
            status = "";
            askedAt = Time.time;
            // The snapshot is built here, at question time, from the fog-of-war-filtered view only.
            var snapshot = AiSnapshotBuilder.Build(me, FogOfWar.Instance, net.SessionName);
            liveLog.Clear(); liveOk.Clear(); liveAnswer = ""; liveStarted = false;
            Gateway.AskStream(text, snapshot, OnStreamEvent, (res, error) =>
            {
                liveLog.Clear(); liveOk.Clear(); liveAnswer = ""; liveStarted = false;
                if (error == AiGatewayClient.CancelledMessage) { status = "Cancelled."; return; }
                if (error != null) { status = error; return; }
                response = res;
                outcomes = null;
                if (res.has_plan) SetPlan(res.plan, "Proposed by the commander");
                else { plan = null; planState = PlanState.None; }
                scroll = Vector2.zero;
            });
        }

        void OnStreamEvent(AiStreamEvent ev)
        {
            switch (ev.type)
            {
                case "started": liveStarted = true; break;
                case "tool_start":
                    liveLog.Add("[" + ev.step + "] " + ev.tool + "(" + (ev.arguments_json == "{}" ? "" : ev.arguments_json) + ") ...");
                    liveOk.Add(true);
                    break;
                case "tool_end":
                {
                    string head = "[" + ev.step + "] " + ev.tool + "(";
                    for (int i = liveLog.Count - 1; i >= 0; i--)
                    {
                        if (!liveLog[i].StartsWith(head) || !liveLog[i].EndsWith("...")) continue;
                        liveLog[i] = liveLog[i].Substring(0, liveLog[i].Length - 3) + "-> " + ev.status + "  " + ev.duration_ms.ToString("0.#") + " ms";
                        liveOk[i] = ev.status == "OK";
                        break;
                    }
                    break;
                }
                case "answer_delta": liveAnswer += ev.text; break;
                case "answer_reset": liveAnswer = ""; break;
            }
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
        /// <summary>The answer as it is typed and the tools as they run, until the final result replaces them.</summary>
        void DrawLive(float w)
        {
            GUILayout.Space(4f);
            UiFit.Label("COMMANDER'S ASSESSMENT", UiTheme.Header, w, 1);
            UiFit.Text(liveAnswer.Length > 0 ? liveAnswer : "...", UiTheme.Wrap, w);
            UiFit.Label("TOOL-CALL LOG (live)", UiTheme.Small, w, 1);
            for (int i = 0; i < liveLog.Count; i++)
                UiFit.LabelColored(liveLog[i], liveOk[i] ? Color.white : UiTheme.Bad, UiTheme.MonoLine, w, 1);
        }

        void DrawResponse(AiResponse res, float w)
        {
            GUILayout.Space(4f);
            UiFit.Label("COMMANDER'S ASSESSMENT", UiTheme.Header, w, 1);
            UiFit.Text(res.answer, UiTheme.Wrap, w);
            if (res.limited_confidence) UiFit.TextColored("Limited confidence: some state was unavailable or stale.", UiTheme.Gold, UiTheme.Small, w);
            if (res.security_flags != null && res.security_flags.Count > 0)
                UiFit.TextColored("SECURITY LOG: policy-bypass attempt recorded (" + string.Join(", ", res.security_flags) + "). No hidden data was available to the AI.", UiTheme.Bad, UiTheme.Wrap, w);
            if (!string.IsNullOrEmpty(res.error)) UiFit.TextColored("Agent error: " + res.error, UiTheme.Bad, UiTheme.Wrap, w);

            string header = "TOOL-CALL LOG (" + res.tool_log.Count + " calls, " + res.steps + " steps, " + res.latency_ms.ToString("0") + " ms, " + res.model +
                            (res.input_tokens > 0 ? ", " + res.input_tokens + "+" + res.output_tokens + " tokens" : "") +
                            (res.llm_turns > 0 ? ", " + res.llm_turns + " model turns (model " + res.llm_ms.ToString("0") + " ms, tools " + res.tool_ms.ToString("0") + " ms, start " + res.spawn_ms.ToString("0") + " ms)" : "") + ")";
            showTools = GUILayout.Toggle(showTools, UiFit.Safe(header, UiTheme.Toggle, w - 24f), UiTheme.Toggle, GUILayout.Width(w));
            if (!showTools) return;
            foreach (var t in res.tool_log)
            {
                string args = t.arguments_json == "{}" ? "" : t.arguments_json;
                string line = "[" + t.step + "] " + t.tool + "(" + args + ") -> " + t.status + "  " + t.duration_ms.ToString("0.#") + " ms" +
                              (string.IsNullOrEmpty(t.error) ? "" : "  " + t.error);
                // one line each (the full call is in the tooltip) - tool arguments are long and have no spaces to wrap at
                UiFit.LabelColored(line, t.status == "OK" ? Color.white : UiTheme.Bad, UiTheme.MonoLine, w, 1);
            }
            if (res.retrieved_sources.Count > 0)
                UiFit.Text("Knowledge retrieved: " + string.Join(", ", res.retrieved_sources), UiTheme.Mono, w);
            if (res.cited_sources.Count > 0)
                UiFit.Text("Cited in answer: " + string.Join(", ", res.cited_sources), UiTheme.Mono, w);
        }

        void DrawPlan(PlayerAgent me, ActionPlan pl, PlanState st, List<string> errors, List<ActionOutcome> outs, string origin, float w, bool interactive)
        {
            GUILayout.Space(6f);
            UiFit.Label("DIRECTIVE  -  " + origin.ToUpper(), UiTheme.Header, w, 1);
            UiFit.Text(string.IsNullOrEmpty(pl.summary) ? "(no summary)" : pl.summary, UiTheme.Wrap, w);
            UiFit.Text("Confidence: " + pl.confidence.ToString("0.00") +
                       (pl.evidence != null && pl.evidence.Count > 0 ? "   Evidence: " + string.Join(", ", pl.evidence) : ""), UiTheme.Small, w);

            if (st == PlanState.SchemaRejected)
            {
                UiFit.TextColored("REJECTED BY SCHEMA VALIDATION - cannot be approved or executed:", UiTheme.Bad, UiTheme.Wrap, w);
                foreach (var e in errors) UiFit.TextColored("x " + e, UiTheme.Bad, UiTheme.Mono, w);
                return;
            }

            // Live preview with the same validator that runs on approval.
            var preview = interactive && st == PlanState.Pending && World.IsPlaying ? new GameActionValidator(me, FogOfWar.Instance) : null;
            for (int i = 0; i < pl.actions.Count; i++)
            {
                var a = pl.actions[i];
                var cost = ActionPlanSchema.CostOf(a);
                UiFit.Text("[" + (i + 1) + "] " + ActionPlanSchema.Describe(a) + (cost != null ? "     Cost: " + GameDatabase.Catalog.Describe(cost, me.Faction) : ""), UiTheme.Label, w);
                UiFit.Text(a.reason, UiTheme.Indent, w);
                if (outs != null && i < outs.Count)
                {
                    var o = outs[i];
                    if (o.deferred != null) DrawDeferred(o.deferred, w);
                    else UiFit.TextColored(o.ok ? "SENT TO HOST" : "REJECTED BY VALIDATOR: " + o.reason, o.ok ? UiTheme.Good : UiTheme.Bad, UiTheme.Indent, w);
                }
                else if (preview != null)
                {
                    var v = preview.Validate(a);
                    if (!v.Ok) UiFit.TextColored("would be rejected now: " + v.Reason, UiTheme.Gold, UiTheme.Indent, w);
                    else if (v.WaitsFor != null) UiFit.TextColored("second step: runs when the " + AiDeferredActions.BuildingName(v.WaitsFor) + " is finished", UiTheme.Gold, UiTheme.Indent, w);
                }
                else if (!interactive && i % 2 == 0)
                    UiFit.TextColored("would be rejected now: Required technology missing: five_year_plan_with_a_long_id", UiTheme.Gold, UiTheme.Indent, w);
            }

            GUILayout.Space(4f);
            if (st == PlanState.Pending)
            {
                const float whyW = 92f;
                float half = (w - whyW - 2f * Gap) / 2f;
                GUILayout.BeginHorizontal();
                GUI.enabled = World.IsPlaying;
                if (UiFit.Button("APPROVE PLAN", "", half, 32f) && interactive) Approve(me);
                if (UiFit.Button("REJECT", "", half, 32f) && interactive) Reject();
                GUI.enabled = World.IsPlaying && !Gateway.Busy && response != null;
                if (UiFit.Button("ASK WHY", "", whyW, 32f) && interactive)
                    Ask("Explain briefly why you recommended this directive and which evidence it is based on: " + pl.summary, me, ZvezdaNetwork.Instance);
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }
            else if (st == PlanState.Approved) DrawApprovalSummary(outs, w);
            else if (st == PlanState.Rejected) UiFit.TextColored("REJECTED by the player - no command was sent, game state unchanged.", UiTheme.Gold, UiTheme.Wrap, w);
        }

        /// <summary>What happened to a second step: waiting for its building, sent after it was finished, refused then, or dropped.</summary>
        static void DrawDeferred(AiDeferredActions.Item item, float w)
        {
            string building = AiDeferredActions.BuildingName(item.WaitsFor);
            switch (item.Status)
            {
                case AiDeferredActions.State.Waiting:
                    UiFit.TextColored(item.WaitingForWorkers ? "WAITING - the " + building + " stands; waiting for the builders to be free" : "WAITING - runs when the " + building + " is finished", UiTheme.Gold, UiTheme.Indent, w);
                    break;
                case AiDeferredActions.State.Sent: UiFit.TextColored("SENT TO HOST (the " + building + " is finished)", UiTheme.Good, UiTheme.Indent, w); break;
                case AiDeferredActions.State.Refused: UiFit.TextColored("REJECTED BY VALIDATOR (after the " + building + "): " + item.Reason, UiTheme.Bad, UiTheme.Indent, w); break;
                default: UiFit.TextColored("NOT SENT: " + item.Reason, UiTheme.Bad, UiTheme.Indent, w); break;
            }
        }

        /// <summary>One honest line under an approved plan: what was sent, what waits for a building and what the validator refused.</summary>
        static void DrawApprovalSummary(List<ActionOutcome> outs, float w)
        {
            int sent = 0, waiting = 0, refused = 0;
            if (outs != null)
                foreach (var o in outs)
                {
                    if (o.deferred != null)
                    {
                        if (o.deferred.Status == AiDeferredActions.State.Waiting) waiting++;
                        else if (o.deferred.Status == AiDeferredActions.State.Sent) sent++;
                        else refused++;
                    }
                    else if (o.ok) sent++; else refused++;
                }
            string text = "APPROVED - " + sent + " sent through the normal command path"
                          + (waiting > 0 ? ", " + waiting + " waiting for a building" : "")
                          + (refused > 0 ? ", " + refused + " refused by the validator" : "") + ".";
            if (sent == 0 && waiting == 0) text = "APPROVED, but no action passed the validator - nothing was sent.";
            UiFit.TextColored(text, refused > 0 && sent == 0 && waiting == 0 ? UiTheme.Bad : refused > 0 ? UiTheme.Gold : UiTheme.Good, UiTheme.Wrap, w);
        }

        void Approve(PlayerAgent me)
        {
            // Second validation, against the state as it is NOW, then execution through RPC_Command.
            AiDeferredActions.Clear();                      // an older plan's second steps do not run beside this one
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
        void DrawDemoTools(PlayerAgent me, float w)
        {
            GUILayout.Space(8f);
            showDemo = GUILayout.Toggle(showDemo, "VALIDATION DEMO (inject test plans)", UiTheme.Toggle, GUILayout.Width(w));
            if (!showDemo) return;
            if (UiFit.Button("Schema test: unknown action type", "", w, 30f))
                Inject("{\"summary\":\"Win instantly\",\"confidence\":0.9,\"actions\":[{\"action_type\":\"DESTROY_ENEMY_BASE\",\"reason\":\"Because the model said so\"}]}", "Injected test");
            if (UiFit.Button("Schema test: negative unit count", "", w, 30f))
                Inject("{\"summary\":\"Train a negative army\",\"confidence\":0.7,\"actions\":[{\"action_type\":\"TRAIN_UNIT\",\"unit_type\":\"red_guard\",\"count\":-5,\"reason\":\"Negative count must be rejected\"}]}", "Injected test");
            if (UiFit.Button("Gameplay test: valid schema, impossible now (20 Katyushas)", "", w, 30f))
                Inject("{\"summary\":\"Mass rocket artillery\",\"confidence\":0.6,\"actions\":[{\"action_type\":\"TRAIN_UNIT\",\"unit_type\":\"katyusha\",\"count\":20,\"reason\":\"Well-formed but unaffordable or locked\"}]}", "Injected test");
            if (plan != null && UiFit.Button("Replay current plan as pending (approve it twice / after spending)", "", w, 30f))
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
