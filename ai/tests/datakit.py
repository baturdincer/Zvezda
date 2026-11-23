"""Builds modified copies of the game data for tests: more resources, units and technologies, no code change."""
import json
import shutil
from pathlib import Path

from common import config, gamedata, plan

REAL = config.REPO_DIR / "UnityRTS" / "Assets" / "Resources" / "GameData"


def read(d: Path, name: str):
    return json.loads((d / f"{name}.json").read_text())


def write(d: Path, name: str, doc) -> None:
    (d / f"{name}.json").write_text(json.dumps(doc, indent=2) + "\n")


def copy_data(dest: Path) -> Path:
    shutil.copytree(REAL, dest)
    return dest


def add_resource(d: Path, rid: str = "uranium", start: int = 75) -> None:
    res = read(d, "resources")
    res["resources"].append({"id": rid, "name": rid.title(), "shortName": rid.upper(), "color": "#c9a227", "startingAmount": start, "collect": "gather"})
    write(d, "resources", res)
    m = read(d, "map")
    m["resourcePlan"].append({"type": rid, "home": [{"count": 1, "minDist": 20, "maxDist": 30, "amount": 1500}]})
    write(d, "map", m)


def add_units(d: Path, n: int, cost_resource: str = "uranium") -> list[str]:
    """n new units at the enlistment office, each costing some of `cost_resource` and coal."""
    units, buildings = read(d, "units"), read(d, "buildings")
    template = next(u for u in units["units"] if u["id"] == "red_guard")
    foundry = next(b for b in buildings["buildings"] if b["id"] == "enlistment_office")
    ids = []
    for i in range(n):
        u = json.loads(json.dumps(template))
        u.update(id=f"new_unit_{i}", name=f"New Unit {i}", role="line_infantry", roleLabel="test infantry", tags=["infantry"], faction="any",
                 cost=[{"id": cost_resource, "amount": 10 + i}, {"id": "coal", "amount": 5}], strengths=[], weaknesses=[])
        units["units"].append(u)
        foundry["trains"].append(u["id"])
        ids.append(u["id"])
    write(d, "units", units)
    write(d, "buildings", buildings)
    return ids


def add_techs(d: Path, n: int) -> list[str]:
    techs, buildings = read(d, "technologies"), read(d, "buildings")
    template = next(t for t in techs["technologies"] if t["id"] == "ap_rounds")
    bureau = next(b for b in buildings["buildings"] if b["id"] == "design_bureau")
    ids = []
    for i in range(n):
        t = json.loads(json.dumps(template))
        t.update(id=f"new_tech_{i}", name=f"New Tech {i}", requiresTech=("new_tech_%d" % (i - 1)) if i % 4 else "")
        techs["technologies"].append(t)
        bureau["researches"].append(t["id"])
        ids.append(t["id"])
    write(d, "technologies", techs)
    write(d, "buildings", buildings)
    return ids


def activate(monkeypatch, d: Path, schema_out: Path) -> None:
    """Point the AI stack at the modified data, regenerate the contract for it, and drop every cache."""
    from agent import build_contract
    monkeypatch.setattr(config, "GAME_DATA_DIR", d)
    gamedata.load.cache_clear()
    schema_out.write_text(build_contract.render(gamedata.load()))
    monkeypatch.setattr(config, "SCHEMA_PATH", schema_out)
    plan.reset()


def deactivate() -> None:
    gamedata.load.cache_clear()
    plan.reset()
