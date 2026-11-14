"""Generates every Zvezda model into UnityRTS/Assets/Resources/Models and a preview contact sheet.

    cd tools/modelgen && python build_models.py            # write .bytes assets + preview.png
    cd tools/modelgen && python build_models.py --preview  # preview only
"""
import sys
from pathlib import Path

import preview

HERE = Path(__file__).resolve().parent
OUT = HERE.parent.parent / "UnityRTS" / "Assets" / "Resources" / "Models"


def all_models():
    import buildings, deposits, infantry, terrain, vehicles
    return [
        ("trudovik", infantry.trudovik()), ("red_guard", infantry.red_guard()), ("at_rifleman", infantry.at_rifleman()),
        ("t34", vehicles.t34()), ("scout_moto", vehicles.scout_moto()), ("katyusha", vehicles.katyusha()),
        ("assembly", buildings.assembly()), ("heavy_foundry", buildings.heavy_foundry()),
        ("design_bureau", buildings.design_bureau()), ("kommunalka", buildings.kommunalka()),
        ("deposit_steel", deposits.steel()), ("deposit_coal", deposits.coal()), ("deposit_oil", deposits.oil()),
        ("rail", terrain.rail()),
    ]


if __name__ == "__main__":
    models = all_models()
    if "--preview" not in sys.argv:
        OUT.mkdir(parents=True, exist_ok=True)
        import terrain
        models_to_write = models + [("ground", terrain.ground())]
        for name, mesh in models_to_write:
            mesh.save(OUT / f"{name}.bytes")
            print(f"{name:16} {mesh.stats()[0]:6} verts {mesh.stats()[1]:6} tris")
    preview.sheet(models, HERE / "preview.png")
    print("preview ->", HERE / "preview.png")
