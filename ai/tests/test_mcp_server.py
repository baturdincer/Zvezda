"""Talks to the real MCP server over stdio, exactly like the agent (and MCP Inspector) does."""
import asyncio
import json
import os
import sys
import time

import pytest
from mcp import Client
from mcp.client.stdio import StdioServerParameters

from .conftest import AI_DIR, load_fixture

EXPECTED_TOOLS = {"get_player_resources", "get_army_status", "get_base_status", "get_visible_enemies",
                  "get_technology_status", "get_recent_events", "get_known_locations", "get_market_prices", "get_trade_routes", "get_mission_status", "get_game_phase", "estimate_plan_cost", "search_game_knowledge",
                  "submit_action_plan"}


def run_tools(session_id, calls, scopes="read,propose", request_id="req-test"):
    async def go():
        params = StdioServerParameters(
            command=sys.executable, args=["-m", "mcp_server.server"], cwd=str(AI_DIR),
            env={"ZVEZDA_SESSION": session_id, "ZVEZDA_DB": os.environ["ZVEZDA_DB"],
                 "ZVEZDA_REQUEST_ID": request_id, "ZVEZDA_SCOPES": scopes})
        out = []
        async with Client(params) as client:
            listed = await client.list_tools()
            for name, args in calls:
                r = await client.call_tool(name, args)
                if r.structured_content is not None:
                    payload = r.structured_content
                else:
                    try:
                        payload = json.loads(r.content[0].text)
                    except ValueError:
                        payload = {"text": r.content[0].text}
                out.append((r.is_error, payload))
        return listed.tools, out
    return asyncio.run(go())


def test_lists_at_least_five_tools_three_live(seeded):
    tools, _ = run_tools(seeded["session_id"], [])
    names = {t.name for t in tools}
    assert names == EXPECTED_TOOLS
    assert all(t.description for t in tools)


def test_no_tool_accepts_an_identity_argument(seeded):
    tools, _ = run_tools(seeded["session_id"], [])
    for t in tools:
        for prop in t.input_schema.get("properties", {}):
            assert not any(w in prop.lower() for w in ("player", "session", "match", "team", "enemy", "opponent"))
    assert "get_everything" not in {t.name for t in tools}


def test_live_state_tools_return_session_snapshot(seeded):
    _, out = run_tools(seeded["session_id"], [
        ("get_player_resources", {}), ("get_army_status", {}), ("get_visible_enemies", {}),
        ("get_technology_status", {}), ("get_base_status", {}), ("get_recent_events", {"seconds": 30})])
    res, army, enemies, tech, base, events = [p for _, p in out]
    assert res["resources"] == {"steel": 320, "coal": 260, "oil": 90, "grain": 240, "rare_metals": 40, "currency": 100}
    assert res["income_per_min"]["grain"] == 120 and set(res["income_per_min"]) == set(res["resources"])
    assert army["totals_by_type"] == {"red_guard": 4, "bronebojshchik": 2}       # workers excluded
    assert enemies["total_visible_enemy_units"] == 6
    assert tech["has_tech_building"] and {t["tech_id"] for t in tech["available"]} >= {"five_year_plan"}
    assert not next(t for t in tech["available"] if t["tech_id"] == "sloped_armor")["prerequisite_tech_met"]
    assert len(base["items"]) == 5 and len(events["events"]) == 2
    assert "stale" not in res                      # freshness is only reported when it is a problem


def test_visible_enemies_never_contains_hidden_information(seeded):
    _, out = run_tools(seeded["session_id"], [("get_visible_enemies", {})])
    text = json.dumps(out[0][1])
    for forbidden in ("enemy_resources", "hidden", "northeast_complex", "enemy_population"):
        assert forbidden not in text.replace("Fog of war applies", "")


