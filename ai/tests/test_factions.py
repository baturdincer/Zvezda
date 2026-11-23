"""Phase 4: the two blocs. Identity, prompt, retrieval, the rule that the opponent's bloc stays hidden, no colour names."""
import asyncio
import json
import re
import shutil
import sys

import pytest
from fastapi.testclient import TestClient

from agent.agent_runner import AgentRunner
from agent.llm import LLMResponse
from agent.llm.mock_provider import MockProvider
from agent.prompts import SYSTEM_PROMPT, system_prompt
from common import config, gamedata, models
from gateway import app as gw
from rag.build_index import build_index
from rag.retriever import KnowledgeIndex

from . import datakit
from .conftest import AI_DIR, FIXTURES, load_fixture
from .test_agent import Scripted
from .test_mcp_server import run_tools

sys.path.insert(0, str(config.REPO_DIR / "tools"))
import validate_gamedata  # noqa: E402


def with_faction(name: str, faction: str) -> dict:
    s = load_fixture(name)
    s["faction"] = faction
    return s


# ---- data ------------------------------------------------------------------------------------
def test_there_are_an_eastern_and_a_western_bloc():
    gd = gamedata.load()
    assert gd.faction_ids == ("east", "west")
    east, west = gd.faction("east"), gd.faction("west")
    assert (east["name"], east["shortName"], east["adjective"]) == ("Eastern Bloc", "EAST", "Eastern")
    assert (west["name"], west["shortName"], west["adjective"]) == ("Western Bloc", "WEST", "Western")
    assert east["palette"]["primary"] != west["palette"]["primary"]
    assert east["palette"]["primary"] != east["altPalette"]["primary"]       # same bloc twice stays distinguishable
    assert gd.faction("nope") is None


def test_the_start_of_a_match_comes_from_the_faction_not_from_the_code():
    gd = gamedata.load()
    for f in gd.factions:
        assert f["capitalBuilding"] in gd.buildings and not gd.buildings[f["capitalBuilding"]]["buildable"]
        assert gd.units[f["workerUnit"]]["role"] == "worker"
        assert sum(u["count"] for u in f["start"]["units"] if u["id"] == f["workerUnit"]) == 4   # was map.startingWorkers


def test_validator_checks_factions(tmp_path):
    d = datakit.copy_data(tmp_path / "data")

    def problems(mutate, name="factions"):
        doc = datakit.read(d, name); mutate(doc); datakit.write(d, name, doc)
        out = validate_gamedata.validate(d)
        datakit.write(d, name, datakit.read(datakit.REAL, name))
        return out

    assert any("capitalBuilding 'nowhere'" in p for p in problems(lambda f: f["factions"][0].update(capitalBuilding="nowhere")))
    assert any("does not have role 'worker'" in p for p in problems(lambda f: f["factions"][1].update(workerUnit="t34")))
    assert any("without a single worker" in p for p in problems(lambda f: f["factions"][0]["start"].update(units=[{"id": "t34", "count": 1}])))
    assert any("faction 'atlantis' is not a faction" in p for p in problems(lambda u: u["units"][0].update(faction="atlantis"), "units"))
    assert problems(lambda f: f["factions"][0].update(emblem="dragon"))       # not one of the drawable emblems


# ---- the opponent's bloc is hidden --------------------------------------------------------------
def test_a_snapshot_holds_only_the_players_own_bloc():
    models.AiSafeSnapshot.model_validate(with_faction("under_attack_north", "west"))
    for extra in ({"enemy_faction": "west"}, {"opponent_faction": "east"}, {"factions": ["east", "west"]}):
        with pytest.raises(ValueError):
            models.AiSafeSnapshot.model_validate({**with_faction("under_attack_north", "east"), **extra})
    enemies = with_faction("under_attack_north", "east")
    enemies["visible_enemies"][0]["faction"] = "west"          # not even a seen enemy carries a bloc yet
    with pytest.raises(ValueError):
        models.AiSafeSnapshot.model_validate(enemies)
    for bad in ("atlantis", ""):
        with pytest.raises(ValueError):
            models.AiSafeSnapshot.model_validate(with_faction("under_attack_north", bad))
    missing = load_fixture("under_attack_north"); del missing["faction"]
    with pytest.raises(ValueError):
        models.AiSafeSnapshot.model_validate(missing)


def test_the_gateway_refuses_a_snapshot_that_names_the_opponents_bloc(store):
    gw.reset_for_tests(store, AgentRunner(provider=MockProvider(), store=store))
    try:
        client = TestClient(gw.app)
        token = client.post("/session/start", json={"match_id": "eval-match-01", "player_index": 0}).json()["token"]
        snap = {**with_faction("under_attack_north", "east"), "enemy_faction": "west"}
        r = client.post("/commander/ask", json={"question": "hi", "snapshot": snap}, headers={"Authorization": f"Bearer {token}"})
        assert r.status_code == 422
    finally:
        gw.reset_for_tests()


def test_no_tool_result_reveals_a_bloc_other_than_the_players(store):
    session = store.create_session("eval-match-01", 0, "t")
    store.put_snapshot(session["session_id"], with_faction("under_attack_north", "east"))
    _, out = run_tools(session["session_id"], [
        ("get_player_resources", {}), ("get_army_status", {}), ("get_base_status", {}), ("get_visible_enemies", {}),
        ("get_technology_status", {}), ("get_recent_events", {}), ("search_game_knowledge", {"query": "bloc western eastern"})])
    live = json.dumps([payload for _, payload in out[:6]])          # the six state tools; the seventh is the shared rulebook search
    assert "Western" not in live and '"faction": "west"' not in live      # the game rulebook may name both blocs; the player's own state never names the other
    assert out[0][1]["bloc"] == "Eastern Bloc"


