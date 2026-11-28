"""Phase 11: the mission trees - the data validator, the AI's view (only the player's own tree), the two plan actions (schema and pre-check), the tool,
the knowledge chunks, and that nothing of the opponent's missions can reach the model."""
import copy
import json
import shutil
import sys

import pytest
from pydantic import ValidationError

from common import config, gamedata, models, plan as plan_schema, rules
from rag.retriever import KnowledgeIndex
from .conftest import load_fixture
from .test_mcp_server import run_tools

GD = gamedata.load()
sys.path.insert(0, str(config.REPO_DIR / "tools"))
import validate_gamedata as vg  # noqa: E402


def fx(name="mid_game_tech"):
    return load_fixture(name)


def act(kind, **kw):
    return {"action_type": kind, "reason": "test", **kw}


def plan(*actions):
    return {"summary": "s", "confidence": 0.5, "evidence": [], "actions": list(actions)}


def check(snap, *actions):
    return rules.validate_actions(plan(*actions), snap)


def set_status(snap, **statuses):
    for e in snap["missions"]:
        if e["id"] in statuses:
            e["status"] = statuses[e["id"]]


# ---- the data validator -----------------------------------------------------------------------------------------------------------
@pytest.fixture()
def data(tmp_path):
    d = tmp_path / "GameData"
    shutil.copytree(config.GAME_DATA_DIR, d)
    return d


def edit(d, bloc, fn):
    p = d / "missions" / f"{bloc}.json"
    doc = json.loads(p.read_text())
    fn(doc, {m["id"]: m for m in doc["missions"]})
    p.write_text(json.dumps(doc))


def test_the_shipped_trees_are_valid_and_have_sixteen_to_twenty_missions_in_four_branches():
    assert vg.validate() == []
    for tree in GD.missions.values():
        assert 16 <= len(tree["missions"]) <= 20 and len(tree["tree"]["branches"]) == 4


@pytest.mark.parametrize("name,change,expected", [
    ("a requirement cycle", lambda doc, by: by["e_ind_2"].update(requires=["e_ind_5"]), "cycle"),
    ("an unknown requirement", lambda doc, by: by["e_ind_2"].update(requires=["e_nothing"]), "unknown mission"),
    ("a one-sided exclusion", lambda doc, by: by["e_ind_5"].update(exclusiveWith=["e_col_4", "e_trd_3"]), "does not exclude it back"),
    ("an unreachable mission", lambda doc, by: by["e_arm_5"].update(requires=["e_arm_4", "e_trd_4"]), "can never be completed"),
    ("an unknown reward resource", lambda doc, by: by["e_ind_1"]["reward"]["resources"].append({"id": "mithril", "amount": 5}), "unknown resource"),
    ("a reward technology of the other bloc", lambda doc, by: by["e_ind_4"]["reward"].update(unlock=["armored_doctrine"]), "other bloc"),
    ("an objective with no such target", lambda doc, by: by["e_ind_1"]["objective"].update(target="death_star"), "no valid target"),
    ("another bloc's building", lambda doc, by: by["e_ind_1"]["objective"].update(target="motor_pool"), "other bloc"),
    ("an unknown branch", lambda doc, by: by["e_ind_1"].update(branch="naval"), "unknown branch"),
    ("a mission that excludes what it requires", lambda doc, by: by["e_ind_2"].update(exclusiveWith=["e_ind_1"]), "excludes"),
])
def test_the_validator_refuses_a_broken_tree(data, name, change, expected):
    edit(data, "east", change)
    problems = vg.validate(data)
    assert any(expected in p for p in problems), (name, problems[:3])


def test_a_bloc_without_a_tree_and_a_tree_with_too_many_missions_are_refused(data):
    (data / "missions" / "west.json").unlink()
    assert any("has no mission tree" in p for p in vg.validate(data))
    shutil.copy(config.GAME_DATA_DIR / "missions" / "west.json", data / "missions" / "west.json")

    def grow(doc, by):
        for i in range(10):
            doc["missions"].append({**copy.deepcopy(doc["missions"][0]), "id": f"e_extra_{i}", "requires": [], "exclusiveWith": []})
    edit(data, "east", grow)
    assert any(p.startswith("missions/east.json missions:") or "network state holds 24" in p for p in vg.validate(data))      # the schema (at most 24) stops it first


# ---- the snapshot: only the player's own tree ---------------------------------------------------------------------------------------
def test_fixtures_with_own_missions_are_valid_snapshots():
    for name, bloc in (("mid_game_tech", "east"), ("west_mid_game", "west")):
        snap = models.AiSafeSnapshot.model_validate(fx(name))
        assert {e.id for e in snap.missions} == {m["id"] for m in GD.mission_tree(bloc)["missions"]}


