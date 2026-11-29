"""The phase tool must not take the place of the other tools (a real-provider run showed a small model answering 'is it worth buying a village?' with get_game_phase alone)."""
import json
import sys

from common import config
from .test_mcp_server import run_tools

sys.path.insert(0, str(config.REPO_DIR / "evaluation"))


def test_the_tool_description_says_it_is_for_open_questions_and_never_a_replacement(seeded):
    tools, _ = run_tools(seeded["session_id"], [])
    d = next(t for t in tools if t.name == "get_game_phase").description
    assert "OPEN questions" in d and "never replaces" in d and "search_game_knowledge" in d and "one topic" in d


def test_the_system_prompt_keeps_the_phase_beside_the_other_tools_and_sends_rules_questions_to_the_knowledge_search():
    from agent.prompts import system_prompt
    text = system_prompt(None)
    assert "TOGETHER WITH" in text and "never instead of them" in text and "only search_game_knowledge" in text and "that topic's tool" in text


def test_an_either_or_group_in_the_labels_counts_as_one_correct_decision():
    cases = [json.loads(l) for l in (config.REPO_DIR / "evaluation" / "prompts.jsonl").read_text().splitlines() if l.strip()]
    e01 = next(c for c in cases if c["id"] == "E01")
    assert e01["required"] == [] and e01["required_any"] == [["get_player_resources", "estimate_plan_cost"]]


def test_the_live_tools_say_they_are_live_state_and_send_rules_questions_to_the_knowledge_search(seeded):
    tools, _ = run_tools(seeded["session_id"], [])
    by = {t.name: t.description for t in tools}
    for name in ("get_market_prices", "get_trade_routes", "get_mission_status", "get_known_locations"):
        assert "LIVE state" in by[name], name
    assert "search_game_knowledge" in by["get_trade_routes"] and "search_game_knowledge" in by["get_mission_status"]
