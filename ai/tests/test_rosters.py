"""The game data of each bloc must equal its approved roster table (docs/design/rosters.md; the numbers live in tools/design/roster_balance.py).

Phase 8b applied the Eastern table, phase 8c the Western one: since then every unit, building and technology belongs to exactly one bloc."""
import sys

import pytest

from common import config, gamedata

sys.path.insert(0, str(config.REPO_DIR / "tools" / "design"))
import roster_balance as rb  # noqa: E402

GD = gamedata.load()
UNITS = [u for u in rb.UNITS]
BUILDINGS = [b for b in rb.BUILDINGS]
TECHS = [(k, v) for k, v in rb.TECHS.items()]


def cost_of(record):
    return {r: a for r, a in record["cost"].items() if a}


def test_the_design_script_still_holds_its_own_rules():
    assert rb.check() == []


@pytest.mark.parametrize("u", UNITS, ids=lambda u: u["id"])
def test_every_unit_equals_the_roster_table(u):
    rec = GD.units[u["id"]]
    assert cost_of(rec) == u["cost"], "cost"
    assert (rec["hp"], rec["damage"], rec["cooldown"], rec["range"], rec["speed"], rec["population"]) == (u["hp"], u["dmg"], u["cd"], u["rng"], u["spd"], u["pop"])
    assert (rec["role"], rec["armorClass"], rec["trainedAt"], rec["requiresTech"], rec["trainTime"], rec["sight"]) == \
        (u["role"], u["cls"], u["at"], u["tech"], u["train"], u["sight"])
    assert rec["faction"] == u["bloc"]
    # the bonuses are exactly the weapon's row of the counter matrix
    row = rb.MATRIX[u["weapon"]]
    assert {b["vs"]: b["multiplier"] for b in rec["bonuses"]} == {c: row[i] for i, c in enumerate(rb.CLASSES) if row[i] != 1.0}
    kinds = {a["kind"] for a in rec.get("abilities", [])}
    expected = {"sapper": {"repair"}, "commissar": {"aura"}, "engineer": {"repair", "capture"}, "medic": {"heal"}, "captain": {"aura"}}.get(u["id"], set())
    assert kinds == expected


@pytest.mark.parametrize("b", BUILDINGS, ids=lambda b: b["id"])
def test_every_building_equals_the_roster_table(b):
    rec = GD.buildings[b["id"]]
    assert cost_of(rec) == b["cost"], "cost"
    assert (rec["hp"], rec["buildTime"], rec["size"], rec["populationProvided"], rec["requiresBuilding"]) == (b["hp"], b["bt"], b["size"], b["pop"], b["requires"])
    assert rec["faction"] == b["bloc"]
    assert {x.strip() for x in b["trains"].split(",") if x.strip()} == set(rec["trains"])
    assert {x.strip() for x in b["researches"].split(",") if x.strip()} == set(rec["researches"])
    if b["id"] in rb.STATIC_ATTACK:
        a = rb.STATIC_ATTACK[b["id"]]
        assert (rec["damage"], rec["cooldown"], rec["range"]) == (a["dmg"], a["cd"], a["rng"])
        row = rb.MATRIX[a["weapon"]]
        assert {x["vs"]: x["multiplier"] for x in rec["bonuses"]} == {c: row[i] for i, c in enumerate(rb.CLASSES) if row[i] != 1.0}
    else:
        assert "damage" not in rec


@pytest.mark.parametrize("tid,spec", TECHS, ids=[t for t, _ in TECHS])
def test_every_technology_equals_the_roster_table(tid, spec):
    bloc, at, needs, cost, etype, target, value = spec
    rec = GD.technologies[tid]
    assert cost_of(rec) == cost
    assert (rec["researchedAt"], rec["requiresTech"], rec["effectType"], rec["effectTarget"], rec["effectValue"]) == (at, needs, etype, target, value)
    assert rec["faction"] == bloc


def test_nothing_is_shared_and_nothing_else_exists():
    """The data holds exactly the rosters: no unit, building or technology outside the tables, none marked for both blocs."""
    assert set(GD.units) == {u["id"] for u in UNITS}
    assert set(GD.buildings) == {b["id"] for b in BUILDINGS}
    assert set(GD.technologies) == set(rb.TECHS)
    for table in (GD.units, GD.buildings, GD.technologies):
        assert {r["faction"] for r in table.values()} == {"east", "west"}


@pytest.mark.parametrize("bloc", ["east", "west"])
def test_each_roster_has_ten_units_ten_buildings_and_every_role_of_the_skeleton(bloc):
    units = [u for u in UNITS if u["bloc"] == bloc]
    assert len(units) >= 10 and len([b for b in BUILDINGS if b["bloc"] == bloc]) >= 10
    roles = {u["role"] for u in units}
    assert {"worker", "line_infantry", "anti_armor", "engineer", "support", "scout", "armor", "tank_destroyer", "heavy_armor", "siege"} <= roles


@pytest.mark.parametrize("bloc", ["east", "west"])
def test_each_bloc_starts_with_its_own_capital_and_worker(bloc):
    f = next(x for x in GD.factions if x["id"] == bloc)
    assert GD.buildings[f["capitalBuilding"]]["faction"] == bloc and GD.units[f["workerUnit"]]["faction"] == bloc
    assert GD.buildings[f["capitalBuilding"]]["category"] == "hq" and not GD.buildings[f["capitalBuilding"]]["buildable"]
    assert [u["id"] for u in f["start"]["units"]] == [f["workerUnit"]] and f["start"]["buildings"] == [f["capitalBuilding"]]