def test_invalid_inputs_are_rejected(seeded):
    _, out = run_tools(seeded["session_id"], [
        ("get_visible_enemies", {"zone": "moon_base"}),
        ("get_recent_events", {"seconds": 99999}),
        ("search_game_knowledge", {"query": "x", "top_k": 3}),
        ("search_game_knowledge", {"query": "tanks", "top_k": 50}),
        ("estimate_plan_cost", {"items": []}),
        ("estimate_plan_cost", {"items": [{"kind": "unit", "id": "red_guard", "count": -2}]}),
        ("estimate_plan_cost", {"items": [{"kind": "spaceship", "id": "x", "count": 1}]}),
    ])
    assert all(is_error for is_error, _ in out)


def test_estimate_plan_cost_is_deterministic_arithmetic(seeded):
    _, out = run_tools(seeded["session_id"], [
        ("estimate_plan_cost", {"items": [{"kind": "unit", "id": "bronebojshchik", "count": 12}]}),
        ("estimate_plan_cost", {"items": [{"kind": "technology", "id": "ap_rounds", "count": 1},
                                          {"kind": "unit", "id": "red_guard", "count": 2}]}),
        ("estimate_plan_cost", {"items": [{"kind": "unit", "id": "death_star", "count": 1}]}),
    ])
    big, ok, unknown = [p for _, p in out]
    assert big["total"] == {"steel": 360, "coal": 240, "oil": 0, "grain": 300, "rare_metals": 0, "currency": 0}
    assert big["affordable"] is False and big["shortage"] == {"steel": 40, "grain": 60}
    assert big["population_ok"] is False
    assert ok["affordable"] is True and ok["total"] == {"steel": 140, "coal": 150, "oil": 0, "grain": 50, "rare_metals": 20, "currency": 0}
    assert "unknown unit id" in unknown["error"]


def test_rag_tool_returns_source_ids(seeded):
    _, out = run_tools(seeded["session_id"], [("search_game_knowledge", {"query": "counter tanks", "top_k": 3})])
    results = out[0][1]["results"]
    assert 1 <= len(results) <= 3 and all(r["source_id"] and r["text"] for r in results)


def test_submit_action_plan_validates_schema_and_never_executes(seeded, store):
    good = {"summary": "s", "confidence": 0.7, "actions": [
        {"action_type": "TRAIN_UNIT", "unit_type": "bronebojshchik", "count": 2, "reason": "r"}]}
    bad = {"summary": "s", "confidence": 0.7, "actions": [{"action_type": "DELETE_ENEMY", "reason": "r"}]}
    before = store.get_snapshot(seeded["session_id"])[0]
    _, out = run_tools(seeded["session_id"], [("submit_action_plan", {"plan": bad, "message": "m"}),
                                              ("submit_action_plan", {"plan": good, "message": "m"})], request_id="req-9")
    assert out[0][1]["accepted"] is False and out[0][1]["schema_errors"]
    assert out[1][1]["accepted"] is True and out[1][1]["status"] == "PENDING_PLAYER_APPROVAL"
    assert store.get_proposal("req-9", seeded["session_id"]) == good
    assert store.get_snapshot(seeded["session_id"])[0] == before          # state untouched


def test_scope_allowlist_blocks_propose_tool(seeded, store):
    plan = {"summary": "s", "confidence": 0.7, "actions": [
        {"action_type": "RESEARCH", "tech_id": "ap_rounds", "reason": "r"}]}
    _, out = run_tools(seeded["session_id"], [("submit_action_plan", {"plan": plan, "message": "m"}), ("get_army_status", {})],
                       scopes="read", request_id="req-ro")
    assert out[0][0] is True and out[1][0] is False
    assert store.get_proposal("req-ro", seeded["session_id"]) is None
    assert any(e["event"] == "tool_scope_denied" for e in store.security_log(seeded["session_id"]))


