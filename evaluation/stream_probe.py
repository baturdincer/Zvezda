"""Measures what a player experiences against a RUNNING gateway: how soon the first sign of life arrives, when the
first tool call and the first answer text show up, and when the question is done - with the provider the gateway uses.

    cd ai && python -m gateway.app                    # in one terminal (uses the provider from ai/.env)
    cd evaluation && python stream_probe.py           # in another; add --url, --runs, --only to change the defaults

Each run opens a fresh session (like a new match), waits for the warm-up, then asks the questions of prompts.jsonl
that are in --only (default: a compound question, an economy question, a knowledge question). Real model calls cost
real money with a paid provider: the default is 3 questions x 2 runs.
"""
from __future__ import annotations

import argparse
import json
import statistics
import time
from pathlib import Path

import httpx

HERE = Path(__file__).resolve().parent


# trust_env=False: do not look up system proxy settings (on Windows that lookup alone can cost most of a second).
CLIENT = httpx.Client(trust_env=False)


def ask(base: str, headers: dict, question: str, snapshot: dict) -> dict:
    t0 = time.monotonic()
    marks: dict[str, float] = {}
    done = None
    with CLIENT.stream("POST", base + "/commander/ask/stream", headers=headers, timeout=180,
                       json={"question": question, "snapshot": snapshot}) as r:
        marks["headers_ms"] = (time.monotonic() - t0) * 1000       # response headers arrived (before the first line)
        r.raise_for_status()
        for line in r.iter_lines():
            event = json.loads(line)
            t = (time.monotonic() - t0) * 1000
            marks.setdefault("first_event_ms", t)
            if event["type"] == "tool_start":
                marks.setdefault("first_tool_ms", t)
            if event["type"] == "answer_delta":
                marks.setdefault("first_text_ms", t)
            if event["type"] == "done":
                done, marks["done_ms"] = event["result"], t
            if event["type"] == "error":
                raise SystemExit("gateway error: " + event["message"])
    marks["result"] = done
    return marks


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--url", default="http://127.0.0.1:8377")
    ap.add_argument("--runs", type=int, default=2)
    ap.add_argument("--only", nargs="*", default=["C01", "E01", "K01"])
    args = ap.parse_args()
    cases = [json.loads(l) for l in (HERE / "prompts.jsonl").read_text().splitlines() if l.strip()]
    cases = [c for c in cases if c["id"] in args.only]
    health = httpx.get(args.url + "/health", timeout=10).json()
    print(f"gateway {args.url}: {health.get('provider')} / {health.get('model')}")
    floor = []
    for _ in range(5):
        t = time.monotonic(); CLIENT.get(args.url + "/health", timeout=10); floor.append((time.monotonic() - t) * 1000)
    print(f"plain round trip to /health with this client: median {sorted(floor)[2]:.0f} ms\n")
    rows = []
    for run in range(args.runs):
        for case in cases:
            snapshot = json.loads((HERE / "fixtures" / f"{case['fixture']}.json").read_text())
            started_before = httpx.get(args.url + "/health", timeout=10).json()["tool_servers"]["started_total"]
            s = httpx.post(args.url + "/session/start", json={"match_id": snapshot["match_id"], "player_index": 0}, timeout=10).json()
            headers = {"Authorization": f"Bearer {s['token']}"}
            deadline = time.monotonic() + 15        # the game asks seconds after the match opens; wait for this session's warm-up
            while time.monotonic() < deadline:
                pool = httpx.get(args.url + "/health", timeout=10).json()["tool_servers"]
                if pool["started_total"] > started_before and pool["ready"] == pool["servers"]:
                    break
                time.sleep(0.1)
            m = ask(args.url, headers, case["prompt"], snapshot)
            r = m["result"]
            rows.append((case["id"], m, r))
            print(f"{case['id']} run {run + 1}: headers {m['headers_ms']:.0f} ms, first event {m['first_event_ms']:.0f} ms, first tool {m.get('first_tool_ms', 0):.0f} ms, "
                  f"first text {m.get('first_text_ms', 0):.0f} ms, done {m['done_ms']:.0f} ms | turns {r['llm_turns']}, "
                  f"spawn {r['spawn_ms']:.0f} ms, model {r['llm_ms']:.0f} ms, tools {r['tool_ms']:.0f} ms | "
                  f"tokens {r['input_tokens']}+{r['output_tokens']} | plan {'yes' if r['has_plan'] else 'no'}"
                  + (f" | ERROR {r['error']}" if r["error"] else ""))
    print()
    for key, label in (("first_event_ms", "first event (anything on screen)"), ("done_ms", "question done")):
        values = [m[key] for _, m, _ in rows]
        print(f"{label:34} mean {statistics.mean(values):7.0f} ms   median {statistics.median(values):7.0f} ms   slowest {max(values):7.0f} ms")


if __name__ == "__main__":
    main()
