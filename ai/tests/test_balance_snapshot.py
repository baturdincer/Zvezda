"""The balance and the rules have not drifted from the recorded snapshot (tests/golden/balance_snapshot.json).
A deliberate change: run `python tests/golden/make_balance_snapshot.py`, review the diff, update docs/design/economy.md."""
import json
import sys
from pathlib import Path

import pytest

from common import gamedata, models, rules

sys.path.insert(0, str(Path(__file__).parent / "golden"))
import make_balance_snapshot  # noqa: E402

SNAPSHOT = json.loads((Path(__file__).parent / "golden" / "balance_snapshot.json").read_text())
HINT = " - if this change is deliberate: python tests/golden/make_balance_snapshot.py and update docs/design/economy.md"


def test_every_item_costs_what_the_snapshot_says():
    gd = gamedata.load()
    assert set(SNAPSHOT["costs"]) == {f"{k}:{i}" for k, t in (("unit", gd.units), ("building", gd.buildings), ("technology", gd.technologies)) for i in t}, "items added or removed" + HINT
    for key, cost in SNAPSHOT["costs"].items():
        kind, item = key.split(":")
        assert gd.cost_of(kind, item) == cost, key + HINT


def test_the_snapshots_are_accepted_by_the_strict_model():
    for name, snap in SNAPSHOT["snapshots"].items():
        models.AiSafeSnapshot.model_validate(snap)


@pytest.mark.parametrize("case", SNAPSHOT["cases"], ids=lambda c: f"{c['fixture']}-{c['plan']}")
def test_plan_cost_and_precheck_are_unchanged(case):
    snap = SNAPSHOT["snapshots"][case["fixture"]]
    plan = {"summary": "golden", "confidence": 0.5, "actions": case["actions"]}
    assert rules.plan_cost(plan, snap) == case["cost"], HINT
    assert rules.validate_actions(plan, snap) == case["precheck"], HINT


def test_the_snapshot_file_is_current():
    assert make_balance_snapshot.build() == SNAPSHOT, "balance_snapshot.json is stale" + HINT
