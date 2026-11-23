import json

import pytest

from common import config, gamedata
from rag.build_index import build_index
from rag.retriever import KnowledgeIndex


@pytest.fixture(scope="module")
def index(tmp_path_factory):
    path = tmp_path_factory.mktemp("idx") / "index.json"
    build_index(out_path=path)
    return KnowledgeIndex.load(path)


def test_knowledge_base_meets_assignment_minimums(index):
    kinds = [c["type"] for c in index.chunks]
    assert kinds.count("unit") >= 6
    assert kinds.count("technology") >= 4
    assert kinds.count("rule") + kinds.count("strategy") >= 5


def test_index_build_is_deterministic(tmp_path):
    a = build_index(out_path=tmp_path / "a.json")
    b = build_index(out_path=tmp_path / "b.json")
    assert a["content_hash"] == b["content_hash"]
    assert (tmp_path / "a.json").read_bytes() == (tmp_path / "b.json").read_bytes()


def test_committed_index_is_up_to_date(tmp_path):
    fresh = build_index(out_path=tmp_path / "fresh.json")
    committed = json.loads(config.INDEX_PATH.read_text(encoding="utf-8"))
    assert committed["content_hash"] == fresh["content_hash"], "run: python -m rag.build_index"


@pytest.mark.parametrize("query,expected", [
    ("what counters tanks", "rule_counters_v1"),
    ("counter cavalry", "unit_t34_v1"),
    ("What does the Five-Year Plan do?", "tech_five_year_plan_v1"),
    ("how do I win the match", "rule_win_condition_v1"),
    ("population cap housing", "building_kommunalka_v1"),
    ("Bronebóyshchik cost", "unit_bronebojshchik_v1"),
    ("broneboyshchik", "unit_bronebojshchik_v1"),
    ("sloped armour prerequisite", "tech_sloped_armor_v1"),
    ("what can the enemy see fog", "rule_fog_of_war_v1"),
    ("best unit to destroy buildings", "unit_katyusha_v1"),
])
def test_relevant_chunk_in_top_3(index, query, expected):
    assert expected in [r.source_id for r in index.search(query, top_k=3, faction="east")]


def test_top_k_is_clamped(index):
    assert len(index.search("steel coal oil", top_k=99)) <= 5
    assert len(index.search("steel coal oil", top_k=0)) >= 1


def test_unit_chunks_carry_real_game_numbers(index):
    t34 = next(c for c in index.chunks if c["id"] == "unit_t34_v1")
    cost = gamedata.load().units["t34"]["cost"]
    assert f"{cost['steel']} steel" in t34["text"] and f"{cost['oil']} oil" in t34["text"]
