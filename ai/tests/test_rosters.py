"""The game data of a bloc must equal its approved roster table (docs/design/rosters.md; the numbers live in tools/design/roster_balance.py).

Phase 8b applied the Eastern table; phase 8c adds the Western one. Records of the East that still have to serve the West until 8c are
marked 'any' instead of 'east' (shared infrastructure and ids that exist in both rosters); every other number must match exactly."""
import sys

import pytest

from common import config, gamedata

sys.path.insert(0, str(config.REPO_DIR / "tools" / "design"))
import roster_balance as rb  # noqa: E402

GD = gamedata.load()
EAST_UNITS = [u for u in rb.UNITS if u["bloc"] == "east"]
EAST_BUILDINGS = [b for b in rb.BUILDINGS if b["bloc"] == "east"]
EAST_TECHS = {k: v for k, v in rb.TECHS.items() if v[0] == "east"}


def cost_of(record):
    return {r: a for r, a in record["cost"].items() if a}


def test_the_design_script_still_holds_its_own_rules():
    assert rb.check() == []


@pytest.mark.parametrize("u", EAST_UNITS, ids=lambda u: u["id"])
def test_every_eastern_unit_equals_the_roster_table(u):
    rec = GD.units[u["id"]]
    assert cost_of(rec) == u["cost"], "cost"
    assert (rec["hp"], rec["damage"], rec["cooldown"], rec["range"], rec["speed"], rec["population"]) == (u["hp"], u["dmg"], u["cd"], u["rng"], u["spd"], u["pop"])
    assert (rec["role"], rec["armorClass"], rec["trainedAt"], rec["requiresTech"], rec["trainTime"], rec["sight"]) == \
        (u["role"], u["cls"], u["at"], u["tech"], u["train"], u["sight"])
    assert rec["faction"] in ("east", "any")
    # the bonuses are exactly the weapon's row of the counter matrix
    row = rb.MATRIX[u["weapon"]]
    assert {b["vs"]: b["multiplier"] for b in rec["bonuses"]} == {c: row[i] for i, c in enumerate(rb.CLASSES) if row[i] != 1.0}
    kinds = {a["kind"] for a in rec.get("abilities", [])}
    assert ("repair" in kinds) == (u["id"] == "sapper")
    assert ("aura" in kinds) == (u["id"] == "commissar")


@pytest.mark.parametrize("b", EAST_BUILDINGS, ids=lambda b: b["id"])
def test_every_eastern_building_equals_the_roster_table(b):
    rec = GD.buildings[b["id"]]
    assert cost_of(rec) == b["cost"], "cost"
    assert (rec["hp"], rec["buildTime"], rec["size"], rec["populationProvided"], rec["requiresBuilding"]) == (b["hp"], b["bt"], b["size"], b["pop"], b["requires"])
    assert rec["faction"] in ("east", "any")
    wanted_trains = {x.strip() for x in b["trains"].split(",") if x.strip()}
    assert wanted_trains <= set(rec["trains"]) and set(rec["trains"]) - wanted_trains <= {"at_rifleman"}      # at_rifleman: legacy Western unit, see 8c
    assert {x.strip() for x in b["researches"].split(",") if x.strip()} == set(rec["researches"])
    if b["id"] in rb.STATIC_ATTACK:
        a = rb.STATIC_ATTACK[b["id"]]
        assert (rec["damage"], rec["cooldown"], rec["range"]) == (a["dmg"], a["cd"], a["rng"])
        row = rb.MATRIX[a["weapon"]]
        assert {x["vs"]: x["multiplier"] for x in rec["bonuses"]} == {c: row[i] for i, c in enumerate(rb.CLASSES) if row[i] != 1.0}


@pytest.mark.parametrize("tid", sorted(EAST_TECHS))
def test_every_eastern_technology_equals_the_roster_table(tid):
    bloc, at, needs, cost, etype, target, value = EAST_TECHS[tid]
    rec = GD.technologies[tid]
    assert cost_of(rec) == cost
    assert (rec["researchedAt"], rec["requiresTech"], rec["effectType"], rec["effectTarget"], rec["effectValue"]) == (at, needs, etype, target, value)
    assert rec["faction"] in ("east", "any")


def test_the_new_eastern_content_is_marked_east_and_only_four_records_are_legacy_western():
    east_only = {"opolchenets", "bronebojshchik", "sapper", "commissar", "su100", "is2", "kolkhoz", "railway_depot", "party_committee", "radio_tower", "gun_emplacement"}
    for i in east_only:
        rec = GD.units.get(i) or GD.buildings[i]
        assert rec["faction"] == "east", i
    assert GD.technologies["second_five_year_plan"]["faction"] == "east"
    legacy = [i for table in (GD.units, GD.buildings, GD.technologies) for i, r in table.items() if r["faction"] == "west"]
    assert sorted(legacy) == ["at_rifleman", "depot", "farm", "tax_office"]


def test_the_east_roster_has_ten_units_ten_buildings_and_every_role_of_the_skeleton():
    assert len(EAST_UNITS) >= 10 and len(EAST_BUILDINGS) >= 10
    roles = {u["role"] for u in EAST_UNITS}
    assert {"worker", "line_infantry", "anti_armor", "engineer", "support", "scout", "armor", "tank_destroyer", "heavy_armor", "siege"} <= roles
