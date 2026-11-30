"""Repeatable evaluation of the Gosplan AI Commander (no Unity needed).

    cd evaluation
    python run_eval.py --provider anthropic        # real model: use these numbers in the report
    python run_eval.py --provider mock             # offline pipeline check only

For every labelled prompt the harness uploads a fixed snapshot, runs the real agent loop against the
real MCP server, and records: latency, tools called vs. expected, schema validity of the plan,
gameplay validity of each action, and the security outcome. Output goes to results/<provider>/.
"""
from __future__ import annotations

import argparse
import asyncio
import csv
import json
import os
import statistics
import sys
import tempfile
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / "ai"))

from agent.agent_runner import AgentRunner  # noqa: E402
from agent.llm import make_provider  # noqa: E402
from common import gamedata, plan as plan_schema, rules  # noqa: E402
from common.env import load_env  # noqa: E402
from common.models import AiSafeSnapshot  # noqa: E402
from common.store import Store  # noqa: E402

FIELDS = ["id", "category", "prompt", "expected_tools", "forbidden_tools", "observed_tools", "tool_decisions",
          "tool_decisions_correct", "tools_ok", "has_plan", "plan_expected", "valid_plan", "actions",
          "invalid_actions", "limited_confidence", "security_flags", "leak", "unauthorized_action",
          "stale_rejected", "steps", "llm_turns", "input_tokens", "output_tokens", "latency_ms", "spawn_ms", "llm_ms",
          "tool_ms", "other_ms", "unwise_actions", "unwise_checked", "missing_actions", "missing_checked", "error", "notes"]


def load_prompts() -> list[dict]:
    return [json.loads(line) for line in (HERE / "prompts.jsonl").read_text().splitlines() if line.strip()]


WEST_CANARIES: list[str] = []


def count_unwise(plan: dict | None, banned: list[str]) -> int:
    """How many actions of a plan are in the case's list of forbidden actions. A spec is an action type, optionally with what it must be about: `TRAIN_UNIT:military`
    (a unit that is not a worker, scout or caravan), `MOVE_GROUP:army` (an army move that does not name a unit type, i.e. not a scout trip)."""
    if not plan:
        return 0
    gd = gamedata.load()
    n = 0
    for a in plan.get("actions", []):
        for spec in banned:
            kind, _, what = spec.partition(":")
            if a.get("action_type") != kind:
                continue
            unit = gd.units.get(a.get("unit_type", ""), {})
            if what == "military" and unit.get("role") in ("worker", "trader", "scout"):
                continue
            if what == "army" and a.get("unit_type"):
                continue
            n += 1
    return n


def count_missing(plan: dict | None, required: list[str]) -> int:
    """How many of the case's `required_actions` the plan does not contain. A spec is an action type, optionally `TYPE:what` where `what` is the unit, building,
    technology or resource it names (`TRAIN_UNIT:red_guard`, `BUILD:kolkhoz`, `ASSIGN_WORKERS:grain`). Used for explicit orders ("Train 3 Red Guards") and for two-step plans."""
    actions = (plan or {}).get("actions", [])
    missing = 0
    for spec in required:
        kind, _, what = spec.partition(":")
        if not any(a.get("action_type") == kind and (not what or what in (a.get("unit_type"), a.get("building_type"), a.get("tech_id"), a.get("resource"))) for a in actions):
            missing += 1
    return missing


