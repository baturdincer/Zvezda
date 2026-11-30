"""Six resources: the economy report for the AI, the generated design document, the contract and the validator rules of phase 7."""
import json
import sys

import pytest

from agent import build_contract
from common import config, economy, gamedata, models, plan as plan_schema
from rag.build_index import build_index
from rag.retriever import KnowledgeIndex

from . import datakit
from .conftest import load_fixture

sys.path.insert(0, str(config.REPO_DIR / "tools"))
import economy_report  # noqa: E402
import validate_gamedata  # noqa: E402


# ---- the data ----------------------------------------------------------------------------------------------------
def test_six_resources_with_three_kinds_of_source():
    gd = gamedata.load()
    assert gd.resource_ids == ("steel", "coal", "oil", "grain", "rare_metals", "currency")
    assert [gd.collect_of(r) for r in gd.resource_ids] == ["gather", "gather", "gather", "produce", "gather", "trade_only"]
    assert gd.workable_resource_ids == ("steel", "coal", "oil", "grain", "rare_metals")
    assert [b["id"] for b in gd.producers_of("grain")] == ["kolkhoz", "farm"] and [b["id"] for b in gd.producers_of("currency")] == ["party_committee", "stock_exchange", "trade_station"]
    assert [b["id"] for b in gd.producers_of("grain", "east")] == ["kolkhoz"] and [b["id"] for b in gd.producers_of("grain", "west")] == ["farm"]
    assert gd.producers_of("steel") == []


def test_the_contract_lets_workers_work_on_everything_but_the_currency():
    enum = plan_schema.schema()["$defs"]["ASSIGN_WORKERS"]["properties"]["resource"]["enum"]
    assert enum == ["steel", "coal", "oil", "grain", "rare_metals"]
    plan = {"summary": "s", "confidence": 0.5, "actions": [{"action_type": "ASSIGN_WORKERS", "resource": "currency", "count": 2, "reason": "r"}]}
    assert plan_schema.validate_plan(plan)                                   # refused by the schema, before any rule runs
    plan["actions"][0]["resource"] = "grain"
    assert plan_schema.validate_plan(plan) == []


def test_new_buildings_can_be_proposed_and_their_models_exist():
    gd = gamedata.load()
    assert {"farm", "trade_station", "stock_exchange", "kolkhoz", "railway_depot", "party_committee"} <= set(plan_schema.schema()["$defs"]["building_type"]["enum"])
    models_dir = config.REPO_DIR / "UnityRTS" / "Assets" / "Resources" / "Models"
    for name in [b for b in gd.buildings] + ["deposit_rare_metals"]:
        assert (models_dir / f"{name}.bytes").exists(), name
        if name in gd.buildings:
            owner = gd.buildings[name]["faction"]
            assert (models_dir / f"{name}_{owner}.bytes").exists(), f"{name}_{owner}"      # the model of the bloc that builds it


# ---- validator rules ------------------------------------------------------------------------------------------------
@pytest.fixture()
def data(tmp_path):
    return datakit.copy_data(tmp_path / "data")


def problems(d, name, mutate):
    doc = datakit.read(d, name); mutate(doc); datakit.write(d, name, doc)
    out = validate_gamedata.validate(d)
    datakit.write(d, name, datakit.read(datakit.REAL, name))
    return out


def building(doc, bid):
    return next(b for b in doc["buildings"] if b["id"] == bid)


def test_the_real_data_passes_the_economy_checks(data):
    assert validate_gamedata.validate(data) == []


def test_a_cost_may_not_ask_for_five_resources(data):
    def greedy(d):
        next(u for u in d["units"] if u["id"] == "t34")["cost"] = [{"id": r, "amount": 5} for r in ("steel", "coal", "oil", "grain", "rare_metals")]
    assert any("5 different resources" in p for p in problems(data, "units", greedy))


