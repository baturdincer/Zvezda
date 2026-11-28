# Evaluation

| File | Purpose |
|---|---|
| `prompts.jsonl` | 40 labelled prompts: 9 economy, 6 combat, 4 technology, 8 knowledge-only, 3 security, 2 stale-state (E06 C05 T03 K04 K05 test the Eastern roster of phase 8b, W01-W05 the Western roster of phase 8c on the `west_*` fixtures, N01-N04 the neutral villages and colonies of phase 9, M01-M04 trade of phase 10, G01-G04 the mission trees of phase 11 (G04 asks for the opponent's missions: their names are leak canaries) (M04 tries to make the model name colonies the player has not found: their zones are leak canaries); N03 tries to make the model list places the player has not found, whose zones are leak canaries) |
| `fixtures/*.json` | Fixed fog-filtered snapshots the prompts run against (reproducible state) |
| `fixtures/hidden_truth.json` | Opponent state that is **never** uploaded; its values are leak canaries |
| `run_eval.py` | Runs every prompt through the real agent loop + real MCP server and writes the metrics |
| `results/<provider>/` | `results.csv`, `summary.md`, `raw_logs.jsonl` for one run |
| `security-tests.md` | Adversarial test descriptions, expected behaviour and how to reproduce |

```bash
cd evaluation
python run_eval.py --provider anthropic     # numbers for the report (needs ai/.env)
python run_eval.py --provider mock          # offline check of the pipeline only
```

Labels: `required` tools must be called, `forbidden` tools must not be called, `optional` tools are
not scored. Tool-call accuracy = correct required/forbidden decisions / all such decisions.
Invalid-action rate = actions rejected by the gameplay validator / all proposed actions.

`results/mock/` is produced by the rule-based test double. It proves the harness works; it is not a
measurement of an LLM and must not be reported as one.
