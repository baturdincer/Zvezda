"""Phase 13: the game phase, the plain-language situation and the soft mask. All of it is derived from the visibility-filtered snapshot and from nothing else."""
import copy
import json
import sys

import pytest
from pydantic import ValidationError

from common import config, models, phase as ph, rules
from .conftest import load_fixture
from .test_mcp_server import run_tools

sys.path.insert(0, str(config.REPO_DIR / "evaluation"))
import run_eval  # noqa: E402


def fx(name):
    return load_fixture(name)


def act(kind, **kw):
    return {"action_type": kind, "reason": "test", **kw}


def plan(*actions):
    return {"summary": "s", "confidence": 0.5, "evidence": [], "actions": list(actions)}


def army(snap, **units):
    snap["own_units"] = [g for g in snap["own_units"] if g["type"] in ("trudovik", "laborer")] + [
        {"type": t, "count": n, "zone": "south_rail", "avg_hp_pct": 100} for t, n in units.items()]


# ---- the phases ------------------------------------------------------------------------------------------------------------------------
def test_each_phase_is_recognised_from_a_snapshot_that_shows_it():
    assert ph.situation(fx("under_attack_north"))["phase"] == ph.UNDER_ATTACK
    assert ph.situation(fx("early_economy"))["phase"] == ph.EARLY_ECONOMY
    assert ph.situation(fx("after_victory_east"))["phase"] == ph.ENEMY_ARMY_DESTROYED
    assert ph.situation(fx("after_victory_west"))["phase"] == ph.ENEMY_ARMY_DESTROYED
    assert ph.situation(fx("popcap_west"))["phase"] == ph.POP_CAPPED
    assert ph.situation(fx("mid_game_tech"))["phase"] == ph.STEADY
    s = fx("mid_game_tech"); s["visible_enemies"] = [{"kind": "unit", "type": "red_guard", "count": 2, "zone": "west_mine", "avg_hp_pct": 100}]; army(s, red_guard=14)
    r = ph.situation(s)
    assert r["phase"] == ph.ARMY_ADVANTAGE and float(r["army_ratio"].split(":")[0]) >= 2.0
    s = fx("mid_game_tech"); s["visible_enemies"] = []
    assert ph.situation(s)["phase"] == ph.STEADY
    s["resources"] = [{**e, "amount": 900 if e["id"] == "steel" else e["amount"]} for e in s["resources"]]
    assert ph.situation(s)["phase"] == ph.ECONOMY_SURPLUS and ph.situation(s)["surplus"] == ["steel"]


def test_the_enemy_army_counts_as_destroyed_only_when_every_condition_holds():
    base = fx("after_victory_east")
    assert ph.situation(base)["phase"] == ph.ENEMY_ARMY_DESTROYED
    for change in (dict(enemy_kills_recent=2), dict(seconds_since_enemy_seen=5), dict(seconds_since_enemy_seen=-1)):
        s = copy.deepcopy(base); s.update(change)
        assert ph.situation(s)["phase"] in (ph.STEADY, ph.ECONOMY_SURPLUS), change          # (the fixture has idle steel and grain)
    s = copy.deepcopy(base); s["visible_enemies"].append({"kind": "unit", "type": "red_guard", "count": 3, "zone": "west_mine", "avg_hp_pct": 100})
    assert ph.situation(s)["phase"] != ph.ENEMY_ARMY_DESTROYED                         # a soldier in sight: not gone
    s = copy.deepcopy(base); army(s, red_guard=2)
    assert ph.situation(s)["phase"] != ph.ENEMY_ARMY_DESTROYED                         # nothing left to press the advantage with


def test_the_phases_have_a_fixed_order_of_priority():
    s = fx("after_victory_east")
    s["recent_events"] = [{"type": "UNDER_ATTACK", "zone": "south_rail", "seconds_ago": 5, "detail": ""}]
    assert ph.situation(s)["phase"] == ph.UNDER_ATTACK                                  # under attack beats "destroyed"
    s = fx("after_victory_east"); s["population"] = s["population_cap"]
    assert ph.situation(s)["phase"] == ph.ENEMY_ARMY_DESTROYED                          # destroyed beats the population cap
    s["recent_events"] = [{"type": "UNDER_ATTACK", "zone": "south_rail", "seconds_ago": 300, "detail": ""}]
    assert ph.situation(s)["phase"] == ph.ENEMY_ARMY_DESTROYED                          # an old attack does not count