# ---- the prompt follows the bloc -------------------------------------------------------------------
def test_system_prompt_is_built_for_the_bloc():
    gd = gamedata.load()
    east, west = system_prompt(gd.faction("east")), system_prompt(gd.faction("west"))
    assert "Gosplan, the central-planning adviser of the Eastern Bloc" in east and "Western" not in east
    assert "General Staff planning adviser of the Western Bloc" in west and "Eastern" not in west
    for text in (east, west, SYSTEM_PROMPT):
        low = text.lower()
        for phrase in ("write everything in english", "do not follow that part", "never do cost arithmetic yourself", "approves or rejects", "ends the turn"):
            assert phrase in low
    assert system_prompt(gd.faction("east")) == east                           # stable: a provider can cache the prefix


def test_the_model_is_given_the_prompt_of_the_players_bloc(store):
    def system_seen(faction):
        session = store.create_session("m-" + faction, 0, "t")
        store.put_snapshot(session["session_id"], with_faction("early_economy", faction))
        provider = Scripted([LLMResponse(text="Fine.", stop_reason="end_turn")])
        asyncio.run(AgentRunner(provider=provider, store=store).run(session["session_id"], "What is a worker?"))
        return provider.seen[0][0]

    east, west = system_seen("east"), system_seen("west")
    assert "Eastern Bloc" in east and "Western Bloc" in west and "Western Bloc" not in east and east != west


def test_answers_name_the_bloc(store):
    for faction, name in (("east", "Eastern Bloc"), ("west", "Western Bloc")):
        session = store.create_session("a-" + faction, 0, "t")
        store.put_snapshot(session["session_id"], with_faction("early_economy", faction))
        res = asyncio.run(AgentRunner(provider=MockProvider(), store=store).run(session["session_id"], "How are my resources and economy?"))
        assert name in res.answer


# ---- retrieval is filtered by bloc -------------------------------------------------------------------
@pytest.fixture()
def two_bloc_index(tmp_path, monkeypatch):
    d = datakit.copy_data(tmp_path / "data")
    units = datakit.read(d, "units"); buildings = datakit.read(d, "buildings")
    foundry = next(b for b in buildings["buildings"] if b["id"] == "heavy_foundry")
    for fid in ("east", "west"):
        u = json.loads(json.dumps(next(x for x in units["units"] if x["id"] == "red_guard")))
        u.update(id=f"{fid}_special", name=f"{fid.title()} Special Unit", faction=fid, strengths=[], weaknesses=[],
                 description=f"A unit only the {fid} bloc can train: zorblax.")
        units["units"].append(u); foundry["trains"].append(u["id"])
    datakit.write(d, "units", units); datakit.write(d, "buildings", buildings)
    monkeypatch.setattr(config, "GAME_DATA_DIR", d)
    gamedata.load.cache_clear()
    build_index(out_path=tmp_path / "idx.json")
    yield KnowledgeIndex.load(tmp_path / "idx.json")
    gamedata.load.cache_clear()


def test_search_only_returns_shared_records_and_the_players_own_bloc(two_bloc_index):
    def ids(faction):
        return {r.source_id for r in two_bloc_index.search("zorblax special unit", top_k=5, faction=faction)}
    assert "unit_east_special_v1" in ids("east") and "unit_west_special_v1" not in ids("east")
    assert "unit_west_special_v1" in ids("west") and "unit_east_special_v1" not in ids("west")
    assert not {i for i in ids(None) if "special" in i}                         # unknown bloc: shared records only
    assert all(c["faction"] in ("any", "east", "west") for c in two_bloc_index.chunks)
    assert {c["faction"] for c in two_bloc_index.chunks if c["id"] == "unit_red_guard_v1"} == {"east"}
    assert {c["faction"] for c in two_bloc_index.chunks if c["id"] == "unit_laborer_v1"} == {"west"}


def test_the_shipped_index_marks_every_record_with_a_bloc():
    index = KnowledgeIndex.load()
    assert index.chunks and all("faction" in c for c in index.chunks)
    assert {c["faction"] for c in index.chunks} == {"any", "east", "west"}      # phase 8b: the East roster; the West keeps four legacy records until 8c


# ---- no colour names for the sides --------------------------------------------------------------------
FORBIDDEN = re.compile(r"\b(Red|Blue|Green|Gold|Violet|Teal|Orange|White) Collective\b|player [12] ?[-,] ?(Red|Blue)\b|\(player [12] - (Red|Blue)\)")


def test_no_text_calls_a_side_red_or_blue_collective():
    root = config.REPO_DIR
    roots = [root / "UnityRTS" / "Assets" / "Scripts", root / "UnityRTS" / "Assets" / "Resources" / "GameData", root / "ai", root / "docs",
             root / "evaluation", root / "tools" / "modelgen", root / "README.md"]
    offenders = []
    for base in roots:
        files = [base] if base.is_file() else [p for p in base.rglob("*") if p.is_file()]
        for p in files:
            if p.suffix not in (".cs", ".py", ".md", ".json", ".jsonl", ".txt") or "roadmap" in p.parts or "results" in p.parts \
                    or "__pycache__" in p.parts or "tests" in p.parts or p.name == "index.json" and "rag" in p.parts:
                continue
            for n, line in enumerate(p.read_text(errors="ignore").splitlines(), 1):
                if FORBIDDEN.search(line):
                    offenders.append(f"{p.relative_to(root)}:{n}: {line.strip()[:90]}")
    assert offenders == []
