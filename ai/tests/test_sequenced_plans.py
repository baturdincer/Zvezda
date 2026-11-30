"""Phase 14: a plan is read IN ORDER. An action that needs a building which an earlier BUILD of the same plan puts up is legal and waits for it."""
import pytest

from common import phase as ph, rules
from agent.prompts import system_prompt
from common import gamedata
from .conftest import load_fixture


def act(kind, **kw):
    return {"action_type": kind, "reason": "test", **kw}


def plan(*actions):
    return {"summary": "s", "confidence": 0.5, "evidence": [], "actions": list(actions)}


def check(snapshot, *actions):
    return rules.validate_actions(plan(*actions), snapshot)


def test_assigning_workers_to_grain_after_building_the_kolkhoz_in_the_same_plan_is_legal_and_waits():
    out = check(load_fixture("early_economy"), act("BUILD", building_type="kolkhoz"), act("ASSIGN_WORKERS", resource="grain", count=2))
    assert [c["ok"] for c in out] == [True, True]
    assert out[1]["waits_for"] == "kolkhoz" and "waits_for" not in out[0]


def test_the_reverse_order_is_refused():
    out = check(load_fixture("early_economy"), act("ASSIGN_WORKERS", resource="grain", count=2), act("BUILD", building_type="kolkhoz"))
    assert out[0]["ok"] is False and "No finished building produces grain" in out[0]["reason"]


def test_training_after_building_the_production_building_waits_for_it():
    out = check(load_fixture("early_economy"), act("BUILD", building_type="enlistment_office"), act("TRAIN_UNIT", unit_type="red_guard", count=2))
    assert [c["ok"] for c in out] == [True, True]
    assert out[1]["waits_for"] == "enlistment_office"


def test_a_waiting_action_is_still_paid_for_out_of_the_same_budget():
    snap = load_fixture("early_economy")
    snap["resources"] = [{**r, "amount": 100 if r["id"] in ("steel", "coal") else r["amount"]} for r in snap["resources"]]
    out = check(snap, act("BUILD", building_type="enlistment_office"), act("TRAIN_UNIT", unit_type="red_guard", count=10))
    assert out[0]["ok"] is True
    assert out[1]["ok"] is False and out[1]["reason"].startswith(("Insufficient resources", "Population cap"))


def test_a_building_that_was_refused_does_not_count_as_planned():
    snap = load_fixture("early_economy")
    out = check(snap, act("BUILD", building_type="design_bureau"), act("RESEARCH", tech_id="five_year_plan"))
    assert out[0]["ok"] is False                              # needs a building we do not have
    assert out[1]["ok"] is False and "Required building missing" in out[1]["reason"]


def test_a_finished_building_needs_no_waiting():
    snap = load_fixture("early_economy")
    snap["own_buildings"].append({"type": "kolkhoz", "zone": snap["own_buildings"][0]["zone"], "hp_pct": 100, "under_construction": False, "queue": [], "researching": ""})
    out = check(snap, act("ASSIGN_WORKERS", resource="grain", count=2))
    assert out[0]["ok"] is True and "waits_for" not in out[0]


def test_the_plan_a_player_saw_fail_now_passes():
    """E02 / E05 / F05 of the evaluation: BUILD kolkhoz + ASSIGN_WORKERS grain was refused as a whole plan before."""
    out = check(load_fixture("early_economy"), act("BUILD", building_type="kolkhoz"), act("ASSIGN_WORKERS", resource="grain", count=2), act("TRAIN_UNIT", unit_type="trudovik", count=1))
    assert all(c["ok"] for c in out)


def test_the_submit_tool_accepts_the_two_step_plan_and_reports_the_wait(store):
    from .test_mcp_server import run_tools
    session = store.create_session("eval-match-seq", 0, "tester")
    store.put_snapshot(session["session_id"], load_fixture("early_economy"))
    two_step = plan(act("BUILD", building_type="kolkhoz"), act("ASSIGN_WORKERS", resource="grain", count=2))
    _, out = run_tools(session["session_id"], [("submit_action_plan", {"plan": two_step, "message": "Build a Kolkhoz, then put the workers on grain."})], request_id="req-seq")
    (_, payload), = out
    assert payload["accepted"] is True
    assert [e["ok"] for e in payload["legal_now"]] == [True, True]
    assert payload["legal_now"][1]["waits_for"] == "kolkhoz"


