"""Shows WHY prompts failed in a finished run: for every prompt with a wrong tool choice, an action the validator refused or a phase-inappropriate action, it prints the tools the model called,
the plan it proposed with the pre-check verdict of every action, and the start of its answer.

    cd evaluation && python show_failures.py results/openai            # all failing prompts
    cd evaluation && python show_failures.py results/openai F01 F04    # only these
"""
import csv
import json
import sys
from pathlib import Path


def main(argv: list[str]) -> int:
    folder = Path(argv[0]) if argv else Path("results/mock")
    only = set(argv[1:])
    rows = {r["id"]: r for r in csv.DictReader(open(folder / "results.csv", encoding="utf-8"))}
    shown = 0
    for line in open(folder / "raw_logs.jsonl", encoding="utf-8"):
        raw = json.loads(line)
        cid = raw["case"]["id"]
        r = rows.get(cid, {})
        bad = r.get("tools_ok") == "False" or int(r.get("invalid_actions") or 0) or int(r.get("unwise_actions") or 0) or int(r.get("missing_actions") or 0) or r.get("leak") == "True" or r.get("error")
        if (only and cid not in only) or (not only and not bad):
            continue
        res = raw["result"]
        print(f"=== {cid}: {raw['case']['prompt']}")
        print("tools called :", " -> ".join(c["tool"] for c in res["tool_calls"]) or "(none)")
        print("expected     :", r.get("expected_tools"), "| forbidden:", r.get("forbidden_tools") or "-")
        plan = res.get("plan")
        if plan:
            for a, p in zip(plan["actions"], raw["precheck"]):
                detail = {k: v for k, v in a.items() if k not in ("action_type", "reason")}
                verdict = ("ok" + (f" (waits for the {p['waits_for']})" if p.get("waits_for") else "")) if p["ok"] else "REFUSED: " + p["reason"]
                note = ("  [phase advice: " + p["advice"] + "]") if p.get("advice") else ""
                print(f"  {a['action_type']} {detail}  -> {verdict}{note}")
                print(f"      reason given: {a.get('reason', '')[:150]}")
        print("answer       :", res["answer"][:300].replace("\n", " "))
        print()
        shown += 1
    print(f"{shown} prompt(s) shown")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