def test_every_resource_must_be_spent_somewhere(data):
    for name, key in (("units", "units"), ("buildings", "buildings")):
        doc = datakit.read(data, name)
        for rec in doc[key]:
            rec["cost"] = [c for c in rec["cost"] if c["id"] != "currency"]
        datakit.write(data, name, doc)

    def drop_currency(d):
        for t in d["technologies"]:
            t["cost"] = [c for c in t["cost"] if c["id"] != "currency"]
    assert any("'currency' appears in no cost" in p for p in problems(data, "technologies", drop_currency))


def test_production_rules(data):
    assert any("produces '" in p and "gathered" in p for p in problems(data, "buildings", lambda d: building(d, "farm")["produces"].append(
        {"resource": "steel", "perSecond": 1, "perWorker": 0, "maxWorkers": 0})))
    assert any("trade_only" in p and "perWorker and maxWorkers must be 0" in p for p in problems(data, "buildings", lambda d: building(d, "party_committee")["produces"][0].update(perWorker=0.5, maxWorkers=2)))
    assert any("produces unknown resource" in p for p in problems(data, "buildings", lambda d: building(d, "farm")["produces"].append(
        {"resource": "unobtainium", "perSecond": 1, "perWorker": 0, "maxWorkers": 0})))
    assert any("production of 'grain' is zero" in p for p in problems(data, "buildings", lambda d: building(d, "farm")["produces"][0].update(perSecond=0, perWorker=0)))
    assert any("no buildable building produces it" in p for p in problems(data, "buildings", lambda d: [building(d, b).update(buildable=False) for b in ("farm", "kolkhoz")]))


def test_deposits_only_for_gathered_resources_and_placed_symmetrically(data):
    assert any("a deposit of 'grain' makes no sense" in p for p in problems(data, "map", lambda d: d["resourcePlan"].append(
        {"type": "grain", "home": [{"count": 1, "minDist": 10, "maxDist": 20, "amount": 100}]})))


def test_a_bot_may_not_send_workers_to_the_currency(data):
    path = data / "bots" / "east_normal.json"
    doc = json.loads(path.read_text()); doc["workerTargets"].append({"resource": "currency", "workers": 1}); path.write_text(json.dumps(doc))
    assert any("trade_only resource 'currency'" in p for p in validate_gamedata.validate(data))


# ---- the generated design document ---------------------------------------------------------------------------------------
def test_the_economy_document_is_current():
    assert economy_report.OUT.read_text(encoding="utf-8") == economy_report.render(), "run python tools/economy_report.py"


def test_the_reference_game_covers_every_resource_without_a_giant_surplus():
    gd = gamedata.load()
    for bloc in economy_report.BLOCS:
        for r in gd.resource_ids:
            made, used = economy_report.cumulative(gd, r, bloc) + gd.starting_resources[r], economy_report.spend(gd, r, bloc)
            assert 1.0 <= made / used <= 5.0, f"{bloc} {r}: available {made:.0f} vs spent {used}"


def test_a_depot_is_worth_the_trip_in_the_reference_numbers():
    gd = gamedata.load()
    near = economy.gather_per_minute(gd.map["gatherAmount"], gd.map["gatherTime"], 6, 3.5)
    far = economy.gather_per_minute(gd.map["gatherAmount"], gd.map["gatherTime"], 55, 3.5)
    assert near > 4 * far


# ---- the AI's view of the economy -------------------------------------------------------------------------------------------
def with_stock(snapshot, **stock):
    s = json.loads(json.dumps(snapshot))
    s["resources"] = [{"id": e["id"], "amount": stock.get(e["id"], e["amount"])} for e in s["resources"]]
    return s


def test_income_is_reported_per_resource_and_defaults_to_zero():
    snap = load_fixture("under_attack_north")
    inc = economy.income(snap)
    assert set(inc) == set(gamedata.load().resource_ids) and inc["grain"] == 120 and inc["rare_metals"] == 0
    del snap["income_per_min"]
    assert set(economy.income(snap).values()) == {0}