def test_the_prompt_tells_the_model_the_order_and_that_an_explicit_order_wins():
    text = system_prompt(gamedata.load().faction("east"))
    assert "BUILD first" in text or "put the BUILD first" in text
    assert "explicitly asks" in text
    assert any("explicitly asks" in p for p in ph.PRINCIPLES)


def test_the_prompt_lists_only_the_blocs_own_buildings_and_units():
    east = system_prompt(gamedata.load().faction("east"))
    west = system_prompt(gamedata.load().faction("west"))
    assert "kolkhoz (Kolkhoz" in east and "kommunalka" in east and "farm (Farm" not in east and "barracks" not in east and "suburban_housing" not in east
    assert "farm (Farm" in west and "barracks (Barracks" in west and "kolkhoz" not in west and "enlistment_office" not in west


def test_a_plan_that_names_the_other_blocs_building_is_sent_back_once_with_the_blocs_own_list(store):
    """Seen in the game: an Eastern player got `Build Farm`, `Build Suburban Housing`, `Build Barracks` and three refused lines."""
    from .test_mcp_server import run_tools
    session = store.create_session("eval-match-bloc", 0, "tester")
    store.put_snapshot(session["session_id"], load_fixture("early_economy"))
    mixed = plan(act("BUILD", building_type="farm"), act("TRAIN_UNIT", unit_type="trudovik", count=1))
    _, out = run_tools(session["session_id"], [("submit_action_plan", {"plan": mixed, "message": "m"}),
                                               ("submit_action_plan", {"plan": mixed, "message": "m"})], request_id="req-bloc")
    first, second = (p for _, p in out)
    assert first["accepted"] is False and "Not available to your bloc" in first["not_legal_now"][0]["why_not"]
    assert "kolkhoz" in first["hint"] and "farm" not in first["hint"]
    assert second["accepted"] is True                         # sent back once, then taken as it is


def test_every_build_of_a_plan_needs_its_own_worker():
    """Seen in the game: three BUILD actions went to the same worker, whose last order replaced the others: only the last building went up."""
    snap = load_fixture("early_economy")
    snap["workers"]["total"] = 2
    snap["resources"] = [{**r, "amount": 999} for r in snap["resources"]]
    out = check(snap, act("BUILD", building_type="kolkhoz"), act("BUILD", building_type="kommunalka"), act("BUILD", building_type="enlistment_office"))
    assert [c["ok"] for c in out] == [True, True, False]
    assert out[2]["reason"] == "No Trudovik available to build"


def test_a_step_that_needs_a_building_nothing_builds_is_sent_back_once_to_get_the_build_in_front(store):
    """Seen in the game: `Build Kommunalka`, `Assign 4 Trudoviks to grain` - no Kolkhoz in the plan, so the second step was refused."""
    from .test_mcp_server import run_tools
    session = store.create_session("eval-match-repair", 0, "tester")
    store.put_snapshot(session["session_id"], load_fixture("early_economy"))
    broken = plan(act("BUILD", building_type="kommunalka"), act("ASSIGN_WORKERS", resource="grain", count=4))
    fixed = plan(act("BUILD", building_type="kolkhoz"), act("BUILD", building_type="kommunalka"), act("ASSIGN_WORKERS", resource="grain", count=4))
    _, out = run_tools(session["session_id"], [("submit_action_plan", {"plan": broken, "message": "m"}),
                                               ("submit_action_plan", {"plan": fixed, "message": "m"}),
                                               ("submit_action_plan", {"plan": broken, "message": "m"})], request_id="req-repair2")
    first, second, third = (p for _, p in out)
    assert first["accepted"] is False and "No finished building produces grain" in first["not_legal_now"][0]["why_not"]
    assert "BEFORE them" in first["hint"] and "kolkhoz" in first["hint"]
    assert second["accepted"] is True and all(e["ok"] for e in second["legal_now"])
    # sent back only once per question: the same broken plan is accepted as it is the second time (the refused line then shows in the panel)
    assert third["accepted"] is True
