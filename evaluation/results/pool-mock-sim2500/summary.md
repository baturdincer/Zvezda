# Evaluation summary - provider `mock`, model `mock-rules-v1`

> **These numbers come from the offline rule-based test double, not from an LLM.** They show that
> the pipeline and the harness work. Re-run with a real provider for the report.

> Mode: **warm** - the tool server of each session was started before the question, as `/session/start` does.

> **Simulated model latency: 2500 ms per model turn** (ZVEZDA_MOCK_LLM_DELAY_MS). Everything else is real:
> process start, MCP calls, validation, bookkeeping. The simulated part scales with the number of model turns.

## Where the time goes (mean per prompt)

| Phase | ms | Share |
|---|---|---|
| Tool server ready (spawn + MCP handshake) | 0 | 0% |
| Waiting for the model | 5002 | 99% |
| Executing tools | 24 | 0% |
| Other (validation, bookkeeping) | 8 | 0% |
| **Total** | **5035** | |
| Model turns (mean) | 2.00 | |

| Metric | Value |
|---|---|
| Prompts evaluated | 3 |
| End-to-end latency, mean | 5035 ms |
| End-to-end latency, median | 5036 ms |
| End-to-end latency, slowest | 5050 ms (C01) |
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
| E01 | economy | get_player_resources | get_player_resources, submit_action_plan | yes | True | 0/2 | 2 | 5036 |
| C01 | combat | get_army_status, get_player_resources, get_visible_enemies | get_visible_enemies, get_army_status, get_player_resources, get_technology_status, search_game_knowledge, submit_action_plan | yes | True | 0/2 | 2 | 5050 |
| K01 | knowledge | search_game_knowledge | search_game_knowledge | yes | - | 0/0 | 2 | 5018 |

## Failures to discuss

- none in this run
