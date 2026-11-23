"""tools/modelgen writes a re-toned copy of every unit and building for every bloc ({model}_{bloc}.bytes)."""
import json
import struct
import sys

import pytest

pytest.importorskip("numpy")
from common import config  # noqa: E402

MODELGEN = config.REPO_DIR / "tools" / "modelgen"
sys.path.insert(0, str(MODELGEN))


def read(path):
    data = path.read_bytes()
    assert data[:4] == b"ZVM1"
    n, idx = struct.unpack_from("<ii", data, 4)
    verts = [struct.unpack_from("<6f4B", data, 12 + i * 28) for i in range(n)]
    return n, idx, verts


@pytest.fixture(scope="module")
def built(tmp_path_factory):
    import build_models
    out = tmp_path_factory.mktemp("models")
    build_models.write_all(build_models.all_models(), out, verbose=False)
    return out, build_models


def test_every_unit_and_building_has_a_file_for_its_bloc(built):
    """Bloc content has `{model}.bytes` and `{model}_{bloc}.bytes` of its own bloc only; content shared by both blocs has both."""
    out, bm = built
    factions = [f["id"] for f in bm.factions()]
    assert factions == ["east", "west"]
    for name, owner in bm.BLOC_OF.items():
        assert (out / f"{name}.bytes").exists()
        for f in factions:
            assert (out / f"{name}_{f}.bytes").exists() == (owner in ("any", f)), f"{name}_{f}"
    assert not (out / "deposit_steel_east.bytes").exists()          # deposits and terrain are shared


def test_per_bloc_models_come_from_the_game_data():
    import build_models
    data = json.loads((config.GAME_DATA_DIR / "units.json").read_text())["units"] + \
        json.loads((config.GAME_DATA_DIR / "buildings.json").read_text())["buildings"]
    assert {r["id"] for r in data} == set(build_models.PER_BLOC)


def test_bloc_content_keeps_its_own_colours_and_shared_content_is_re_toned_per_bloc(built):
    out, bm = built
    for name, owner in bm.BLOC_OF.items():
        if owner == "any":
            assert (out / f"{name}_east.bytes").read_bytes() == (out / f"{name}.bytes").read_bytes(), name       # the Eastern tone is the original
            assert (out / f"{name}_west.bytes").read_bytes() != (out / f"{name}.bytes").read_bytes(), name
        else:
            assert (out / f"{name}_{owner}.bytes").read_bytes() == (out / f"{name}.bytes").read_bytes(), name     # modelled as it is


def test_only_untinted_surfaces_change_and_the_shapes_do_not(built, tmp_path):
    """The per-bloc re-tone of shared content changes only untinted colours. No unit or building is shared any more, so the check runs on a
    shared copy of two models written the way the generator writes shared content."""
    import meshkit
    import build_models
    models = dict(build_models.all_models())
    for name in ("t34", "assembly", "trudovik"):
        base = models[name]
        base.save(tmp_path / f"{name}.bytes")
        base.recolored(**build_models.tone_of(build_models.factions()[1])).save(tmp_path / f"{name}_west.bytes")
        n0, i0, b0 = read(tmp_path / f"{name}.bytes")
        n1, i1, w0 = read(tmp_path / f"{name}_west.bytes")
        assert (n0, i0) == (n1, i1)
        changed_untinted = 0
        for b, w in zip(b0, w0):
            assert b[:6] == w[:6]                                       # same position and normal
            if b[9] == 255:
                assert b[6:] == w[6:]                                   # team-tinted vertices keep colour and flag
            else:
                assert w[9] == 0
                changed_untinted += b[6:9] != w[6:9]
        assert changed_untinted > 0


# ---- phase 8b: the Eastern models ---------------------------------------------------------------------------
EAST_MODELS = ["opolchenets", "bronebojshchik", "sapper", "commissar", "su100", "is2", "enlistment_office", "kolkhoz",
               "railway_depot", "party_committee", "radio_tower", "gun_emplacement"]


def read_with_triangles(path):
    data = path.read_bytes()
    n, idx = struct.unpack_from("<ii", data, 4)
    verts = [struct.unpack_from("<6f4B", data, 12 + i * 28) for i in range(n)]
    tris = [struct.unpack_from("<3I", data, 12 + n * 28 + i * 12) for i in range(idx // 3)]
    return verts, tris


def test_every_eastern_unit_and_building_has_a_model():
    import build_models
    names = {n for n, _ in build_models.all_models()}
    assert set(EAST_MODELS) <= names
    data = json.loads((config.GAME_DATA_DIR / "units.json").read_text())["units"] + \
        json.loads((config.GAME_DATA_DIR / "buildings.json").read_text())["buildings"]
    for r in data:
        assert r["id"] in names, f"{r['id']} has no model generator"


@pytest.mark.parametrize("name", EAST_MODELS + ["village", "trade_colony"])
def test_eastern_model_normals_point_outward_and_triangles_are_wound_to_match(built, name):
    """Every triangle's winding must agree with its vertex normals (otherwise it is culled or lit from the inside), the normals must be unit
    length, and the model must have a sensible size and polygon budget."""
    out, _ = built
    verts, tris = read_with_triangles(out / f"{name}.bytes")
    assert 100 < len(tris) < 1500
    xs = [v[0] for v in verts]; ys = [v[1] for v in verts]; zs = [v[2] for v in verts]
    assert min(ys) >= -0.05 and max(ys) < 6.0
    assert max(xs) - min(xs) < 5.0 and max(zs) - min(zs) < 5.5
    wrong = 0
    for a, b, c in tris:
        pa, pb, pc = (verts[i][:3] for i in (a, b, c))
        e1 = [pb[k] - pa[k] for k in range(3)]; e2 = [pc[k] - pa[k] for k in range(3)]
        cross = [e1[1] * e2[2] - e1[2] * e2[1], e1[2] * e2[0] - e1[0] * e2[2], e1[0] * e2[1] - e1[1] * e2[0]]
        length = sum(x * x for x in cross) ** 0.5
        if length < 1e-9:
            continue
        n = [sum(verts[i][3 + k] for i in (a, b, c)) / 3 for k in range(3)]
        if sum(cross[k] * n[k] for k in range(3)) / length < 0:
            wrong += 1
    for v in verts:
        assert abs(sum(x * x for x in v[3:6]) ** 0.5 - 1.0) < 0.02
    assert wrong == 0, f"{wrong} triangles wound against their normals"


def test_the_neutral_settlements_have_models_and_the_ground_is_no_longer_a_model(built):
    out, _ = built
    for name in ("village", "trade_colony"):
        assert (out / f"{name}.bytes").exists()
        assert not (out / f"{name}_east.bytes").exists() and not (out / f"{name}_west.bytes").exists()      # neutral: no bloc version
    assert not (out / "ground.bytes").exists() and not (out / "rail.bytes").exists()                          # drawn from the map seed at run time (Sim/Map/TerrainMesh)
