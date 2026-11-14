import copy

from common import gamedata, plan as plan_schema, rules

from .conftest import load_fixture

VALID = {
    "summary": "Counter the tank attack.", "confidence": 0.8, "evidence": ["get_visible_enemies", "unit_t34_v1"],
    "actions": [
        {"action_type": "TRAIN_UNIT", "unit_type": "at_rifleman", "count": 4, "reason": "Tanks are visible."},
        {"action_type": "MOVE_GROUP", "target_zone": "west_mine", "reason": "Meet the attack."},
    ],
}


def test_schema_enums_match_game_data():
    gd = gamedata.load()
    defs = plan_schema.schema()["$defs"]
    assert set(defs["unit_type"]["enum"]) == set(gd.units)
    assert set(defs["tech_id"]["enum"]) == set(gd.technologies)
    assert set(defs["zone"]["enum"]) == set(gd.zone_ids)
    assert set(defs["building_type"]["enum"]) == {b for b, v in gd.buildings.items() if v["buildable"]}


def test_valid_plan_passes():
    assert plan_schema.validate_plan(VALID) == []


def _mutated(**changes):
    p = copy.deepcopy(VALID)
    p["actions"][0].update(changes)
    return p


def test_unknown_action_type_rejected():
    errors = plan_schema.validate_plan(_mutated(action_type="LAUNCH_NUKE"))
    assert any("unknown action type" in e for e in errors)


def test_negative_count_rejected():
    assert any("minimum" in e for e in plan_schema.validate_plan(_mutated(count=-5)))


def test_other_structural_violations_rejected():
    assert plan_schema.validate_plan(_mutated(count=21))
    assert plan_schema.validate_plan(_mutated(unit_type="death_star"))
    assert plan_schema.validate_plan(_mutated(player_id="1"))            # no extra fields
    assert plan_schema.validate_plan({**VALID, "confidence": 1.5})
    assert plan_schema.validate_plan({**VALID, "actions": []})
    assert plan_schema.validate_plan({**VALID, "actions": VALID["actions"] * 5})   # > 8 actions
    assert plan_schema.validate_plan({**VALID, "execute_now": True})
    assert plan_schema.validate_plan("TRAIN 5 tanks now")                # free text is never a command
    missing = copy.deepcopy(VALID); del missing["actions"][0]["reason"]
    assert plan_schema.validate_plan(missing)


def test_precheck_accepts_legal_plan():
    res = rules.validate_actions(VALID, load_fixture("under_attack_north"))
    assert [r["ok"] for r in res] == [True, True]


def test_precheck_rejects_illegal_actions():
    snap = load_fixture("under_attack_north")
    plan = {"actions": [
        {"action_type": "TRAIN_UNIT", "unit_type": "t34", "count": 1, "reason": "r"},           # tech missing
        {"action_type": "TRAIN_UNIT", "unit_type": "red_guard", "count": 20, "reason": "r"},    # too expensive
        {"action_type": "RESEARCH", "tech_id": "sloped_armor", "reason": "r"},                  # prerequisite tech
        {"action_type": "BUILD", "building_type": "kommunalka", "target_zone": "northeast_complex", "reason": "r"},
        {"action_type": "ASSIGN_WORKERS", "resource": "oil", "count": 30, "reason": "r"},
    ]}
    res = rules.validate_actions(plan, snap)
    assert [r["ok"] for r in res] == [False] * 5
    assert "technology" in res[0]["reason"] and "Insufficient" in res[1]["reason"]
    assert "explored" in res[3]["reason"]


def test_precheck_budget_accumulates_across_actions():
    snap = load_fixture("under_attack_north")   # 320 steel, 260 coal, 4 free population
    plan = {"actions": [
        {"action_type": "TRAIN_UNIT", "unit_type": "at_rifleman", "count": 4, "reason": "r"},   # 200 steel 160 coal
        {"action_type": "RESEARCH", "tech_id": "ap_rounds", "reason": "r"},                     # 100 steel 100 coal
        {"action_type": "BUILD", "building_type": "kommunalka", "reason": "r"},                 # 60 steel -> short
    ]}
    res = rules.validate_actions(plan, snap)
    assert [r["ok"] for r in res] == [True, True, False]


def test_precheck_population_cap():
    snap = load_fixture("under_attack_north")
    plan = {"actions": [{"action_type": "TRAIN_UNIT", "unit_type": "trudovik", "count": 5, "reason": "r"}]}
    assert rules.validate_actions(plan, snap)[0]["reason"] == "Population cap exceeded"
