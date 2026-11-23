"""Generates every Zvezda model into UnityRTS/Assets/Resources/Models and a preview contact sheet.

    cd tools/modelgen && python build_models.py            # write .bytes assets + preview.png
    cd tools/modelgen && python build_models.py --preview  # preview only
    cd tools/modelgen && python build_models.py --out DIR --no-preview   # write somewhere else (tests)

Besides `{model}.bytes` (shared) it writes `{model}_{bloc}.bytes` for every unit and building and every bloc in
GameData/factions.json: the same shape re-toned with the bloc's `modelTone` (a placeholder until phase 8 brings
bloc-specific models). The game loads `{model}_{bloc}` first and falls back to `{model}`.
"""
import json
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
GAME_DATA = HERE.parent.parent / "UnityRTS" / "Assets" / "Resources" / "GameData"
OUT = HERE.parent.parent / "UnityRTS" / "Assets" / "Resources" / "Models"


def per_bloc_models():
    """Every unit and building in the game data gets a re-toned copy per bloc; deposits and terrain are shared."""
    ids = []
    for name, key in (("units", "units"), ("buildings", "buildings")):
        ids += [r["id"] for r in json.loads((GAME_DATA / f"{name}.json").read_text(encoding="utf-8"))[key]]
    return ids


PER_BLOC = per_bloc_models()


def all_models():
    import buildings, deposits, east, infantry, terrain, vehicles
    return [
        ("trudovik", infantry.trudovik()), ("red_guard", infantry.red_guard()), ("at_rifleman", infantry.at_rifleman()),
        ("t34", vehicles.t34()), ("scout_moto", vehicles.scout_moto()), ("katyusha", vehicles.katyusha()),
        ("assembly", buildings.assembly()), ("heavy_foundry", buildings.heavy_foundry()),
        ("design_bureau", buildings.design_bureau()), ("kommunalka", buildings.kommunalka()),
        ("farm", buildings.farm()), ("depot", buildings.depot()), ("tax_office", buildings.tax_office()),
        # phase 8b: the Eastern roster
        ("opolchenets", east.opolchenets()), ("bronebojshchik", east.bronebojshchik()), ("sapper", east.sapper()), ("commissar", east.commissar()),
        ("su100", east.su100()), ("is2", east.is2()),
        ("enlistment_office", east.enlistment_office()), ("kolkhoz", east.kolkhoz()), ("railway_depot", east.railway_depot()),
        ("party_committee", east.party_committee()), ("radio_tower", east.radio_tower()), ("gun_emplacement", east.gun_emplacement()),
        ("deposit_steel", deposits.steel()), ("deposit_coal", deposits.coal()), ("deposit_oil", deposits.oil()),
        ("deposit_rare_metals", deposits.rare_metals()),
        ("rail", terrain.rail()),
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
    import terrain
    for name, mesh in models + [("ground", terrain.ground())]:
        mesh.save(out / f"{name}.bytes")
        if verbose:
            print(f"{name:16} {mesh.stats()[0]:6} verts {mesh.stats()[1]:6} tris")
    for faction in factions():
        tone = tone_of(faction)
        for name, mesh in models:
            if name in PER_BLOC:
                mesh.recolored(**tone).save(out / f"{name}_{faction['id']}.bytes")
        if verbose:
            print(f"bloc {faction['id']:6} {len(PER_BLOC)} re-toned models (modelTone {faction.get('modelTone')})")


if __name__ == "__main__":
    models = all_models()
    args = sys.argv[1:]
    if "--preview" not in args:
        write_all(models, Path(args[args.index("--out") + 1]) if "--out" in args else OUT)
    if "--no-preview" not in args:
        import preview
        preview.sheet(models, HERE / "preview.png")
        print("preview ->", HERE / "preview.png")