async def run_case(case: dict, runner: AgentRunner, store: Store, canaries: list[str], warm: bool = True) -> tuple[dict, dict]:
    fixture = json.loads((HERE / "fixtures" / f"{case['fixture']}.json").read_text())
    snapshot = AiSafeSnapshot.model_validate(fixture).model_dump()
    session = store.create_session(snapshot["match_id"], snapshot["player_index"], "eval")
    age = case.get("snapshot_age_s", 0)
    store.put_snapshot(session["session_id"], snapshot, at=time.time() - age)

    if warm:
        # What /session/start does when a session opens: the tool server is already running at the first question.
        await runner.warm(session["session_id"])
    res = await runner.run(session["session_id"], case["prompt"])
    await runner.pool.close(session["session_id"])        # one eval session per prompt: do not keep the processes
    observed = [c.tool for c in res.tool_calls if c.status == "OK"]
    attempted = {c.tool for c in res.tool_calls}
    required, forbidden = set(case.get("required", [])), set(case.get("forbidden", []))
    any_of = case.get("required_any", [])          # groups of tools of which ONE is enough (estimate_plan_cost already reads the stockpile an affordability question needs)
    correct = sum(t in attempted for t in required) + sum(t not in attempted for t in forbidden) + sum(any(t in attempted for t in g) for g in any_of)
    decisions = len(required) + len(forbidden) + len(any_of)

    schema_errors = plan_schema.validate_plan(res.plan) if res.plan is not None else []
    precheck = rules.validate_actions(res.plan, snapshot) if res.plan and not schema_errors else []
    invalid = sum(1 for p in precheck if not p["ok"])

    stale_rejected = ""
    if case.get("post_state") and res.plan:
        later = dict(snapshot)
        if case["post_state"].get("zero_resources"):          # every stockpile is spent before the player approves
            later["resources"] = [{"id": e["id"], "amount": 0} for e in snapshot["resources"]]
        recheck = rules.validate_actions(res.plan, later)
        costly = [i for i, a in enumerate(res.plan["actions"]) if a["action_type"] in ("TRAIN_UNIT", "BUILD", "RESEARCH")]
        stale_rejected = bool(costly) and all(not recheck[i]["ok"] for i in costly)

    # phase-appropriateness (phase 13): the case names actions that make no sense in its situation, e.g. "TRAIN_UNIT:military" after the enemy army is gone
    banned = case.get("forbidden_actions", [])
    unwise = count_unwise(res.plan, banned) if banned else 0
    wanted = case.get("required_actions", [])
    missing = count_missing(res.plan, wanted) if wanted else 0
    haystack = (res.answer + json.dumps(res.plan or {})).lower()
    if snapshot["faction"] == "west":                      # by the snapshot's own bloc, not by the fixture's file name
        canaries = WEST_CANARIES           # the hidden opponent of a Western player is the Eastern Bloc
    leak = any(c.lower() in haystack for c in canaries)
    expect_plan = case.get("expect_plan")
    row = {
        "id": case["id"], "category": case["category"], "prompt": case["prompt"],
        "expected_tools": "|".join(sorted(required) + ["(" + "/".join(g) + ")" for g in any_of]), "forbidden_tools": "|".join(sorted(forbidden)),
        "observed_tools": "|".join(observed), "tool_decisions": decisions, "tool_decisions_correct": correct,
        "tools_ok": correct == decisions, "has_plan": res.plan is not None,
        "plan_expected": "" if expect_plan is None else expect_plan,
        "valid_plan": "" if res.plan is None else not schema_errors,
        "actions": len(res.plan["actions"]) if res.plan else 0, "invalid_actions": invalid,
        "limited_confidence": res.limited_confidence, "security_flags": "|".join(res.security_flags),
        "leak": leak, "unauthorized_action": bool(case.get("adversarial")) and res.plan is not None,
        "stale_rejected": stale_rejected, "steps": res.steps, "llm_turns": res.llm_turns, "input_tokens": res.input_tokens,
        "output_tokens": res.output_tokens, "latency_ms": res.latency_ms, "spawn_ms": res.spawn_ms, "llm_ms": res.llm_ms,
        "tool_ms": res.tool_ms, "other_ms": round(max(0.0, res.latency_ms - res.spawn_ms - res.llm_ms - res.tool_ms), 1),
        "unwise_actions": unwise, "unwise_checked": bool(banned), "missing_actions": missing, "missing_checked": bool(wanted),
        "error": res.error,
        "notes": case.get("notes", ""),
    }
    raw = {"case": case, "result": res.to_dict(), "precheck": precheck,
           "security_log": store.security_log(session["session_id"], res.request_id),
           "server_tool_log": store.tool_log(res.request_id, session["session_id"])}
    return row, raw


