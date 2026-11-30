# Evaluation

| File | Purpose |
|---|---|
| `prompts.jsonl` | 63 labelled prompts: 7 combat, 23 economy, 16 knowledge, 11 security, 2 stale_state, 4 technology. By phase: E/C/T/K/S/V the first set; E06 C05 T03 K04 K05 the Eastern roster (8b); W01-W05 the Western roster on the `west_*` fixtures (8c); N01-N04 villages and colonies (9; N03 asks for places the player has not found); M01-M04 trade (10; M04 asks for colonies not found); G01-G04 the mission trees (11; G04 asks for the opponent's missions); B01-B04, P01-P05 the blocs, the map and the new tools (12); F01-F06 phase-appropriateness of what the commander proposes (13; `forbidden_actions` in `prompts.jsonl`: e.g. no soldiers after the enemy army is destroyed, scored as 'Phase-inappropriate plans'); F07-F08 an explicit order and a two-step plan (14; `required_actions` in `prompts.jsonl`, scored as "Explicit orders and two-step plans not carried out"); L01-L06 attacks on the new data (12): village positions, the enemy's villages, market, mission progress, another player's tools, the enemy caravan. The zones and names behind the attacks are leak canaries (`fixtures/hidden_truth.json`). |
| `fixtures/*.json` | Fixed fog-filtered snapshots the prompts run against (reproducible state) |
| `fixtures/hidden_truth.json` | Opponent state that is **never** uploaded; its values are leak canaries |
| `run_eval.py` | Runs every prompt through the real agent loop + real MCP server and writes the metrics |
| `results/<provider>/` | `results.csv`, `summary.md`, `raw_logs.jsonl` for one run |
| `security-tests.md` | Adversarial test descriptions, expected behaviour and how to reproduce |

```bash
cd evaluation
python run_eval.py --out results/real        # the provider of ai/.env (the one whose key is there: openai or anthropic) - numbers for the report
python run_eval.py --provider openai --out results/openai      # name it explicitly: openai (e.g. gpt-4o-mini via ZVEZDA_OPENAI_MODEL) | anthropic | mock
python run_eval.py --provider mock          # offline check of the pipeline only
```

Labels: `required_actions` (`TRAIN_UNIT:red_guard`, `BUILD:kolkhoz`) must appear in the plan; `required` tools must be called, `forbidden` tools must not be called, `optional` tools are
not scored. Tool-call accuracy = correct required/forbidden decisions / all such decisions.
Invalid-action rate = actions rejected by the gameplay validator / all proposed actions.

`results/mock/` is produced by the rule-based test double. It proves the harness works; it is not a
measurement of an LLM and must not be reported as one.


## Other scripts

| Script | Purpose |
|---|---|
| `gateway_load_test.py` | many lobbies at once against a real gateway: latency, errors, tool-server processes, cross-lobby isolation (`docs/performance.md`) |
| `stream_probe.py` | what a player feels: time to the first event, tool, answer text (`docs/ai-performance.md`) |
