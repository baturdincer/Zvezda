"""Phase 3 evidence: content lives in the JSON files only. A copy of the game data with a SEVENTH resource, new units
and many technologies works through the whole AI stack - contract, strict snapshot, cost tool, pre-check, MCP server,
knowledge index - without a single line of code changing."""
import asyncio
import json
import os
import subprocess
import sys

import pytest
from mcp import Client
from mcp.client.stdio import StdioServerParameters

from agent import build_contract
from common import config, gamedata, models, plan as plan_schema, rules
from rag.build_index import build_index
from rag.retriever import KnowledgeIndex

from . import datakit
from .conftest import AI_DIR, load_fixture


@pytest.fixture()
def grown(tmp_path, monkeypatch):
    """Data with a 7th resource ('uranium'), 18 new units (24 in all) and 44 new technologies (48 in all)."""
    d = datakit.copy_data(tmp_path / "data")
    datakit.add_resource(d, "uranium", 75)
    datakit.add_units(d, 18)
    datakit.add_techs(d, 44)
    datakit.activate(monkeypatch, d, tmp_path / "schema.json")
    yield d
    datakit.deactivate()


def snapshot_with_uranium(uranium: int = 40) -> dict:
    s = load_fixture("under_attack_north")
    s["resources"].append({"id": "uranium", "amount": uranium})
    s["workers"]["on_resource"].append({"id": "uranium", "amount": 0})
    return s


def test_the_data_really_grew(grown):
    gd = gamedata.load()
    assert gd.resource_ids == ("steel", "coal", "oil", "grain", "rare_metals", "currency", "uranium")
    assert len(gd.units) == 30 and len(gd.technologies) == 49
    assert gd.starting_resources["uranium"] == 75


def test_the_contract_lists_the_new_content(grown):
    defs = plan_schema.schema()["$defs"]
    assert "new_unit_17" in defs["unit_type"]["enum"] and "new_tech_43" in defs["tech_id"]["enum"]
    assert defs["ASSIGN_WORKERS"]["properties"]["resource"]["enum"] == ["steel", "coal", "oil", "grain", "rare_metals", "uranium"]      # the trade-only currency cannot be worked
    plan = {"summary": "s", "confidence": 0.5, "actions": [
        {"action_type": "TRAIN_UNIT", "unit_type": "new_unit_17", "count": 2, "reason": "r"},
        {"action_type": "RESEARCH", "tech_id": "new_tech_43", "reason": "r"},
        {"action_type": "ASSIGN_WORKERS", "resource": "uranium", "count": 2, "reason": "r"}]}
    assert plan_schema.validate_plan(plan) == []
    plan["actions"][0]["unit_type"] = "new_unit_18"                      # one more than exists
    assert plan_schema.validate_plan(plan)


def test_the_strict_snapshot_requires_every_resource_exactly_once(grown):
    models.AiSafeSnapshot.model_validate(snapshot_with_uranium())
    with pytest.raises(ValueError):                                      # the old 3-resource snapshot is now incomplete
        models.AiSafeSnapshot.model_validate(load_fixture("under_attack_north"))
    bad = snapshot_with_uranium()
    bad["resources"].append({"id": "uranium", "amount": 1})
    with pytest.raises(ValueError):
        models.AiSafeSnapshot.model_validate(bad)


def test_costs_and_precheck_use_the_new_resource(grown):
    snap = snapshot_with_uranium(40)
    plan = {"summary": "s", "confidence": 0.5, "actions": [
        {"action_type": "TRAIN_UNIT", "unit_type": "new_unit_10", "count": 3, "reason": "r"}]}   # 20 uranium + 5 coal each
    assert rules.plan_cost(plan, snap) == {"total": {"coal": 15, "uranium": 60}, "affordable": False, "shortage": {"uranium": 20}}
    res = rules.validate_actions(plan, snap)[0]
    assert not res["ok"] and "uranium" in res["reason"]
    assert rules.validate_actions(plan, snapshot_with_uranium(100))[0]["ok"]


