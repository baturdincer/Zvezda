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


def test_every_unit_and_building_has_a_file_for_every_bloc(built):
    out, bm = built
    factions = [f["id"] for f in bm.factions()]
    assert factions == ["east", "west"]
    for name in bm.PER_BLOC:
        assert (out / f"{name}.bytes").exists()
        for f in factions:
            assert (out / f"{name}_{f}.bytes").exists(), f"{name}_{f}"
    assert not (out / "deposit_steel_east.bytes").exists()          # deposits and terrain are shared


def test_per_bloc_models_come_from_the_game_data():
    import build_models
    data = json.loads((config.GAME_DATA_DIR / "units.json").read_text())["units"] + \
        json.loads((config.GAME_DATA_DIR / "buildings.json").read_text())["buildings"]
    assert {r["id"] for r in data} == set(build_models.PER_BLOC)


def test_the_eastern_tone_is_the_original_and_the_western_one_is_not(built):
    out, bm = built
    for name in bm.PER_BLOC:
        assert (out / f"{name}_east.bytes").read_bytes() == (out / f"{name}.bytes").read_bytes(), name
        assert (out / f"{name}_west.bytes").read_bytes() != (out / f"{name}.bytes").read_bytes(), name


def test_only_untinted_surfaces_change_and_the_shapes_do_not(built):
    out, bm = built
    for name in ("t34", "assembly", "trudovik"):
        n0, i0, base = read(out / f"{name}.bytes")
        n1, i1, west = read(out / f"{name}_west.bytes")
        assert (n0, i0) == (n1, i1)
        changed_untinted = 0
        for b, w in zip(base, west):
            assert b[:6] == w[:6]                                       # same position and normal
            if b[9] == 255:
                assert b[6:] == w[6:]                                   # team-tinted vertices keep colour and flag
            else:
                assert w[9] == 0
                changed_untinted += b[6:9] != w[6:9]
        assert changed_untinted > 0