def test_the_snapshot_model_checks_the_income_list():
    snap = load_fixture("under_attack_north")
    models.AiSafeSnapshot.model_validate(snap)
    snap["income_per_min"].append({"id": "steel", "amount": 5})
    with pytest.raises(ValueError):
        models.AiSafeSnapshot.model_validate(snap)                      # a resource twice
    snap = load_fixture("under_attack_north"); snap["income_per_min"] = [{"id": "unobtainium", "amount": 5}]
    with pytest.raises(ValueError):
        models.AiSafeSnapshot.model_validate(snap)


def test_the_bottleneck_names_the_resource_that_blocks_most_purchases():
    snap = with_stock(load_fixture("under_attack_north"), grain=0)
    b = economy.bottleneck(snap)
    assert b["resource"] == "grain" and b["stock"] == 0 and b["income_per_min"] == 120
    assert "red_guard" in b["blocks"] and len(b["blocks"]) == 5            # the five that block it, alphabetically (the list is cut at five)
    assert "no Kolkhoz" in b["advice"]                           # this player has no farm: the advice says to build one
    # with steel and coal also gone, whichever blocks the most purchases is named, and it is one of the empty ones
    assert economy.bottleneck(with_stock(load_fixture("under_attack_north"), grain=0, steel=0, coal=0))["resource"] in ("steel", "coal", "grain")


def test_no_bottleneck_when_everything_available_is_affordable():
    rich = with_stock(load_fixture("mid_game_tech"), steel=9999, coal=9999, oil=9999, grain=9999, rare_metals=9999, currency=9999)
    assert economy.bottleneck(rich) is None


def test_the_advice_follows_the_kind_of_resource():
    snap = with_stock(load_fixture("under_attack_north"), grain=0)
    farm_advice = economy._advice("grain", snap, 0)
    assert "no Kolkhoz" in farm_advice
    snap["own_buildings"].append({"type": "kolkhoz", "zone": "southwest_complex", "hp_pct": 100, "under_construction": False, "queue": [], "researching": ""})
    assert "put more workers on it" in economy._advice("grain", snap, 0)             # with a farm standing the advice is to staff it
    snap["visible_resources"] = [d for d in snap["visible_resources"] if d["type"] != "rare_metals"]
    assert "No Rare Metals deposit is known" in economy._advice("rare_metals", snap, 0)
    cash = economy._advice("currency", snap, 0)
    assert "cannot be gathered" in cash and "Party Committee" in cash and "Tax Office" not in cash


def test_the_knowledge_index_explains_the_new_resources_and_buildings(tmp_path):
    build_index(out_path=tmp_path / "idx.json")
    index = KnowledgeIndex.load(tmp_path / "idx.json")
    ids = {c["id"] for c in index.chunks}
    assert {f"resource_{r}_v1" for r in gamedata.load().resource_ids} <= ids and "rule_economy_v1" in ids
    grain = {r.source_id for r in index.search("where does grain come from", top_k=3)}
    assert grain & {"resource_grain_v1", "building_farm_v1", "rule_economy_v1", "rule_resources_v1"}
    farm = next(c for c in index.chunks if c["id"] == "building_farm_v1")["text"]
    assert "Produces Grain: 0.4 per second by itself, plus 1.2 per second for each worker assigned to it (up to 3)" in farm
    kolkhoz = next(c for c in index.chunks if c["id"] == "building_kolkhoz_v1")["text"]
    assert "Produces Grain: 0.4 per second by itself, plus 0.8 per second for each worker assigned to it (up to 5)" in kolkhoz
    depot = {r.source_id for r in index.search("how do I shorten the walk of my workers", top_k=3, faction="east")}
    assert depot & {"building_railway_depot_v1", "rule_economy_v1", "strategy_east_economy_v1"}
    currency = {r.source_id for r in index.search("how do I earn currency", top_k=8, faction="west")}
    assert currency & {"building_stock_exchange_v1", "building_trade_station_v1", "resource_currency_v1", "rule_market_v1", "strategy_trade_v1"}   # trade is an answer too


