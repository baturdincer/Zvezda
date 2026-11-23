"""tools/validate_gamedata.py: the real data is valid; each kind of mistake is reported."""
import copy
import sys

import pytest

from common import config

sys.path.insert(0, str(config.REPO_DIR / "tools"))
import validate_gamedata  # noqa: E402

from .datakit import add_resource, add_techs, add_units, copy_data, read, write  # noqa: E402


def test_the_real_game_data_is_valid():
    assert validate_gamedata.validate() == []


@pytest.fixture()
def data(tmp_path):
    return copy_data(tmp_path / "data")


def problems_after(d, name, mutate):
    doc = read(d, name)
    mutate(doc)
    write(d, name, doc)
    return validate_gamedata.validate(d)


def unit(doc, uid):
    return next(u for u in doc["units"] if u["id"] == uid)


def test_a_modified_copy_with_a_new_resource_unit_and_tech_is_valid(data):
    add_resource(data); add_units(data, 3); add_techs(data, 3)
    assert validate_gamedata.validate(data) == []


def test_unknown_resource_in_a_cost(data):
    p = problems_after(data, "units", lambda d: unit(d, "red_guard")["cost"].append({"id": "uranium", "amount": 5}))
    assert any("unknown resource 'uranium'" in x for x in p)


def test_trained_at_unknown_building(data):
    p = problems_after(data, "units", lambda d: unit(d, "t34").update(trainedAt="nowhere"))
    assert any("trainedAt 'nowhere'" in x for x in p)


def test_unit_missing_from_the_trains_list_of_its_building(data):
    def drop(d):
        b = next(b for b in d["buildings"] if b["id"] == "heavy_foundry")
        b["trains"].remove("katyusha")
    assert any("does not list it in trains" in x for x in problems_after(data, "buildings", drop))


def test_unknown_required_technology(data):
    p = problems_after(data, "units", lambda d: unit(d, "t34").update(requiresTech="magic"))
    assert any("requiresTech 'magic'" in x for x in p)


def test_bonus_against_an_armour_class_nobody_has(data):
    p = problems_after(data, "units", lambda d: unit(d, "red_guard")["bonuses"].append({"vs": "cavalry", "multiplier": 2}))
    assert any("bonus vs 'cavalry'" in x for x in p)


def test_technology_loop_is_found(data):
    def loop(d):
        techs = {t["id"]: t for t in d["technologies"]}
        techs["five_year_plan"]["requiresTech"] = "sloped_armor"       # sloped_armor already requires five_year_plan
    assert any(x.startswith("dependency loop") for x in problems_after(data, "technologies", loop))


def test_building_loop_is_found(data):
    def loop(d):
        b = {x["id"]: x for x in d["buildings"]}
        b["heavy_foundry"]["requiresBuilding"] = "design_bureau"        # design_bureau requires heavy_foundry
    assert any(x.startswith("dependency loop") for x in problems_after(data, "buildings", loop))


def test_a_technology_that_requires_itself_is_a_loop(data):
    def selfloop(d):
        next(t for t in d["technologies"] if t["id"] == "ap_rounds")["requiresTech"] = "ap_rounds"
    assert any("dependency loop: tech:ap_rounds -> tech:ap_rounds" in x for x in problems_after(data, "technologies", selfloop))


def test_duplicate_ids(data):
    p = problems_after(data, "units", lambda d: d["units"].append(copy.deepcopy(unit(d, "t34"))))
    assert any("duplicate unit id 't34'" in x for x in p)


def test_resource_without_a_deposit(data):
    res = read(data, "resources")
    res["resources"].append({"id": "uranium", "name": "Uranium", "shortName": "URAN", "color": "#c9a227", "startingAmount": 1, "collect": "gather"})
    write(data, "resources", res)
    assert any("no deposit of resource 'uranium'" in x for x in validate_gamedata.validate(data))


