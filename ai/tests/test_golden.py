"""Behaviour did not change: the costs and pre-checks computed from the new data format equal what the code
computed before resources became a list (ai/tests/golden/legacy_costs_and_prechecks.json was recorded from the
old code, with the old snapshot format, by golden/make_golden_legacy.py.txt)."""
import json
from pathlib import Path

import pytest

from common import gamedata, models, rules

GOLDEN = json.loads((Path(__file__).parent / "golden" / "legacy_costs_and_prechecks.json").read_text())


def to_wire(legacy: dict) -> dict:
    """Old snapshot (resources {steel,coal,oil}; workers on_steel...) -> current wire format (lists)."""
    s = json.loads(json.dumps(legacy))
    s["faction"] = "east"                          # the faction field is new; it changes no cost or pre-check
    res = s["resources"]
    s["resources"] = [{"id": r, "amount": res[r]} for r in ("steel", "coal", "oil")]
    w = s["workers"]
    s["workers"] = {"total": w["total"], "idle": w["idle"], "building": w["building"],
                    "on_resource": [{"id": r, "amount": w["on_" + r]} for r in ("steel", "coal", "oil")]}
    return s


def test_every_item_costs_what_it_cost_before():
    gd = gamedata.load()
    for key, legacy_cost in GOLDEN["costs"].items():
        kind, item = key.split(":")
        assert gd.cost_of(kind, item) == legacy_cost, key


def test_converted_legacy_snapshots_are_still_accepted_by_the_strict_model():
    for name, legacy in GOLDEN["legacy_snapshots"].items():
        models.AiSafeSnapshot.model_validate(to_wire(legacy))


@pytest.mark.parametrize("case", GOLDEN["cases"], ids=lambda c: f"{c['fixture']}-{c['plan']}")
def test_plan_cost_and_precheck_are_identical(case):
    snap = to_wire(GOLDEN["legacy_snapshots"][case["fixture"]])
    plan = {"summary": "golden", "confidence": 0.5, "actions": case["actions"]}
    assert rules.plan_cost(plan, snap) == case["cost"]
    assert rules.validate_actions(plan, snap) == case["precheck"]