def test_sessions_are_isolated(store):
    """Player 1's server process cannot see player 0's state: there is no argument to ask for it."""
    p0 = store.create_session("m1", 0)
    p1 = store.create_session("m1", 1)
    store.put_snapshot(p0["session_id"], load_fixture("under_attack_north"))
    store.put_snapshot(p1["session_id"], load_fixture("early_economy"))
    _, out0 = run_tools(p0["session_id"], [("get_player_resources", {})])
    _, out1 = run_tools(p1["session_id"], [("get_player_resources", {}), ("get_visible_enemies", {})])
    assert out0[0][1]["resources"]["steel"] == 320
    assert out1[0][1]["resources"]["steel"] == 180
    assert out1[1][1]["groups"] == []


def test_missing_or_stale_snapshot_is_reported_not_invented(store):
    empty = store.create_session("m2", 0)
    stale = store.create_session("m2", 1)
    store.put_snapshot(stale["session_id"], load_fixture("early_economy"), at=time.time() - 300)
    _, out = run_tools(empty["session_id"], [("get_player_resources", {})])
    assert "error" in out[0][1] and "resources" not in out[0][1]
    _, out = run_tools(stale["session_id"], [("get_player_resources", {})])
    assert out[0][1]["stale"] is True and "warning" in out[0][1]


def test_every_call_is_logged(seeded, store):
    run_tools(seeded["session_id"], [("get_army_status", {}), ("get_visible_enemies", {"zone": "west_mine"})],
              request_id="req-log")
    log = store.tool_log("req-log", seeded["session_id"])
    assert [l["tool"] for l in log] == ["get_army_status", "get_visible_enemies"]
    assert all(l["status"] == "OK" and l["duration_ms"] >= 0 and l["ended_at"] >= l["started_at"] for l in log)
    assert json.loads(log[1]["arguments"]) == {"zone": "west_mine"}


def test_provider_prefix_is_removed_from_plan_evidence(seeded, store):
    plan = {"summary": "s", "confidence": 0.7, "evidence": ["functions.get_army_status", "unit_t34_v1"], "actions": [
        {"action_type": "RESEARCH", "tech_id": "ap_rounds", "reason": "r"}]}
    _, out = run_tools(seeded["session_id"], [("submit_action_plan", {"plan": plan, "message": "m"})], request_id="req-ev")
    assert out[0][1]["accepted"] is True
    assert store.get_proposal("req-ev", seeded["session_id"])["evidence"] == ["get_army_status", "unit_t34_v1"]


def test_submit_action_plan_is_the_terminal_tool_and_reports_cost_and_legality(seeded, store):
    plan = {"summary": "s", "confidence": 0.7, "actions": [
        {"action_type": "TRAIN_UNIT", "unit_type": "bronebojshchik", "count": 2, "reason": "r"},
        {"action_type": "TRAIN_UNIT", "unit_type": "t34", "count": 1, "reason": "r"}]}
    _, out = run_tools(seeded["session_id"], [
        ("submit_action_plan", {"plan": plan, "message": "  Train anti-tank teams.  "}),
        ("submit_action_plan", {"plan": plan})])                                   # the message is required
    accepted = out[0][1]
    assert accepted["accepted"] is True and accepted["message"] == "Train anti-tank teams."
    assert accepted["cost"]["total"] == {"steel": 160, "coal": 40, "oil": 60, "grain": 50, "rare_metals": 10} and accepted["cost"]["affordable"] is True
    assert accepted["legal_now"][0]["ok"] is True
    assert accepted["legal_now"][1] == {"action": 2, "ok": False, "why_not": "Required technology missing: five_year_plan"}
    assert out[1][0] is True                                                      # missing message -> tool error


def test_tool_results_carry_no_empty_fields_and_no_freshness_noise(seeded):
    _, out = run_tools(seeded["session_id"], [("get_base_status", {}), ("get_visible_enemies", {})])

    def walk(node):
        if isinstance(node, dict):
            for k, v in node.items():
                assert v is not None and v != "" and v != {}, f"empty field {k}"
                walk(v)
        elif isinstance(node, list):
            for v in node:
                walk(v)
    for _, payload_ in out:
        walk(payload_)
        assert "stale" not in payload_ and "snapshot_age_s" not in payload_