def test_another_blocs_mission_or_an_invented_one_cannot_be_in_the_snapshot():
    snap = fx()
    snap["missions"][0]["id"] = "w_ecn_1"            # a Western mission in an Eastern player's snapshot
    with pytest.raises(ValidationError, match="own bloc"):
        models.AiSafeSnapshot.model_validate(snap)
    snap = fx(); snap["missions"][0]["id"] = "e_death_star"
    with pytest.raises(ValidationError):
        models.AiSafeSnapshot.model_validate(snap)
    snap = fx(); snap["missions"].append(dict(snap["missions"][0]))
    with pytest.raises(ValidationError, match="duplicate"):
        models.AiSafeSnapshot.model_validate(snap)


@pytest.mark.parametrize("extra", [{"enemy_progress": 3}, {"owner": "enemy"}, {"player_index": 1}])
def test_a_mission_entry_has_no_field_for_anybody_else(extra):
    snap = fx(); snap["missions"][0].update(extra)
    with pytest.raises(ValidationError):
        models.AiSafeSnapshot.model_validate(snap)


# ---- the plan actions -------------------------------------------------------------------------------------------------------------
def test_the_contract_lists_the_mission_actions_and_every_mission_id_of_the_data():
    d = plan_schema.schema()["$defs"]
    assert {"ACTIVATE_MISSION", "CLAIM_MISSION"} <= set(d) and d["mission_id"]["enum"] == GD.mission_ids
    assert plan_schema.validate_plan(plan(act("ACTIVATE_MISSION", mission_id="e_col_2"))) == []
    assert plan_schema.validate_plan(plan(act("CLAIM_MISSION", mission_id="e_arm_1"))) == []


@pytest.mark.parametrize("bad", [act("ACTIVATE_MISSION"), act("ACTIVATE_MISSION", mission_id="moon_base"), act("CLAIM_MISSION", mission_id="e_arm_1", count=2),
                                 act("ACTIVATE_MISSION", mission_id="e_col_2", resource="steel")])
def test_a_malformed_mission_action_is_refused_by_the_schema(bad):
    assert plan_schema.validate_plan(plan(bad))


# ---- the pre-check ------------------------------------------------------------------------------------------------------------------
def test_a_completed_mission_can_be_claimed_and_an_available_one_activated():
    snap = fx()
    assert check(snap, act("CLAIM_MISSION", mission_id="e_arm_1"))[0]["ok"]
    assert check(snap, act("ACTIVATE_MISSION", mission_id="e_col_2"))[0]["ok"]
    assert "not completed" in check(snap, act("CLAIM_MISSION", mission_id="e_ind_2"))[0]["reason"]          # active, not completed
    assert "already active" in check(snap, act("ACTIVATE_MISSION", mission_id="e_ind_2"))[0]["reason"]
    assert "locked" in check(snap, act("ACTIVATE_MISSION", mission_id="e_ind_3"))[0]["reason"]
    assert "already done" in check(snap, act("ACTIVATE_MISSION", mission_id="e_arm_1"))[0]["reason"]
    assert "taken already" in check(snap, act("CLAIM_MISSION", mission_id="e_ind_1"))[0]["reason"]


def test_a_mission_of_the_other_bloc_is_unknown_to_the_player():
    snap = fx()
    assert check(snap, act("ACTIVATE_MISSION", mission_id="w_ecn_1"))[0]["reason"] == "Unknown mission"
    wsnap = fx("west_mid_game")
    assert check(wsnap, act("CLAIM_MISSION", mission_id="e_arm_1"))[0]["reason"] == "Unknown mission"


def test_the_building_that_shows_the_tree_is_needed():
    snap = fx()
    snap["own_buildings"] = [b for b in snap["own_buildings"] if b["type"] != "party_committee"]
    r = check(snap, act("CLAIM_MISSION", mission_id="e_arm_1"))[0]
    assert not r["ok"] and "party_committee" in r["reason"]


def test_a_choice_closes_the_other_path_and_a_closed_mission_cannot_be_started():
    snap = fx("west_mid_game")
    r = check(snap, act("ACTIVATE_MISSION", mission_id="w_ecn_2b"))[0]
    assert not r["ok"] and "other path" in r["reason"]
    both = check(snap, act("ACTIVATE_MISSION", mission_id="w_tec_2a"), act("ACTIVATE_MISSION", mission_id="w_tec_2b"))
    assert both[0]["ok"] and not both[1]["ok"] and "other path" in both[1]["reason"]


def test_only_max_active_missions_run_at_once_and_a_claim_opens_the_next_one_inside_the_same_plan():
    snap = fx()
    set_status(snap, e_ind_1="active", e_col_2="active", e_trd_1="active")        # three active (East allows 3), plus e_ind_2 already active
    r = check(snap, act("ACTIVATE_MISSION", mission_id="e_col_1"))[0]
    assert "already done" in r["reason"] or "At most" in r["reason"]
    snap = fx()
    set_status(snap, e_ind_2="available")
    two = check(snap, act("ACTIVATE_MISSION", mission_id="e_ind_2"), act("ACTIVATE_MISSION", mission_id="e_col_2"), act("ACTIVATE_MISSION", mission_id="e_trd_1"),
                act("CLAIM_MISSION", mission_id="e_arm_1"), act("ACTIVATE_MISSION", mission_id="e_arm_2"))
    assert [c["ok"] for c in two] == [True, True, True, True, False]               # the fourth activation would be the fourth active mission
    assert "At most 3" in two[4]["reason"]
    s2 = fx(); set_status(s2, e_ind_2="available")
    chain = check(s2, act("CLAIM_MISSION", mission_id="e_arm_1"), act("ACTIVATE_MISSION", mission_id="e_arm_2"))
    assert chain[0]["ok"] and chain[1]["ok"], chain


