"""Generates the AI contract (agent/schemas/action_plan.schema.json) from the game data.

    cd ai && python -m agent.build_contract            # rewrite the schema
    cd ai && python -m agent.build_contract --check    # exit 1 if the committed schema is stale (also a pytest)

The template (action_plan.template.json) holds the structure and limits; every enum that names game content - units,
buildable buildings, technologies, zones, resources - is filled in from Resources/GameData/*.json. Adding a unit,
a technology or a resource to the data therefore changes the contract with one command and no code edit. The same
enums are what the MCP tool, the gateway and (through GameDatabase) Unity check a plan against.
"""
from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

from common import gamedata  # noqa: E402

SCHEMAS = Path(__file__).resolve().parent / "schemas"
TEMPLATE = SCHEMAS / "action_plan.template.json"
OUTPUT = SCHEMAS / "action_plan.schema.json"


def enums(gd: gamedata.GameData) -> dict[str, list[str]]:
    return {
        "unit_type": list(gd.units),
        "building_type": [b["id"] for b in gd.buildings.values() if b.get("buildable")],
        "tech_id": list(gd.technologies),
        "zone": gd.zone_ids,
        "mission_id": gd.mission_ids,                   # ACTIVATE_MISSION and CLAIM_MISSION (both blocs; the pre-check refuses the other bloc's)
        "tradable": gd.tradable_ids,                    # TRADE and START_ROUTE: goods with a market price (never the currency)
        "resource": list(gd.workable_resource_ids),       # ASSIGN_WORKERS: trade-only resources (currency) cannot be worked
    }


def _fill(node, values: dict[str, list[str]]):
    if isinstance(node, dict):
        if "x-source" in node:
            return {"enum": list(values[node["x-source"]])}
        return {k: _fill(v, values) for k, v in node.items()}
    if isinstance(node, list):
        return [_fill(v, values) for v in node]
    return node


def build(gd: gamedata.GameData | None = None) -> dict:
    gd = gd or gamedata.load()
    return _fill(json.loads(TEMPLATE.read_text(encoding="utf-8")), enums(gd))


def render(gd: gamedata.GameData | None = None) -> str:
    return json.dumps(build(gd), indent=2, ensure_ascii=False) + "\n"


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--check", action="store_true", help="fail if the committed schema differs from the data")
    ap.add_argument("--out", type=Path, default=OUTPUT)
    args = ap.parse_args()
    text = render()
    if args.check:
        current = args.out.read_text(encoding="utf-8") if args.out.exists() else ""
        if current != text:
            print(f"{args.out} is stale: run `python -m agent.build_contract`", file=sys.stderr)
            return 1
        print("contract is up to date")
        return 0
    args.out.write_text(text, encoding="utf-8")
    print(f"wrote {args.out} ({sum(len(v) for v in enums(gamedata.load()).values())} enum values)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
