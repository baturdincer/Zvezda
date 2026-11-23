"""Size of everything that is sent to the model on every question: system prompt, tool specs and sample tool results.

    cd ai && python -m agent.prompt_stats [fixture]        # fixture from evaluation/fixtures, default under_attack_north

Tokens are estimated as characters / 4 (a rough rule of thumb, good enough to compare before and after; the real
numbers are in the input_tokens column of the evaluation results).
"""
from __future__ import annotations

import asyncio
import json
import sys
import tempfile
from pathlib import Path

from agent.agent_runner import _prepare
from agent.prompts import SYSTEM_PROMPT
from agent.server_pool import SessionServerPool
from common.models import AiSafeSnapshot
from common.store import Store

FIXTURES = Path(__file__).resolve().parent.parent.parent / "evaluation" / "fixtures"
SAMPLE_CALLS = [("get_player_resources", {}), ("get_army_status", {}), ("get_base_status", {}), ("get_visible_enemies", {}),
                ("get_technology_status", {}), ("get_recent_events", {}), ("get_known_locations", {}),
                ("estimate_plan_cost", {"items": [{"kind": "unit", "id": "at_rifleman", "count": 4}]}),
                ("search_game_knowledge", {"query": "counter tanks", "top_k": 3})]


def tokens(chars: int) -> int:
    return round(chars / 4)


async def measure(fixture: str) -> dict:
    with tempfile.TemporaryDirectory() as tmp:
        store = Store(Path(tmp) / "stats.sqlite3")
        session = store.create_session("stats", 0)
        snapshot = AiSafeSnapshot.model_validate(json.loads((FIXTURES / f"{fixture}.json").read_text())).model_dump()
        store.put_snapshot(session["session_id"], snapshot)
        pool = SessionServerPool(store)
        try:
            async with pool.session(session["session_id"]) as s:
                specs, _ = _prepare(s.tools)
                spec_json = json.dumps([{"name": t.name, "description": t.description, "input_schema": t.input_schema}
                                        for t in specs], separators=(",", ":"))
                per_tool = {t.name: len(t.description) for t in specs}
                results = {}
                for name, args in SAMPLE_CALLS:
                    raw = await s.call_tool(name, args, 10)
                    text = json.dumps(raw.structured_content, ensure_ascii=False) if raw.structured_content is not None \
                        else raw.content[0].text
                    results[name] = len(text)
        finally:
            await pool.close_all()
    return {"system_chars": len(SYSTEM_PROMPT), "specs_chars": len(spec_json), "descriptions": per_tool, "results": results}


def main() -> None:
    fixture = sys.argv[1] if len(sys.argv) > 1 else "under_attack_north"
    m = asyncio.run(measure(fixture))
    print(f"fixture: {fixture}")
    print(f"system prompt        {m['system_chars']:6} chars  ~{tokens(m['system_chars']):5} tokens")
    print(f"tool specs (json)    {m['specs_chars']:6} chars  ~{tokens(m['specs_chars']):5} tokens   (sent on every model turn)")
    print(f"  of which descriptions {sum(m['descriptions'].values()):4} chars")
    fixed = m["system_chars"] + m["specs_chars"]
    print(f"fixed prefix         {fixed:6} chars  ~{tokens(fixed):5} tokens   per model turn")
    print("sample tool results (chars):")
    for name, n in m["results"].items():
        print(f"  {name:24} {n:6}")
    live = sum(n for k, n in m["results"].items() if k.startswith("get_"))
    print(f"  all six get_* tools  {live:6} chars  ~{tokens(live)} tokens")


if __name__ == "__main__":
    main()