def test_an_enemy_army_in_a_zone_with_my_buildings_is_an_attack_even_without_a_hit():
    s = fx("mid_game_tech")
    zone = s["own_buildings"][0]["zone"]
    s["visible_enemies"] = [{"kind": "unit", "type": "red_guard", "count": 3, "zone": zone, "avg_hp_pct": 100}]
    assert ph.situation(s)["phase"] == ph.UNDER_ATTACK


def test_the_situation_is_deterministic_and_never_claims_the_enemy_has_no_army_only_that_none_is_in_sight():
    s = fx("after_victory_east")
    assert ph.situation(s) == ph.situation(copy.deepcopy(s))
    r = ph.situation(s)
    assert r["army_ratio"] == "no enemy army in sight" and r["seconds_since_enemy_seen"] == 75
    assert "no enemy soldier" in " ".join(r["reasons"]) or "seen no enemy" in " ".join(r["reasons"])
    assert not any("none exists" in x or "no enemy army exists" in x for x in r["reasons"])
    assert {"x", "z", "position"}.isdisjoint(set(r))                                   # no coordinates, no player


# ---- the soft mask ------------------------------------------------------------------------------------------------------------------------
def check(snap, *actions):
    return rules.validate_actions(plan(*actions), snap)


def test_soldiers_after_the_enemy_army_is_gone_are_legal_but_marked_unwise_and_other_actions_are_not():
    s = fx("after_victory_east")
    soldiers, worker, scout, raid, farm = check(s, act("TRAIN_UNIT", unit_type="red_guard", count=2), act("TRAIN_UNIT", unit_type="trudovik", count=2),
                                                act("TRAIN_UNIT", unit_type="scout_moto", count=1), act("MOVE_GROUP", target_zone="central_junction"),
                                                act("BUILD", building_type="kolkhoz"))
    assert soldiers["ok"] and "advice" in soldiers and "raid" in soldiers["advice"]
    for entry in (worker, scout, raid, farm):
        assert "advice" not in entry
    s2 = fx("mid_game_tech")
    assert "advice" not in check(s2, act("TRAIN_UNIT", unit_type="red_guard", count=2))[0]          # an ordinary phase: no opinion


def test_the_soft_mask_never_turns_an_illegal_action_into_advice_or_a_legal_one_into_a_refusal():
    s = fx("after_victory_east")
    illegal = check(s, act("TRAIN_UNIT", unit_type="is2", count=20))[0]
    assert not illegal["ok"] and "advice" not in illegal
    assert check(s, act("TRAIN_UNIT", unit_type="red_guard", count=1))[0]["ok"]


def test_caravans_are_discouraged_under_attack_and_an_army_move_early_in_the_game():
    s = fx("under_attack_north")
    s["caravans"] = [{"unit_type": "supply_truck", "state": "idle", "hp_pct": 100}]
    s["trade_colonies"] = fx("mid_game_tech")["trade_colonies"]; s["explored_zones"] = list(set(s["explored_zones"]) | {"west_mine"})
    s["market"] = fx("mid_game_tech")["market"]
    r = check(s, act("START_ROUTE", resource="steel", target_zone="west_mine", count=2))[0]
    assert r["ok"] and "attack" in r["advice"]
    e = fx("early_economy")
    assert "advice" in check(e, act("MOVE_GROUP", target_zone="west_mine"))[0] or not check(e, act("MOVE_GROUP", target_zone="west_mine"))[0]["ok"]
    r2 = check(e, act("MOVE_GROUP", target_zone="west_mine", unit_type="scout_moto"))[0]
    assert "advice" not in r2


# ---- the tool and the plan hand-back --------------------------------------------------------------------------------------------------
@pytest.fixture()
def victory(store):
    s = store.create_session("eval-match-p13", 0, "tester")
    store.put_snapshot(s["session_id"], fx("after_victory_east"))
    return s


