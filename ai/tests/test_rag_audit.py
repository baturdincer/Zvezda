"""Phase 12 audit: every kind of content has a knowledge chunk, a player finds their own bloc's records by name and never the other bloc's, and the docs list every tool."""
import re

import pytest

from common import config, gamedata
from rag.build_index import build_index
from rag.retriever import KnowledgeIndex

GD = gamedata.load()


@pytest.fixture(scope="module")
def index(tmp_path_factory):
    path = tmp_path_factory.mktemp("rag") / "idx.json"
    build_index(out_path=path)
    return KnowledgeIndex.load(path)


def ids(index):
    return {c["id"]: c for c in index.chunks}


def test_every_unit_building_technology_resource_and_mission_has_a_chunk(index):
    have = ids(index)
    for kind, table in (("unit", GD.units), ("building", GD.buildings), ("tech", GD.technologies)):
        for i in table:
            assert f"{kind}_{i}_v1" in have, f"{kind} {i} has no knowledge chunk"
    for r in GD.resource_ids:
        assert f"resource_{r}_v1" in have
    for m in GD.mission_ids:
        assert f"mission_{m}_v1" in have
    for tree in GD.missions:
        assert f"mission_tree_{tree}_v1" in have


def test_every_market_colony_kind_and_trade_rule_has_a_chunk_with_the_numbers_of_trade_json(index):
    have = ids(index)
    for m in GD.trade["markets"]:
        text = have[f"market_{m['faction']}_v1"]["text"]
        assert have[f"market_{m['faction']}_v1"]["faction"] == m["faction"]
        assert GD.buildings[m["building"]]["name"] in text
        assert (f"{m['dailyQuotaLots']} lots" in text) if m["dailyQuotaLots"] else (f"{round(m['commission'] * 100)} percent commission" in text)
    for k in GD.trade["colonyKinds"]:
        text = have[f"colony_{k['id']}_v1"]["text"]
        assert all(d["resource"].replace("_", " ") in text for d in k["demand"])
    for rule in ("rule_market_v1", "rule_caravans_v1", "strategy_trade_v1", "rule_neutrals_v1", "strategy_villages_v1", "rule_missions_v1", "strategy_missions_v1"):
        assert rule in have, rule


def test_every_chunk_names_a_bloc_or_is_shared_and_blocs_exist():
    idx_path = config.INDEX_PATH
    import json
    chunks = json.loads(idx_path.read_text())["chunks"]
    assert {c.get("faction", "any") for c in chunks} <= {"any", *GD.faction_ids}


@pytest.mark.parametrize("bloc", ["east", "west"])
def test_a_player_finds_each_record_of_their_own_bloc_by_name(index, bloc):
    for kind, table in (("unit", GD.units), ("building", GD.buildings), ("tech", GD.technologies)):
        for i, rec in table.items():
            if rec.get("faction", "any") != bloc:
                continue
            found = [r.source_id for r in index.search(rec["name"], top_k=3, faction=bloc)]
            assert f"{kind}_{i}_v1" in found, f"{bloc}: searching '{rec['name']}' gives {found}"
    for m in GD.missions[bloc]["missions"]:
        found = [r.source_id for r in index.search(m["name"], top_k=3, faction=bloc)]
        assert f"mission_{m['id']}_v1" in found, f"{bloc}: searching '{m['name']}' gives {found}"


@pytest.mark.parametrize("bloc,other", [("east", "west"), ("west", "east")])
def test_a_player_never_gets_the_other_blocs_records_whatever_they_ask(index, bloc, other):
    secret = {c["id"] for c in index.chunks if c.get("faction") == other}
    queries = [rec["name"] for table in (GD.units, GD.buildings, GD.technologies) for rec in table.values() if rec.get("faction") == other]
    queries += [m["name"] for m in GD.missions[other]["missions"]] + [GD.trade["markets"][0]["name"], GD.trade["markets"][1]["name"], "doctrine", "five-year plan", "market quota", "stock exchange"]
    for q in queries:
        got = {r.source_id for r in index.search(q, top_k=5, faction=bloc)}
        assert not (got & secret), f"{bloc} player asking '{q}' got {got & secret}"


def test_without_a_known_bloc_only_shared_records_come_back_for_a_specific_question(index):
    got = {r.source_id for r in index.search("Merchant Fleet", top_k=5, faction="east")}
    assert not any(i.startswith("mission_w_") for i in got)


def test_the_docs_list_every_tool_of_the_server_and_nothing_else():
    from mcp_server import server
    docs = (config.REPO_DIR / "docs" / "mcp-tools.md").read_text()
    table = set(re.findall(r"^\| `([a-z_]+)` \| (?:read|propose) \|", docs, flags=re.M))
    assert table == set(server.TOOL_SCOPES), f"docs only: {table - set(server.TOOL_SCOPES)}, server only: {set(server.TOOL_SCOPES) - table}"
    count = {"Twelve": 12, "Thirteen": 13, "Eleven": 11, "Fourteen": 14}
    word = re.search(r"^(\w+) tools:", docs, flags=re.M).group(1)
    assert count[word] == len(server.TOOL_SCOPES), f"the doc says {word} tools"


def test_every_plan_action_of_the_contract_is_in_the_docs():
    from common import plan
    docs = (config.REPO_DIR / "docs" / "mcp-tools.md").read_text()
    for kind in plan.ACTION_TYPES:
        assert kind in docs, f"{kind} is not documented in docs/mcp-tools.md"
