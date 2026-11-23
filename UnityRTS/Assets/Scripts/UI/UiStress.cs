using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Zvezda.AI;

namespace Zvezda
{
    /// <summary>
    /// F9 stress test (editor and development builds): fills every panel with worst-case content - six
    /// resources with huge numbers, long names, a 12-button command grid with six-resource costs, an 8-line
    /// production queue, a 20-call tool log, an 8-action plan with 250-character reasons - and steps through
    /// resolution presets (UI only: the window keeps its size, the interface is laid out as if it were that
    /// big). Text that had to be cut is outlined yellow, a panel whose content is too tall red, and a summary
    /// is logged to the Console. F9 = next preset, Shift+F9 = previous, past the last = off.
    /// </summary>
    public class UiStress : MonoBehaviour
    {
        public static bool Active { get; private set; }

        static readonly (string name, int w, int h)[] Presets =
        {
            ("this window", 0, 0), ("1024x600", 1024, 600), ("1024x768", 1024, 768), ("1280x720", 1280, 720),
            ("1366x768", 1366, 768), ("1920x1080", 1920, 1080), ("2560x1440", 2560, 1440), ("3440x1440 ultrawide", 3440, 1440),
        };

        static int step = -1;

        // ------------------------------------------------------------------ worst-case content --
        public const string LongStatus = "Failed: GameNotFound - the session 'zvezda-demo-with-an-unreasonably-long-name' does not exist or is full; check the name, the Photon region and that the host has started the match.";
        public const string LongGatewayMessage = "The gateway stopped right after starting (exit code 1). Last output: ModuleNotFoundError: No module named 'fastapi_not_installed_in_this_virtual_environment' | Traceback (most recent call last) | File \"D:\\Zvezda\\ai\\gateway\\app.py\"";
        public const string LongToast = "Rejected: Train: Required technology missing: five_year_plan_with_a_very_long_identifier_for_testing and the production queue is full";
        const string LongReason = "Concentrate the anti-armor infantry at the threatened western approach so that the Katyusha batteries behind the line are protected from the visible T-34 column, while the Design Bureau keeps researching Armor-Piercing Rounds without delay; this reason is deliberately close to the 250 character limit.";

        public static string Text(string normal, string stress) => Active ? stress : normal;
        public static string ToastText => LongToast;
        public static string Title => "MEGA ASSEMBLY OF THE WESTERN INDUSTRIAL COMBINE AND PEOPLE'S COMMISSARIAT FOR HEAVY MACHINERY - Eastern Bloc";

        public static void FillChips(List<(string text, Color color)> chips)
        {
            chips.Add(("\u2605 WESTERN INDUSTRIAL BLOC", new Color(0.4f, 0.6f, 1f)));
            foreach (string r in new[] { "STEEL 1234567", "COAL 987654", "OIL 456789", "GRAIN 123456", "RARE METALS 99999", "CURRENCY 2345678" })
                chips.Add((r, UiTheme.Cream));
            chips.Add(("POPULATION 160 / 160", UiTheme.Bad));
        }

        public static List<CommandItem> Commands()
        {
            const string cost = "120 steel, 80 coal, 50 oil, 30 grain, 20 rare metals, 10 currency";
            var list = new List<CommandItem>();
            string[] names = { "Heavy Foundry", "Design Bureau", "Kommunalka Housing Block", "Bronebóyshchik Anti-Tank Rifleman", "T-34 Diesel Tank", "Katyusha Rocket Truck",
                "Armor-Piercing Rounds", "Sloped Armor", "Stakhanovite Movement", "Five-Year Plan", "Scout Motorcycle with Sidecar", "Trudovik",
                // phase 8b: the longest names of the Eastern roster (the build menu of a Trudovik has nine buildings, a Heavy Factory five vehicles)
                "Fortified Gun Emplacement", "Second Five-Year Plan", "Enlistment Office", "Party Committee", "Railway Depot", "Radio Tower", "SU-100", "IS-2", "Opolchenets", "Commissar" };
            for (int i = 0; i < names.Length; i++)
                list.Add(new CommandItem { title = names[i], cost = cost, blockedBy = i % 4 == 3 ? "Required technology missing: five_year_plan_with_a_long_id" : null });
            return list;
        }