def test_bad_role_and_missing_field_are_schema_errors(data):
    p = problems_after(data, "units", lambda d: (unit(d, "t34").update(role="dragon"), unit(d, "scout_moto").pop("tags")))
    assert any("role" in x or "dragon" in x for x in p) and any("tags" in x for x in p)


def test_the_zone_grid_must_be_complete_and_the_default_preset_must_exist(data):
    def drop_a_zone(d):
        d["zones"][3]["col"], d["zones"][3]["row"] = d["zones"][4]["col"], d["zones"][4]["row"]
    p = problems_after(data, "zones", drop_a_zone)
    assert any("exactly once" in x for x in p)
    assert any("defaultPreset" in x for x in problems_after(data, "map", lambda d: d.update(defaultPreset="huge")))
    assert any("duplicate preset" in x for x in problems_after(data, "map", lambda d: d["presets"].append(dict(d["presets"][0]))))


def test_the_deposit_plan_must_name_gathered_resources_and_cover_every_one(data):
    assert any("makes no sense" in x for x in problems_after(data, "map", lambda d: d["resourcePlan"].append(
        {"type": "grain", "home": [{"count": 1, "minDist": 10, "maxDist": 20, "amount": 100}]})))
    assert any("unknown resource 'unobtainium'" in x for x in problems_after(data, "map", lambda d: d["resourcePlan"].append(
        {"type": "unobtainium", "home": [{"count": 1, "minDist": 10, "maxDist": 20, "amount": 100}]})))
    assert any("minDist 30 above maxDist 20" in x for x in problems_after(data, "map", lambda d: d["resourcePlan"][0]["home"][0].update(minDist=30, maxDist=20)))
    assert any("no deposit of resource 'steel' in the resourcePlan" in x for x in problems_after(data, "map", lambda d: d.update(resourcePlan=[p for p in d["resourcePlan"] if p["type"] != "steel"])))


# ---- bot personalities (phase 5) ----------------------------------------------------------------------
def bot_problems(d, name, mutate):
    path = d / "bots" / f"{name}.json"
    import json
    doc = json.loads(path.read_text()); original = path.read_text(); mutate(doc)
    path.write_text(json.dumps(doc, indent=2))
    out = validate_gamedata.validate(d)
    path.write_text(original)
    return out


def test_every_bloc_has_a_personality_for_every_difficulty(data):
    assert validate_gamedata.validate(data) == []
    (data / "bots" / "west_hard.json").unlink()
    assert any("faction 'west' has no personality for difficulty 'hard'" in p for p in validate_gamedata.validate(data))


def test_a_personality_may_only_name_things_that_exist(data):
    assert any("unknown resource 'uranium'" in p for p in bot_problems(data, "east_normal", lambda b: b["workerTargets"].append({"resource": "uranium", "workers": 1})))
    assert any("army role 'wizard'" in p for p in bot_problems(data, "east_normal", lambda b: b["army"].append({"role": "wizard", "share": 0.1})))
    assert any("structure category 'castle'" in p for p in bot_problems(data, "east_normal", lambda b: b["structures"].append({"category": "castle", "count": 1, "minWorkers": 1})))
    assert any("must equal the file name" in p for p in bot_problems(data, "east_normal", lambda b: b.update(id="east_hard")))
    assert bot_problems(data, "east_normal", lambda b: b.update(commandsPerSecond=0))                  # an upper and lower pace limit exist
    assert bot_problems(data, "east_normal", lambda b: b.update(cheat_multiplier=2))                   # no hidden extra knobs: unknown keys are errors


def test_a_personality_may_set_the_village_behaviour_and_nothing_unknown(data):
    import json as _json
    path = data / "bots" / "east_normal.json"
    bot = _json.loads(path.read_text())
    assert bot["takeVillages"] is True and bot["villageMinArmy"] >= 1
    bot["villageMinArmy"] = 0
    path.write_text(_json.dumps(bot))
    assert any("villageMinArmy" in x for x in validate_gamedata.validate(data))