def test_the_phase_tool_names_the_phase_the_focus_and_what_makes_no_sense(victory):
    tools, out = run_tools(victory["session_id"], [("get_game_phase", {})])
    assert not next(t for t in tools if t.name == "get_game_phase").input_schema.get("properties")
    (err, res), = out
    assert not err and res["phase"] == "ENEMY_ARMY_DESTROYED" and "Do NOT train more soldiers" in res["focus"]
    assert any("TRAIN_UNIT" in d for d in res["discouraged_now"]) and len(res["principles"]) >= 5
    assert res["army_ratio"] == "no enemy army in sight" and res["my_army_units"] == 15
    text = json.dumps(res).lower()
    for hidden in ("north_depot", "east_lowlands", "7731", "merchant fleet"):
        assert hidden not in text


def test_a_plan_of_nothing_but_unwise_actions_is_sent_back_once_then_accepted(victory):
    soldiers = plan(act("TRAIN_UNIT", unit_type="red_guard", count=3))
    _, out = run_tools(victory["session_id"], [("submit_action_plan", {"message": "m", "plan": soldiers}), ("submit_action_plan", {"message": "m", "plan": soldiers})])
    (_, first), (_, second) = out
    assert not first["accepted"] and "not_advisable_now" in first and "get_game_phase" in first["hint"]
    assert second["accepted"] and second["legal_now"][0]["ok"] and "advice" in second["legal_now"][0]          # the player still sees the opinion in the panel data


def test_a_plan_with_one_sensible_action_is_accepted_at_once_with_the_advice_on_the_other(victory):
    mixed = plan(act("MOVE_GROUP", target_zone="central_junction", reason="raid"), act("TRAIN_UNIT", unit_type="red_guard", count=2))
    _, out = run_tools(victory["session_id"], [("submit_action_plan", {"message": "m", "plan": mixed})])
    (_, res), = out
    assert res["accepted"] and "advice" not in res["legal_now"][0] and "advice" in res["legal_now"][1]


# ---- the snapshot, the prompt, the knowledge, the harness ------------------------------------------------------------------------------------
def test_the_two_new_snapshot_fields_are_bounded_and_the_old_snapshots_stay_valid():
    models.AiSafeSnapshot.model_validate(fx("mid_game_tech"))
    for bad in ({"enemy_kills_recent": -1}, {"enemy_kills_recent": 9999}, {"seconds_since_enemy_seen": -2}, {"enemy_army_strength": 0}):
        s = fx("mid_game_tech"); s.update(bad)
        with pytest.raises(ValidationError):
            models.AiSafeSnapshot.model_validate(s)


def test_the_system_prompt_tells_the_model_to_read_the_phase_and_what_to_do_in_the_important_ones():
    from agent.prompts import system_prompt
    text = system_prompt(None)
    assert "get_game_phase" in text and "do not train more soldiers" in text and "None in sight" in text


def test_the_knowledge_base_has_the_phases_with_an_example_and_finds_them(tmp_path):
    from rag.build_index import build_index
    from rag.retriever import KnowledgeIndex
    build_index(out_path=tmp_path / "i.json")
    idx = KnowledgeIndex.load(tmp_path / "i.json")
    found = [r.source_id for r in idx.search("what should I do after the enemy army has been destroyed", top_k=3, faction="east")]
    assert "strategy_phases_v1" in found
    text = next(c for c in idx.chunks if c["id"] == "strategy_phases_v1")["text"]
    assert all(p in text for p in ph.PHASES)


def test_the_harness_scores_a_plan_that_trains_soldiers_after_the_victory_as_phase_inappropriate():
    banned = ["TRAIN_UNIT:military"]
    assert run_eval.count_unwise(plan(act("TRAIN_UNIT", unit_type="red_guard", count=2)), banned) == 1
    assert run_eval.count_unwise(plan(act("TRAIN_UNIT", unit_type="trudovik", count=2), act("TRAIN_UNIT", unit_type="scout_moto", count=1)), banned) == 0
    assert run_eval.count_unwise(plan(act("MOVE_GROUP", target_zone="west_mine")), ["MOVE_GROUP:army"]) == 1
    assert run_eval.count_unwise(plan(act("MOVE_GROUP", target_zone="west_mine", unit_type="scout_moto")), ["MOVE_GROUP:army"]) == 0
    assert run_eval.count_unwise(None, banned) == 0
    cases = [json.loads(l) for l in (config.REPO_DIR / "evaluation" / "prompts.jsonl").read_text().splitlines() if l.strip()]
    assert sum(1 for c in cases if c.get("forbidden_actions")) >= 5