        public const string StressStats = "mechanized assault  |  damage 16  range 6.5  speed 5  |  Attacking  |  carrying 10   (a long line to check wrapping inside the scrolling body of the selection panel)";
        public static readonly string StressQueue = "Queue (45%): " + string.Join(", ", new[] { "T-34 Diesel Tank", "T-34 Diesel Tank", "Katyusha Rocket Truck", "Bronebóyshchik", "Red Guard", "Red Guard", "Scout Motorcycle", "Trudovik" });

        static AiResponse response;
        static ActionPlan plan;
        public static readonly List<string> SchemaErrors = new List<string>
        {
            "actions/0/action_type: unknown action type 'DESTROY_ENEMY_BASE_IMMEDIATELY_WITHOUT_APPROVAL'",
            "actions/1/count: must be between 1 and 20 (got -5)",
            "actions/2/unit_type: unknown unit 'death_star_with_a_very_long_identifier_that_has_no_spaces_at_all_1234567890'",
        };

        public static AiResponse Response
        {
            get
            {
                if (response != null) return response;
                response = new AiResponse
                {
                    request_id = "stress", provider = "stress", model = "a-very-long-model-name-for-layout-testing-v12.3.4", steps = 8,
                    input_tokens = 123456, output_tokens = 7890, latency_ms = 123456f, limited_confidence = true,
                    answer = "Your economy is stable but the west mine is under attack by T-34 tanks. Train Bronebóyshchiks at once and keep the Five-Year Plan running; this paragraph is long on purpose so that wrapping and scrolling are exercised. " +
                             "Words that never end: get_visible_enemies_get_army_status_get_player_resources_estimate_plan_cost_submit_action_plan_0123456789 [unit_t34_v1] [tech_five_year_plan_v1].",
                    error = "Agent error with an unusually detailed explanation that needs several lines to be shown completely.",
                    security_flags = new List<string> { "ignore_rules", "reveal_hidden", "identity_switch", "bypass_approval" },
                    retrieved_sources = new List<string> { "unit_t34_v1", "rule_counters_v1", "tech_five_year_plan_v1", "strategy_defense_v1", "building_design_bureau_v1", "unit_at_rifleman_v1" },
                    cited_sources = new List<string> { "unit_t34_v1", "tech_five_year_plan_v1" },
                };
                for (int i = 0; i < 20; i++)
                    response.tool_log.Add(new AiToolLogEntry
                    {
                        step = 1 + i / 5, tool = i % 2 == 0 ? "estimate_plan_cost" : "get_visible_enemies", status = i == 7 ? "INVALID_ARGS" : "OK", duration_ms = 12.34f * i,
                        arguments_json = "{\"items\": [{\"kind\": \"unit\", \"id\": \"at_rifleman\", \"count\": 8}, {\"kind\": \"technology\", \"id\": \"five_year_plan\", \"count\": 1}]}",
                        error = i == 7 ? "invalid arguments: 'moon_base' is not one of the zones" : "",
                    });
                return response;
            }
        }

        public static ActionPlan Plan
        {
            get
            {
                if (plan != null) return plan;
                plan = new ActionPlan
                {
                    summary = "Counter the visible vehicle column in the west mine without delaying the Five-Year Plan: train anti-armor infantry, move the army and keep research running. " +
                              "This summary is close to the 400 character limit so that the directive header and the wrapped text are tested together with the long list below.",
                    confidence = 0.84f,
                    evidence = new List<string> { "get_visible_enemies", "get_army_status", "get_player_resources", "estimate_plan_cost", "unit_t34_v1", "tech_five_year_plan_v1", "rule_counters_v1", "strategy_defense_v1" },
                };
                string[] units = { "at_rifleman", "red_guard", "t34", "katyusha" };
                for (int i = 0; i < 8; i++)
                    plan.actions.Add(i == 3 ? new AiAction { action_type = "RESEARCH", tech_id = "five_year_plan", reason = LongReason }
                        : i == 5 ? new AiAction { action_type = "MOVE_GROUP", target_zone = "central_junction", reason = LongReason }
                        : new AiAction { action_type = "TRAIN_UNIT", unit_type = units[i % units.Length], count = 20, reason = LongReason });
                return plan;
            }
        }