def test_the_precheck_never_changes_the_snapshot():
    snap = fx(); before = copy.deepcopy(snap)
    check(snap, act("CLAIM_MISSION", mission_id="e_arm_1"), act("ACTIVATE_MISSION", mission_id="e_arm_2"))
    assert snap == before


# ---- the tool ------------------------------------------------------------------------------------------------------------------------
@pytest.fixture()
def east_session(store):
    s = store.create_session("eval-match-03", 0, "tester")
    store.put_snapshot(s["session_id"], fx())
    return s


def test_the_mission_tool_reports_only_the_own_tree_and_takes_no_argument(east_session):
    tools, out = run_tools(east_session["session_id"], [("get_mission_status", {})])
    assert not next(t for t in tools if t.name == "get_mission_status").input_schema.get("properties")
    (err, res), = out
    assert not err and res["tree"] == "Five-Year Plans" and res["max_active"] == 3 and res["centre_ready"]
    assert [a["id"] for a in res["active"]] == ["e_ind_2"] and res["active"][0]["progress"] == 800 and res["active"][0]["time_left_s"] == 380
    assert [c["id"] for c in res["claimable"]] == ["e_arm_1"]
    assert {a["id"] for a in res["available"]} == {"e_col_2", "e_trd_1"} and res["slots_free"] == 2 and res["done"] == 2
    text = json.dumps(res)
    for hidden in ("w_ecn", "Merchant Fleet", "Protectorate", "Initiatives and Doctrines", "Stock Exchange (free market)"):
        assert hidden not in text


def test_the_west_tool_shows_the_exclusions_of_its_choices(store):
    s = store.create_session("eval-match-04", 0, "tester")
    store.put_snapshot(s["session_id"], fx("west_mid_game"))
    _, out = run_tools(s["session_id"], [("get_mission_status", {})])
    (_, res), = out
    assert res["tree"] == "Initiatives and Doctrines" and res["max_active"] == 4
    two_a = next(a for a in res["available"] if a["id"] == "w_tec_2a")
    assert two_a["closes"] == ["Doctrine of Infantry"] and two_a.get("time_limit_s") is None
    assert not any(a["id"].startswith("e_") for a in res["available"] + res["active"])


def test_a_mission_plan_goes_through_the_proposal_tool_and_an_illegal_one_is_marked_not_legal(east_session):
    good = plan(act("CLAIM_MISSION", mission_id="e_arm_1"), act("ACTIVATE_MISSION", mission_id="e_col_2"))
    other = plan(act("ACTIVATE_MISSION", mission_id="w_ecn_1"))
    _, out = run_tools(east_session["session_id"], [("submit_action_plan", {"message": "m", "plan": good}), ("submit_action_plan", {"message": "m", "plan": other})])
    (_, ok), (_, bad) = out
    assert ok["accepted"] and [x["ok"] for x in ok["legal_now"]] == [True, True]
    assert not bad["accepted"] and "Unknown mission" in json.dumps(bad)


# ---- knowledge --------------------------------------------------------------------------------------------------------------------------
def test_the_index_has_a_chunk_per_mission_written_from_the_data_and_kept_to_its_bloc(tmp_path):
    from rag.build_index import build_index
    build_index(out_path=tmp_path / "idx.json")
    index = KnowledgeIndex.load(tmp_path / "idx.json")
    ids = {c["id"] for c in index.chunks}
    assert {f"mission_{i}_v1" for i in GD.mission_ids} <= ids and {"mission_tree_east_v1", "mission_tree_west_v1", "rule_missions_v1", "strategy_missions_v1"} <= ids
    chunk = next(c for c in index.chunks if c["id"] == "mission_e_ind_1_v1")
    assert "Build 3 x Kommunalka" in chunk["text"] and "Time limit 480 seconds" in chunk["text"] and chunk["faction"] == "east"
    for faction, other in (("east", "w_"), ("west", "e_")):
        found = index.search("which mission doctrine plan initiative reward choose branch", top_k=5, faction=faction)
        assert not any(r.source_id.startswith(f"mission_{other}") for r in found), "the other bloc's missions must not be retrievable"
        names = index.search("Merchant Fleet Protectorate Export Plan Collectivise", top_k=5, faction=faction)
        assert not any(r.source_id.startswith(f"mission_{other}") for r in names)
