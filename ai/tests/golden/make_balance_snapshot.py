"""Records the costs of every unit, building and technology and the plan cost / pre-check results of a battery of plans against the
evaluation fixtures, from the CURRENT game data and rules, into balance_snapshot.json.

    cd ai && python tests/golden/make_balance_snapshot.py

tests/test_balance_snapshot.py (and tools/simtests, which reads the same file) fail when the data or the rules drift from this
record, so a balance change is always deliberate: run this script, review the diff and update docs/design/economy.md
(`python tools/economy_report.py`). The first version of this file was recorded from the pre-phase-3 code; its equality with the
refactored code was the proof that the refactor changed no behaviour. Phase 7 rebalanced the costs on purpose and re-recorded it.
"""
import json
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent.parent))
from common import gamedata, rules  # noqa: E402

FIXTURES = HERE.parent.parent.parent / "evaluation" / "fixtures"
NAMES = ["early_economy", "under_attack_north", "mid_game_tech"]


def A(kind, **k):
    return {"action_type": kind, "reason": "golden", **k}


PLANS = {
    "counter_and_move": [A("TRAIN_UNIT", unit_type="at_rifleman", count=4), A("MOVE_GROUP", target_zone="west_mine")],
    "overspend_tanks": [A("TRAIN_UNIT", unit_type="t34", count=20)],
    "mixed_sequence": [A("TRAIN_UNIT", unit_type="red_guard", count=5), A("BUILD", building_type="kommunalka", target_zone="southwest_complex"),
                       A("RESEARCH", tech_id="five_year_plan"), A("TRAIN_UNIT", unit_type="t34", count=2)],
    "research_each": [A("RESEARCH", tech_id=t) for t in ("five_year_plan", "stakhanovite_movement", "sloped_armor", "ap_rounds")],
    "builds": [A("BUILD", building_type="heavy_foundry"), A("BUILD", building_type="design_bureau"), A("BUILD", building_type="kommunalka", target_zone="north_rail")],
    "economy_builds": [A("BUILD", building_type="farm"), A("BUILD", building_type="depot"), A("BUILD", building_type="tax_office")],
    "assign": [A("ASSIGN_WORKERS", resource=r, count=3) for r in ("steel", "coal", "oil", "grain", "rare_metals")],
    "move_all": [A("MOVE_GROUP", target_zone="central_junction"), A("MOVE_GROUP", unit_type="trudovik", target_zone="east_mine")],
    "unknowns": [A("TRAIN_UNIT", unit_type="death_star", count=1), A("RESEARCH", tech_id="warp"), A("BUILD", building_type="assembly"), A("TRAIN_UNIT", unit_type="trudovik", count=99)],
    "pop_cap": [A("TRAIN_UNIT", unit_type="trudovik", count=20), A("TRAIN_UNIT", unit_type="red_guard", count=20)],
    "grain_hungry": [A("TRAIN_UNIT", unit_type="trudovik", count=8), A("TRAIN_UNIT", unit_type="red_guard", count=8)],
    "rare_metal_units": [A("TRAIN_UNIT", unit_type="t34", count=3), A("TRAIN_UNIT", unit_type="katyusha", count=2)],
}


def build() -> dict:
    gd = gamedata.load()
    out = {"costs": {}, "cases": [], "snapshots": {}}
    for kind, table in (("unit", gd.units), ("building", gd.buildings), ("technology", gd.technologies)):
        for i in table:
            out["costs"][f"{kind}:{i}"] = gd.cost_of(kind, i)
    for n in NAMES:
        snap = json.loads((FIXTURES / f"{n}.json").read_text())
        out["snapshots"][n] = snap
        for pname, actions in PLANS.items():
            plan = {"summary": "golden", "confidence": 0.5, "actions": actions}
            out["cases"].append({"fixture": n, "plan": pname, "actions": actions, "cost": rules.plan_cost(plan, snap),
                                 "precheck": rules.validate_actions(plan, snap)})
    return out


if __name__ == "__main__":
    data = build()
    (HERE / "balance_snapshot.json").write_text(json.dumps(data, indent=1, sort_keys=True))
    rejected = sum(1 for c in data["cases"] if any(not r["ok"] for r in c["precheck"]))
    print(f"{len(data['costs'])} costs, {len(data['cases'])} cases ({rejected} with a rejection) -> balance_snapshot.json")
