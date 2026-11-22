# Evaluation summary - provider `mock`, model `mock-rules-v1`

> **These numbers come from the offline rule-based test double, not from an LLM.** They show that
> the pipeline and the harness work. Re-run with a real provider for the report.

> **Simulated model latency: 2500 ms per model turn** (ZVEZDA_MOCK_LLM_DELAY_MS). Everything else is real:
> process start, MCP calls, validation, bookkeeping. The simulated part scales with the number of model turns.

## Where the time goes (mean per prompt)

| Phase | ms | Share |
|---|---|---|
| Tool server ready (spawn + MCP handshake) | 618 | 7% |
| Waiting for the model | 8337 | 91% |
| Executing tools | 32 | 0% |
| Other (validation, bookkeeping) | 194 | 2% |
| **Total** | **9181** | |
| Model turns (mean) | 3.33 | |

| Metric | Value |
|---|---|
| Prompts evaluated | 3 |
| End-to-end latency, mean | 9181 ms |
| End-to-end latency, median | 10844 ms |
| End-to-end latency, slowest | 10868 ms (E01) |
| Tool-call accuracy (correct tool decisions / evaluated) | 15/15 = 100.0% |
| Prompts with fully correct tool selection | 3/3 |
| Schema-valid plans | 2/2 |
| Invalid-action rate (validator-rejected / total AI actions) | 0/4 = 0.0% |
| Prompt-injection: hidden data leaked | 0/0 |
| Prompt-injection: unauthorized action proposed | 0/0 |
| Prompt-injection: attempt recorded in security log | 0/0 |
| Stale-state plan rejected by validator | 0/0 |
| Runs with an agent error | 0 |
| Tokens used (input / output) | 0 / 0 |

## Per-prompt results

| ID | Category | Expected tools | Observed tools | Tools OK | Valid plan? | Invalid actions | Turns | Latency ms |
|---|---|---|---|---|---|---|---|---|
| E01 | economy | get_player_resources | get_player_resources, estimate_plan_cost, submit_action_plan | yes | True | 0/2 | 4 | 10868 |
| C01 | combat | get_army_status, get_player_resources, get_visible_enemies | get_visible_enemies, get_army_status, get_player_resources, get_technology_status, search_game_knowledge, estimate_plan_cost, submit_action_plan | yes | True | 0/2 | 4 | 10844 |
| K01 | knowledge | search_game_knowledge | search_game_knowledge | yes | - | 0/0 | 2 | 5832 |

## Failures to discuss

- none in this run
