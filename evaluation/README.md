# Evaluation

| File | Purpose |
|---|---|
| `prompts.jsonl` | 16 labelled prompts: 4 economy, 4 combat, 2 technology, 2 knowledge-only, 2 security, 2 stale-state |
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