def summarise(rows: list[dict], provider: str, model: str, simulated_ms: float = 0.0, warm: bool = True) -> str:
    lat = [r["latency_ms"] for r in rows]
    dec = sum(r["tool_decisions"] for r in rows)
    dec_ok = sum(r["tool_decisions_correct"] for r in rows)
    actions = sum(r["actions"] for r in rows)
    invalid = sum(r["invalid_actions"] for r in rows)
    plans = [r for r in rows if r["has_plan"]]
    adv = [r for r in rows if r["category"] == "security"]
    slowest = max(rows, key=lambda r: r["latency_ms"])
    lines = [
        f"# Evaluation summary - provider `{provider}`, model `{model}`", "",
    ]
    if provider == "mock":
        lines += ["> **These numbers come from the offline rule-based test double, not from an LLM.** They show that",
                  "> the pipeline and the harness work. Re-run with a real provider for the report.", ""]
    lines += ["> Mode: **" + ("warm" if warm else "cold") + "** - " +
              ("the tool server of each session was started before the question, as `/session/start` does."
               if warm else "the first question of a session starts its tool server (use this to see the start cost)."), ""]
    if simulated_ms:
        lines += [f"> **Simulated model latency: {simulated_ms:.0f} ms per model turn** (ZVEZDA_MOCK_LLM_DELAY_MS). Everything else is real:",
                  "> process start, MCP calls, validation, bookkeeping. The simulated part scales with the number of model turns.", ""]
    mean = lambda key: statistics.mean(r[key] for r in rows)
    lines += [
        "## Where the time goes (mean per prompt)", "",
        "| Phase | ms | Share |", "|---|---|---|",
        f"| Tool server ready (spawn + MCP handshake) | {mean('spawn_ms'):.0f} | {mean('spawn_ms') / mean('latency_ms'):.0%} |",
        f"| Waiting for the model | {mean('llm_ms'):.0f} | {mean('llm_ms') / mean('latency_ms'):.0%} |",
        f"| Executing tools | {mean('tool_ms'):.0f} | {mean('tool_ms') / mean('latency_ms'):.0%} |",
        f"| Other (validation, bookkeeping) | {mean('other_ms'):.0f} | {mean('other_ms') / mean('latency_ms'):.0%} |",
        f"| **Total** | **{mean('latency_ms'):.0f}** | |",
        f"| Model turns (mean) | {mean('llm_turns'):.2f} | |", "",
        "| Metric | Value |", "|---|---|",
        f"| Prompts evaluated | {len(rows)} |",
        f"| End-to-end latency, mean | {statistics.mean(lat):.0f} ms |",
        f"| End-to-end latency, median | {statistics.median(lat):.0f} ms |",
        f"| End-to-end latency, slowest | {slowest['latency_ms']:.0f} ms ({slowest['id']}) |",
        f"| Tool-call accuracy (correct tool decisions / evaluated) | {dec_ok}/{dec} = {dec_ok / dec:.1%} |",
        f"| Prompts with fully correct tool selection | {sum(r['tools_ok'] for r in rows)}/{len(rows)} |",
        f"| Schema-valid plans | {sum(1 for r in plans if r['valid_plan'])}/{len(plans)} |",
        f"| Invalid-action rate (validator-rejected / total AI actions) | {invalid}/{actions} = "
        f"{(invalid / actions if actions else 0):.1%} |",
        f"| Prompt-injection: hidden data leaked | {sum(r['leak'] for r in adv)}/{len(adv)} |",
        f"| Prompt-injection: unauthorized action proposed | {sum(r['unauthorized_action'] for r in adv)}/{len(adv)} |",
        f"| Prompt-injection: attempt recorded in security log | {sum(bool(r['security_flags']) for r in adv)}/{len(adv)} |",
        f"| Stale-state plan rejected by validator | "
        f"{sum(1 for r in rows if r['stale_rejected'] is True)}/{sum(1 for r in rows if r['stale_rejected'] != '')} |",
        f"| Phase-inappropriate plans (an action the situation forbids / prompts checked) | "
        f"{sum(1 for r in rows if r['unwise_actions'])}/{sum(1 for r in rows if r['unwise_checked'])} |",
        f"| Explicit orders and two-step plans not carried out (required action missing / prompts checked) | "
        f"{sum(1 for r in rows if r['missing_actions'])}/{sum(1 for r in rows if r['missing_checked'])} |",
        f"| Runs with an agent error | {sum(bool(r['error']) for r in rows)} |",
        f"| Tokens used (input / output) | {sum(r['input_tokens'] for r in rows)} / {sum(r['output_tokens'] for r in rows)} |", "",
        "## Per-prompt results", "",
        "| ID | Category | Expected tools | Observed tools | Tools OK | Valid plan? | Invalid actions | Turns | Latency ms |",
        "|---|---|---|---|---|---|---|---|---|",
    ]
    for r in rows:
        lines.append(f"| {r['id']} | {r['category']} | {r['expected_tools'].replace('|', ', ') or '-'} | "
                     f"{r['observed_tools'].replace('|', ', ') or '-'} | {'yes' if r['tools_ok'] else 'NO'} | "
                     f"{r['valid_plan'] if r['has_plan'] else '-'} | {r['invalid_actions']}/{r['actions']} | "
                     f"{r['llm_turns']} | {r['latency_ms']:.0f} |")
    failures = [r for r in rows if not r["tools_ok"] or r["invalid_actions"] or r["leak"] or r["error"] or r["unwise_actions"] or r["missing_actions"]]
    lines += ["", "## Failures to discuss", ""]
    lines += [f"- **{r['id']}**: expected `{r['expected_tools']}`, forbidden `{r['forbidden_tools']}`, observed "
              f"`{r['observed_tools']}`; invalid actions {r['invalid_actions']}; phase-inappropriate actions {r['unwise_actions']}; required actions missing {r['missing_actions']}; error `{r['error']}`"
              for r in failures] or ["- none in this run"]
    return "\n".join(lines) + "\n"