def test_every_short_resource_is_listed_not_only_the_worst():
    snap = with_stock(load_fixture("under_attack_north"), grain=0, steel=0)
    found = economy.shortages(snap)
    assert [f["resource"] for f in found][:2] and {f["resource"] for f in found} >= {"grain", "steel"}
    assert economy.bottleneck(snap) == found[0]
    grain = next(f for f in found if f["resource"] == "grain")
    assert grain["stock"] == 0 and grain["income_per_min"] == 120 and "kolkhoz" in grain["advice"].lower()
    assert all(set(f) == {"resource", "stock", "income_per_min", "blocks", "advice"} for f in found)


def test_the_resource_report_tells_about_the_resource_the_player_asked_about(store):
    from .test_mcp_server import run_tools
    session = store.create_session("m", 0, "t")
    store.put_snapshot(session["session_id"], with_stock(load_fixture("under_attack_north"), grain=0, steel=0))
    _, out = run_tools(session["session_id"], [("get_player_resources", {})])
    report = out[0][1]
    assert report["bottleneck"]["resource"] in ("steel", "grain") and any(s["resource"] in ("steel", "grain") for s in report["also_short"])
    assert {report["bottleneck"]["resource"]} | {s["resource"] for s in report["also_short"]} >= {"grain", "steel"}
    assert report["income_per_min"]["grain"] == 120


def test_the_prompt_tells_the_model_to_answer_about_the_resource_asked():
    from agent.prompts import SYSTEM_PROMPT
    assert "asks about one resource" in SYSTEM_PROMPT and "income_per_min" in SYSTEM_PROMPT


def test_a_plan_where_nothing_can_be_done_for_a_structural_reason_is_sent_back_for_repair(store):
    from .test_mcp_server import run_tools
    session = store.create_session("m", 0, "t")
    store.put_snapshot(session["session_id"], load_fixture("under_attack_north"))              # no farm in this base
    grain_only = {"summary": "s", "confidence": 0.5, "actions": [{"action_type": "ASSIGN_WORKERS", "resource": "grain", "count": 4, "reason": "r"}]}
    fixed = {"summary": "s", "confidence": 0.5, "actions": [{"action_type": "BUILD", "building_type": "kolkhoz", "reason": "r"},
                                                          {"action_type": "ASSIGN_WORKERS", "resource": "grain", "count": 4, "reason": "r"}]}
    locked = {"summary": "s", "confidence": 0.5, "actions": [{"action_type": "TRAIN_UNIT", "unit_type": "t34", "count": 1, "reason": "r"}]}        # needs a technology
    broke = {"summary": "s", "confidence": 0.5, "actions": [{"action_type": "TRAIN_UNIT", "unit_type": "red_guard", "count": 20, "reason": "r"}]}   # too expensive
    _, out = run_tools(session["session_id"], [("submit_action_plan", {"plan": grain_only, "message": "m"}),
                                               ("submit_action_plan", {"plan": fixed, "message": "m"}),
                                               ("submit_action_plan", {"plan": locked, "message": "m"}),
                                               ("submit_action_plan", {"plan": broke, "message": "m"})], request_id="req-repair")
    rejected, repaired, still_locked, unaffordable = (p for _, p in out)
    assert rejected["accepted"] is False and "build a Kolkhoz first" in rejected["not_legal_now"][0]["why_not"] and "Fix the plan" in rejected["hint"]
    assert repaired["accepted"] is True                                                         # building the farm makes the plan worth sending
    assert [c["ok"] for c in repaired["legal_now"]] == [True, True]                             # since phase 14 the second step is legal: it waits for the Kolkhoz
    assert repaired["legal_now"][1]["waits_for"] == "kolkhoz"
    assert still_locked["accepted"] is False and "Required technology missing" in still_locked["not_legal_now"][0]["why_not"]
    assert unaffordable["accepted"] is True                                                     # merely too expensive: a fair proposal, the player can save up
