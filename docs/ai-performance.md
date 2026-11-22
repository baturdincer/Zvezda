# AI commander: speed (phase 2)

All numbers below come from the **offline rule-based test double** (`--provider mock`) unless a row says otherwise.
No real LLM could be measured in the build environment (no API key, no network to the model providers), so the
model-turn time is either absent or *simulated* (`--simulate-llm-ms`). What is real in every row: process start,
MCP handshake, tool calls, validation and bookkeeping. Real LLM numbers: see "Measure it yourself".

## Where the time went (baseline, measured first)

| Per question (mean) | Baseline | After | Change |
|---|---|---|---|
| Fixed overhead, warm (tool server start + handshake) | 624 ms spawn, 835 ms total | 0 ms spawn, 31 ms total | **-96 % / -95 %** |
| First question after `/session/start` | 690 ms | hidden by the warm-up that runs while the lobby loads | |
| Model turns, compound question | 3.25 | 2.00 | **-38 %** |
| Fixed prompt prefix (system prompt + tool specs, per model turn) | ~2827 tokens | ~1783 tokens | **-37 %** (chars/4 estimate) |
| Total with 2500 ms simulated per model turn | 9181 ms | 5035 ms | **-45 %** |
| First visible feedback (stream `started` event) | n/a (silent until done) | ~20 ms (max 26 ms) | target < 0.5 s met |

Accuracy columns were unchanged: tool accuracy 100 %, plans schema-valid 10/10, no hidden-state leaks.
Raw data: `evaluation/results/baseline-mock*`, `pool-mock*`, `stream-probe-mock-sim2500.txt`,
`prompt-stats-*.txt`.

## What changed

1. **Timing breakdown** in `AgentResult` (`spawn_ms`, `llm_ms`, `tool_ms`, `llm_turns`, per-step timings), shown in the
   eval summary and the Unity tool-log header.
2. **Persistent tool servers** (`agent/server_pool.py`): one MCP process per session, started in the background by
   `/session/start`, closed after 5 min idle, at most 16 alive (least recently used goes first), a dead process is replaced
   and the call retried once, everything is closed when the gateway stops. The request id is **no longer an
   environment variable**: the gateway writes the active request into the store before each question and the tool
   server reads it on every call. It is never a tool argument, so the model cannot choose or change it.
3. **Fewer model turns**: `submit_action_plan(message, plan)` is a terminal tool; an accepted plan ends the loop and
   `message` is the answer. Independent reads are requested in the same turn and run in parallel.
   `estimate_plan_cost` stays available but is optional (the submit result already contains cost and legality).
4. **Streaming**: `POST /commander/ask/stream` (NDJSON: `started`, `step`, `tool_start`, `tool_end`, `answer_delta`,
   `answer_reset`, `done`/`error`). OpenAI and Claude providers stream and rebuild tool-call deltas. Closing the
   connection (CANCEL in the panel) stops the model call and discards that session's tool server.
   `/commander/ask` still works.
5. **One persistent `httpx.Client`** in the OpenAI provider (keep-alive, no TLS handshake per step).
6. **Token diet**: shorter tool and system text, empty fields dropped from results, freshness metadata only when stale,
   stable prefix (Claude: `cache_control`; OpenAI: automatic prefix caching).
7. **Warm-up**: `/session/start` starts the session's tool server (which loads the RAG index) without blocking.

## Limits of these measurements

- The mock produces text instantly and then waits, so it cannot show *within-turn* streaming; the typing effect is only
  testable with a real provider.
- With simulated 2500 ms per turn the saving is the removed spawn plus the removed turn; a real model's turn time
  also depends on output length, which the shorter prefix and terminal tool reduce further.

## Measure it yourself (real LLM, one command)

```bash
cd ai && python -m gateway.app        # terminal 1 (uses the provider from ai/.env)
cd evaluation && python stream_probe.py --url http://127.0.0.1:8377 --runs 2 --only C01 E01 K01   # terminal 2
```

It prints, per question, time to first event, first tool, first answer text, done, and the model/tool split.
For the full table: `cd evaluation && python run_eval.py --provider openai --out results/openai-after`.