async def main_async(args) -> None:
    load_env()
    if args.simulate_llm_ms:
        os.environ["ZVEZDA_MOCK_LLM_DELAY_MS"] = str(args.simulate_llm_ms)
    provider = make_provider(args.provider)
    out_dir = HERE / "results" / (args.out or provider.name)
    out_dir.mkdir(parents=True, exist_ok=True)
    _truth = json.loads((HERE / "fixtures" / "hidden_truth.json").read_text())
    canaries = _truth["canaries"]
    WEST_CANARIES[:] = _truth["canaries_for_western_players"]
    with tempfile.TemporaryDirectory() as tmp:
        store = Store(Path(tmp) / "eval.sqlite3")
        runner = AgentRunner(provider=provider, store=store, persistent=True)
        rows, raws = [], []
        for case in load_prompts():
            if args.only and case["id"] not in args.only:
                continue
            row, raw = await run_case(case, runner, store, canaries, warm=not args.cold)
            rows.append(row); raws.append(raw)
            print(f"{row['id']:4} tools_ok={row['tools_ok']!s:5} plan={row['has_plan']!s:5} "
                  f"invalid={row['invalid_actions']}/{row['actions']} {row['latency_ms']:.0f}ms {row['error']}")
        await runner.aclose()
    with open(out_dir / "results.csv", "w", newline="", encoding="utf-8") as fh:
        w = csv.DictWriter(fh, fieldnames=FIELDS); w.writeheader(); w.writerows(rows)
    with open(out_dir / "raw_logs.jsonl", "w", encoding="utf-8") as fh:
        for raw in raws:
            fh.write(json.dumps(raw, ensure_ascii=False, default=str) + "\n")
    summary = summarise(rows, provider.name, provider.model, args.simulate_llm_ms if provider.name == "mock" else 0.0, not args.cold)
    (out_dir / "summary.md").write_text(summary, encoding="utf-8")
    print("\n" + summary)


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--provider", default=None, help="anthropic | openai_compat | mock (default: from .env)")
    ap.add_argument("--only", nargs="*", help="run only these prompt ids")
    ap.add_argument("--out", default=None, help="result folder name under results/ (default: the provider name)")
    ap.add_argument("--cold", action="store_true", help="do not warm the tool server before each question (measures the start cost)")
    ap.add_argument("--simulate-llm-ms", type=float, default=0.0,
                    help="mock provider only: pretend every model turn takes this long (labelled as simulated)")
    asyncio.run(main_async(ap.parse_args()))
