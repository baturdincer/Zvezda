"""Generates every Zvezda model into UnityRTS/Assets/Resources/Models and a preview contact sheet.

    cd tools/modelgen && python build_models.py            # write .bytes assets + preview.png
    cd tools/modelgen && python build_models.py --preview  # preview only
    cd tools/modelgen && python build_models.py --out DIR --no-preview   # write somewhere else (tests)

Besides `{model}.bytes` it writes `{model}_{bloc}.bytes` for the bloc each unit and building belongs to (`faction` in the game
data): exactly the modelled shape. Content marked `any` (shared by both blocs) gets a copy per bloc re-toned with the bloc's
`modelTone`. The game loads `{model}_{bloc}` first and falls back to `{model}`.
"""
import json
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
GAME_DATA = HERE.parent.parent / "UnityRTS" / "Assets" / "Resources" / "GameData"
OUT = HERE.parent.parent / "UnityRTS" / "Assets" / "Resources" / "Models"


def per_bloc_models():
    """Every unit and building in the game data, with the bloc it belongs to ('any' = both); deposits and terrain are shared."""
    ids = {}
    for name, key in (("units", "units"), ("buildings", "buildings")):
        for r in json.loads((GAME_DATA / f"{name}.json").read_text(encoding="utf-8"))[key]:
            ids[r["id"]] = r.get("faction", "any")
    return ids


BLOC_OF = per_bloc_models()
PER_BLOC = list(BLOC_OF)


def all_models():
    import buildings, deposits, east, infantry, neutral, vehicles, west
    return [
        ("trudovik", infantry.trudovik()), ("red_guard", infantry.red_guard()),
        ("t34", vehicles.t34()), ("scout_moto", vehicles.scout_moto()), ("katyusha", vehicles.katyusha()),
        ("assembly", buildings.assembly()), ("heavy_foundry", buildings.heavy_foundry()),
        ("design_bureau", buildings.design_bureau()), ("kommunalka", buildings.kommunalka()),
        # phase 8b: the Eastern roster
        ("opolchenets", east.opolchenets()), ("bronebojshchik", east.bronebojshchik()), ("sapper", east.sapper()), ("commissar", east.commissar()),
        ("su100", east.su100()), ("is2", east.is2()),
        ("enlistment_office", east.enlistment_office()), ("kolkhoz", east.kolkhoz()), ("railway_depot", east.railway_depot()),
        ("party_committee", east.party_committee()), ("radio_tower", east.radio_tower()), ("gun_emplacement", east.gun_emplacement()),
        # phase 8c: the Western roster
        ("laborer", west.laborer()), ("gi_rifleman", west.gi_rifleman()), ("bazooka_team", west.bazooka_team()), ("engineer", west.engineer()),
        ("medic", west.medic()), ("captain", west.captain()), ("jeep", west.jeep()), ("sherman", west.sherman()), ("hellcat", west.hellcat()),
        ("pershing", west.pershing()), ("priest", west.priest()),
        ("capitol", west.capitol()), ("suburban_housing", west.suburban_housing()), ("farm", west.farm()), ("barracks", west.barracks()),
        ("motor_pool", west.motor_pool()), ("research_lab", west.research_lab()), ("stock_exchange", west.stock_exchange()),
        ("trade_station", west.trade_station()), ("radar_station", west.radar_station()), ("bunker", west.bunker()), ("press_office", west.press_office()),
        ("deposit_steel", deposits.steel()), ("deposit_coal", deposits.coal()), ("deposit_oil", deposits.oil()),
        ("deposit_rare_metals", deposits.rare_metals()),
        # phase 9: neutral settlements (the ground, lakes, rocks, trees and railway are no longer models: TerrainMesh draws them from the map seed)
        ("village", neutral.village()), ("trade_colony", neutral.trade_colony()),
        # phase 10: the trade caravans
        ("supply_truck", east.supply_truck()), ("trade_convoy", west.trade_convoy()),
    ]


def factions():
    return json.loads((GAME_DATA / "factions.json").read_text(encoding="utf-8"))["factions"]


def hex_rgb(value: str):
    return tuple(int(value[i:i + 2], 16) / 255.0 for i in (1, 3, 5))


def tone_of(faction: dict) -> dict:
    t = faction.get("modelTone") or {}
    return {"saturation": t.get("saturation", 1.0), "value": t.get("value", 1.0), "mix": t.get("mix", 0.0),
            "mix_color": hex_rgb(t.get("mixColor", "#000000"))}


def write_all(models, out: Path, verbose=True):
    out.mkdir(parents=True, exist_ok=True)
    for name, mesh in models:
        mesh.save(out / f"{name}.bytes")
        if verbose:
            print(f"{name:16} {mesh.stats()[0]:6} verts {mesh.stats()[1]:6} tris")
    for faction in factions():
        tone = tone_of(faction)
        n = 0
        for name, mesh in models:
            owner = BLOC_OF.get(name)
            if owner is None or owner not in ("any", faction["id"]):
                continue                                                  # another bloc's content: this bloc never loads it
            # bloc content is drawn in its own colours as modelled; only content shared by both blocs is re-toned per bloc
            (mesh.recolored(**tone) if owner == "any" else mesh).save(out / f"{name}_{faction['id']}.bytes")
            n += 1
        if verbose:
            print(f"bloc {faction['id']:6} {n} models (modelTone {faction.get('modelTone')} for shared content)")


if __name__ == "__main__":
    models = all_models()
    args = sys.argv[1:]
    if "--preview" not in args:
        write_all(models, Path(args[args.index("--out") + 1]) if "--out" in args else OUT)
    if "--no-preview" not in args:
        import preview
        preview.sheet(models, HERE / "preview.png")
        print("preview ->", HERE / "preview.png")
