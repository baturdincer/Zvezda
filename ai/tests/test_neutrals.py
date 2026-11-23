"""Phase 9: villages and trade colonies in the AI's view of the game: only what the player has found, never a position, never a hidden one."""
import json

import pytest
from pydantic import ValidationError

from common import gamedata, models
from .conftest import load_fixture
from .test_mcp_server import run_tools


def fixture(name="mid_game_tech"):
    return load_fixture(name)


def test_the_fixture_with_found_neutrals_is_a_valid_snapshot():
    snap = models.AiSafeSnapshot.model_validate(fixture())
    assert {n.kind for n in snap.visible_neutrals} == {"village", "trade_colony"}


@pytest.mark.parametrize("extra", [{"x": 12.0}, {"z": -4.0}, {"position": [1, 2]}, {"player_index": 1}, {"faction": "west"}])
def test_a_neutral_cannot_carry_a_position_or_an_owner_identity(extra):
    snap = fixture()
    snap["visible_neutrals"][0].update(extra)
    with pytest.raises(ValidationError):
        models.AiSafeSnapshot.model_validate(snap)


def test_owner_can_only_be_one_of_four_words():
    snap = fixture()
    snap["visible_neutrals"][0]["owner"] = "player_1"
    with pytest.raises(ValidationError):
        models.AiSafeSnapshot.model_validate(snap)
    for word in ("neutral", "yours", "enemy", "unknown"):
        snap["visible_neutrals"][0]["owner"] = word
        models.AiSafeSnapshot.model_validate(snap)


def test_a_settlement_in_a_zone_the_player_has_not_explored_is_refused():
    snap = fixture()
    snap["visible_neutrals"].append({"kind": "village", "zone": "east_lowlands", "owner": "neutral", "count": 1})
    assert "east_lowlands" not in snap["explored_zones"]
    with pytest.raises(ValidationError, match="not explored"):
        models.AiSafeSnapshot.model_validate(snap)


def test_an_unknown_zone_or_kind_is_refused():
    snap = fixture(); snap["visible_neutrals"][0]["zone"] = "atlantis"
    with pytest.raises(ValidationError):
        models.AiSafeSnapshot.model_validate(snap)
    snap = fixture(); snap["visible_neutrals"][0]["kind"] = "castle"
    with pytest.raises(ValidationError):
        models.AiSafeSnapshot.model_validate(snap)


def test_the_tool_lists_exactly_the_found_places_and_the_village_terms(store):
    session = store.create_session("m", 0, "t")
    snap = fixture()
    store.put_snapshot(session["session_id"], snap)
    _, out = run_tools(session["session_id"], [("get_known_locations", {}), ("get_known_locations", {"kind": "village"}), ("get_known_locations", {"kind": "trade_colony"})])
    everything, villages, colonies = [p for _, p in out]
    assert everything["locations"] == snap["visible_neutrals"]
    assert {n["kind"] for n in villages["locations"]} == {"village"} and {n["kind"] for n in colonies["locations"]} == {"trade_colony"}
    assert everything["village_terms"]["tribute"] == {"Currency": 60} and everything["village_terms"]["every_seconds"] == 10
    text = json.dumps(everything)
    assert '"x"' not in text and '"z"' not in text and "position" not in text and "coordinates" not in text


def test_the_tool_says_so_when_nothing_has_been_found(store):
    session = store.create_session("m", 0, "t")
    store.put_snapshot(session["session_id"], fixture("under_attack_north"))            # no neutrals found yet
    _, out = run_tools(session["session_id"], [("get_known_locations", {})])
    assert out[0][1]["locations"] == [] and "Only found places" in out[0][1]["note"]


def test_the_tool_has_no_argument_that_could_name_a_player_or_a_hidden_place(store):
    session = store.create_session("m", 0, "t")
    snap = fixture()
    store.put_snapshot(session["session_id"], snap)
    tools, out = run_tools(session["session_id"], [("get_known_locations", {}), ("get_known_locations", {"kind": "castle"})])
    assert out[1][0] is True                                                        # a made-up kind is an error
    schema = next(t for t in tools if t.name == "get_known_locations").input_schema
    assert set(schema["properties"]) == {"kind"}                                    # no zone, player, match or coordinate parameter exists
    _, again = run_tools(session["session_id"], [("get_known_locations", {"zone": "east_lowlands", "player_id": 1})])
    assert again[0][1]["locations"] == out[0][1]["locations"]                       # extra arguments are ignored, never honoured


def test_the_knowledge_base_explains_villages_and_colonies():
    from rag.retriever import KnowledgeIndex
    index = KnowledgeIndex.load()
    ids = {c["id"] for c in index.chunks}
    assert {"rule_neutrals_v1", "strategy_villages_v1"} <= ids
    hits = {r.source_id for r in index.search("how do I take a village tribute", top_k=3, faction="east")}
    assert hits & {"rule_neutrals_v1", "strategy_villages_v1"}
    text = next(c["text"] for c in index.chunks if c["id"] == "rule_neutrals_v1")
    assert "60 currency" in text and gamedata.load().map["village"]["tributeCost"][0]["amount"] == 60


def test_the_mock_commander_sends_a_unit_to_a_found_village_and_never_to_an_unfound_one(store):
    import asyncio
    from agent.agent_runner import AgentRunner
    from agent.llm.mock_provider import MockProvider
    session = store.create_session("m", 0, "t")
    store.put_snapshot(session["session_id"], fixture())
    res = asyncio.run(AgentRunner(provider=MockProvider(), store=store).run(session["session_id"], "Which village should I take? Give me a directive."))
    assert res.plan and res.plan["actions"][0]["action_type"] == "MOVE_GROUP"
    assert res.plan["actions"][0]["target_zone"] in {"west_junction", "south_central"}
    assert "east_lowlands" not in json.dumps(res.plan) + res.answer