def test_the_knowledge_index_describes_the_new_unit(grown, tmp_path):
    build_index(out_path=tmp_path / "idx.json")
    hits = KnowledgeIndex.load(tmp_path / "idx.json").search("New Unit 5 cost", top_k=3)
    assert any("15 uranium" in h.text for h in hits)


def test_mcp_server_reports_the_new_resource(grown, store, tmp_path):
    session = store.create_session("m", 0, "t")
    store.put_snapshot(session["session_id"], snapshot_with_uranium(40))
    env = {**os.environ, "ZVEZDA_SESSION": session["session_id"], "ZVEZDA_DB": os.environ["ZVEZDA_DB"],
           "ZVEZDA_GAME_DATA": str(grown), "ZVEZDA_SCHEMA": str(config.SCHEMA_PATH), "ZVEZDA_SCOPES": "read,propose"}

    async def go():
        params = StdioServerParameters(command=sys.executable, args=["-m", "mcp_server.server"], cwd=str(AI_DIR), env=env)
        async with Client(params) as c:
            res = await c.call_tool("get_player_resources", {})
            cost = await c.call_tool("estimate_plan_cost", {"items": [{"kind": "unit", "id": "new_unit_10", "count": 3}]})
            sub = await c.call_tool("submit_action_plan", {"message": "ok", "plan": {"summary": "s", "confidence": 0.5, "actions": [
                {"action_type": "TRAIN_UNIT", "unit_type": "new_unit_2", "count": 1, "reason": "r"}]}})
            return [json.loads(r.content[0].text) for r in (res, cost, sub)]
    res, cost, sub = asyncio.run(go())
    assert res["resources"] == {"steel": 320, "coal": 260, "oil": 90, "grain": 240, "rare_metals": 40, "currency": 100, "uranium": 40}
    assert res["workers"]["gathering"]["uranium"] == 0
    assert cost["total"] == {"steel": 0, "coal": 15, "oil": 0, "grain": 0, "rare_metals": 0, "currency": 0, "uranium": 60} and cost["shortage"] == {"uranium": 20}
    assert sub["accepted"] and sub["cost"]["total"] == {"coal": 5, "uranium": 12}


def test_no_python_source_names_a_resource_unit_or_technology():
    """The code paths of phase 3 name no content: only data files, tests and prose may."""
    import re
    names = {"steel", "coal", "oil", "trudovik", "red_guard", "at_rifleman", "t34", "katyusha", "scout_moto",
             "heavy_foundry", "design_bureau", "kommunalka", "five_year_plan", "ap_rounds", "sloped_armor"}
    pattern = re.compile(r"[\"']\b(" + "|".join(sorted(names)) + r")\b[\"']")
    checked = [AI_DIR / "common" / n for n in ("rules.py", "gamedata.py", "models.py", "snapshot.py", "plan.py")] + \
              [AI_DIR / "mcp_server" / "server.py", AI_DIR / "agent" / "llm" / "mock_provider.py",
               AI_DIR / "agent" / "build_contract.py", AI_DIR / "rag" / "build_index.py"]
    offenders = [f"{p.name}:{i}: {line.strip()}" for p in checked for i, line in enumerate(p.read_text().splitlines(), 1)
                 if pattern.search(line) and not line.lstrip().startswith(("#", '"""'))]
    assert offenders == []


def test_committed_contract_matches_the_game_data():
    assert build_contract.OUTPUT.read_text() == build_contract.render(gamedata.load())


def test_contract_cli_check_detects_staleness(tmp_path):
    stale = tmp_path / "schema.json"
    stale.write_text("{}")
    r = subprocess.run([sys.executable, "-m", "agent.build_contract", "--check", "--out", str(stale)], cwd=AI_DIR,
                       capture_output=True, text=True)
    assert r.returncode == 1 and "stale" in r.stderr
    ok = subprocess.run([sys.executable, "-m", "agent.build_contract", "--check"], cwd=AI_DIR, capture_output=True, text=True)
    assert ok.returncode == 0, ok.stderr
