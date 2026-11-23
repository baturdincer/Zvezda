import copy

from common import gamedata, plan as plan_schema, rules

from .conftest import load_fixture

VALID = {
    "summary": "Counter the tank attack.", "confidence": 0.8, "evidence": ["get_visible_enemies", "unit_t34_v1"],
    "actions": [
        {"action_type": "TRAIN_UNIT", "unit_type": "bronebojshchik", "count": 4, "reason": "Tanks are visible."},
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
    snap = load_fixture("under_attack_north")   # 320 steel, 260 coal, 240 grain, 40 rare metals, 4 free population
    plan = {"actions": [
        {"action_type": "TRAIN_UNIT", "unit_type": "bronebojshchik", "count": 4, "reason": "r"},   # 160 steel 80 coal 120 grain
        {"action_type": "RESEARCH", "tech_id": "ap_rounds", "reason": "r"},                     # 100 steel 100 coal 20 rare metals
        {"action_type": "BUILD", "building_type": "heavy_foundry", "reason": "r"},              # 150 steel, only 60 left -> short
    ]}
    res = rules.validate_actions(plan, snap)
    assert [r["ok"] for r in res] == [True, True, False]


def test_precheck_population_cap():
    snap = load_fixture("under_attack_north")
    snap["resources"] = [{"id": e["id"], "amount": 1000 if e["id"] == "grain" else e["amount"]} for e in snap["resources"]]   # plenty of grain: only the cap is in the way
    plan = {"actions": [{"action_type": "TRAIN_UNIT", "unit_type": "trudovik", "count": 5, "reason": "r"}]}
    assert rules.validate_actions(plan, snap)[0]["reason"] == "Population cap exceeded"


# ---- model-facing schema and plan cost ----------------------------------------------------------------------
def test_model_schema_has_the_same_enums_as_the_strict_schema_but_is_much_smaller():
    import json
    from jsonschema import Draft202012Validator
    strict, shown = plan_schema.schema(), plan_schema.model_schema()
    props = shown["properties"]["actions"]["items"]["properties"]
    d = strict["$defs"]
    assert props["unit_type"]["enum"] == d["unit_type"]["enum"] and props["target_zone"]["enum"] == d["zone"]["enum"]
    assert props["tech_id"]["enum"] == d["tech_id"]["enum"] and props["building_type"]["enum"] == d["building_type"]["enum"]
    assert props["action_type"]["enum"] == list(plan_schema.ACTION_TYPES)
    assert Draft202012Validator(shown).is_valid(VALID) and plan_schema.validate_plan(VALID) == []
    assert len(json.dumps(shown)) < 0.5 * len(json.dumps(strict))


def test_plan_cost_sums_purchases_and_reports_shortage():
    snap = load_fixture("under_attack_north")                    # 320 steel, 260 coal, 90 oil, 240 grain, 100 currency
    cheap = {"actions": [{"action_type": "TRAIN_UNIT", "unit_type": "bronebojshchik", "count": 4, "reason": "r"},
                         {"action_type": "MOVE_GROUP", "target_zone": "west_mine", "reason": "r"}]}
    assert rules.plan_cost(cheap, snap) == {"total": {"steel": 120, "coal": 80, "grain": 100}, "affordable": True}
    dear = {"actions": [{"action_type": "TRAIN_UNIT", "unit_type": "bronebojshchik", "count": 8, "reason": "r"},
                        {"action_type": "RESEARCH", "tech_id": "five_year_plan", "reason": "r"}]}
    cost = rules.plan_cost(dear, snap)
    assert cost["total"] == {"steel": 440, "coal": 310, "oil": 100, "grain": 200, "currency": 50} and not cost["affordable"]
    assert cost["shortage"] == {"steel": 120, "coal": 50, "oil": 10}


# ---- reading the message of a tool call that is still being written ----------------------------------------------
def test_partial_json_string_follows_a_growing_tool_call():
    partial = plan_schema.partial_json_string
    full = '{"message": "Train two\\nanti-tank teams, caf\\u00e9 \\"now\\"", "plan": {"summary": "s"}}'
    expected = 'Train two\nanti-tank teams, café "now"'
    # every prefix of the stream gives a prefix of the final text (never wrong text), and the whole gives all of it
    previous = ""
    for end in range(1, len(full) + 1):
        text = partial(full[:end], "message")
        if text is None:
            assert previous == ""
            continue
        assert expected.startswith(text) and text.startswith(previous)
        previous = text
    assert previous == expected
    assert partial('{"plan": {"summary": "s"}', "message") is None          # not started yet
    assert partial('{"message": "abc\\', "message") == "abc"                   # a cut escape waits for more input
    assert partial('{"message": "x\\u00', "message") == "x"