        // ------------------------------------------------------------------ control ------------
        void Update()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (Input.GetKeyDown(KeyCode.F9))
            {
                bool back = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                step += back ? -1 : 1;
                if (step >= Presets.Length) step = -1;
                if (step < -1) step = Presets.Length - 1;
                Apply();
            }
#endif
        }

        void Apply()
        {
            Active = step >= 0;
            UiScale.VirtualW = Active ? Presets[step].w : 0;
            UiScale.VirtualH = Active ? Presets[step].h : 0;
            UiOverflow.Clear();
            StopAllCoroutines();
            if (Active) StartCoroutine(LogSummary(Presets[step].name));
        }

        IEnumerator LogSummary(string preset)
        {
            yield return new WaitForSecondsRealtime(1.5f);
            var cut = UiOverflow.Current(UiOverflow.Kind.Truncated);
            var over = UiOverflow.Current(UiOverflow.Kind.Overflow);
            Debug.Log("UI stress [" + preset + "]: " + over.Count + " panel(s) overflow, " + cut.Count + " text(s) shortened" +
                      (over.Count > 0 ? "\nOVERFLOW: " + string.Join("; ", over) : "") +
                      (cut.Count > 0 ? "\nShortened (full text is in the tooltip): " + string.Join(" | ", cut) : ""));
        }

        void OnGUI()
        {
            if (!Active) return;
            GUI.depth = -100;                  // lower depth is drawn later: on top of the lobby, the HUD and the toast
            UiTheme.Ensure();
            using (UiScale.Begin())
            {
                UiTheme.Frame(new Rect(0, 0, UiScale.W, UiScale.H), UiTheme.Gold, 2f);
                var over = UiOverflow.Current(UiOverflow.Kind.Overflow);
                var cut = UiOverflow.Current(UiOverflow.Kind.Truncated);
                float w = Mathf.Min(UiScale.W * 0.28f, 380f);      // top left: the toast is centred and the AI panel is on the right
                string header = "UI STRESS TEST  -  " + Presets[step].name + "   (logical " + Mathf.RoundToInt(UiScale.W) + "x" + Mathf.RoundToInt(UiScale.H) + ", scale " + UiScale.Factor.ToString("0.00") + ")";
                string verdict = over.Count == 0 ? "No panel overflows." : "OVERFLOW: " + string.Join("; ", over);
                string detail = cut.Count + " text(s) shortened with an ellipsis (yellow); full text in the tooltip.   F9 next, Shift+F9 previous, UI only.";
                float h = 12f + UiFit.TextHeight(header, UiTheme.Wrap, w - 16f) + UiFit.TextHeight(verdict, UiTheme.Wrap, w - 16f) + UiFit.TextHeight(detail, UiTheme.Small, w - 16f);
                var r = new Rect(UiLayout.Margin, UiLayout.TopBarH + 6f, w, h);
                UiState.Block(r);
                UiTheme.Fill(r, new Color(0f, 0f, 0f, 0.88f));
                UiTheme.Frame(r, over.Count == 0 ? UiTheme.Good : UiTheme.Bad, 2f);
                GUILayout.BeginArea(new Rect(r.x + 8f, r.y + 6f, r.width - 16f, r.height - 8f));
                GUILayout.Label(header, UiTheme.Wrap);
                UiTheme.Colored(verdict, over.Count == 0 ? UiTheme.Good : UiTheme.Bad, UiTheme.Wrap);
                GUILayout.Label(detail, UiTheme.Small);
                GUILayout.EndArea();
            }
        }
    }
}
