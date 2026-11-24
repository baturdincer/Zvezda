"""Phase 10: trade in the AI's view and plans - the snapshot sections, the TRADE and START_ROUTE actions (schema and pre-check), the two read tools,
the Python mirror of the C# market, and the golden numbers both sides must agree on."""
import copy
import json
import subprocess
import sys

import pytest
from pydantic import ValidationError

from common import gamedata, models, plan as plan_schema, rules, trade as tm
from .conftest import AI_DIR, load_fixture
from .test_mcp_server import run_tools

GD = gamedata.load()


def fx(name="mid_game_tech"):
    return load_fixture(name)


def act(kind, **kw):
    return {"action_type": kind, "reason": "test", **kw}


def plan(*actions):
    return {"summary": "s", "confidence": 0.5, "evidence": [], "actions": list(actions)}


# ---- the snapshot ---------------------------------------------------------------------------------------------------------
def test_fixtures_with_a_market_a_found_colony_and_a_caravan_are_valid_snapshots():
    for name in ("mid_game_tech", "west_mid_game"):
        snap = models.AiSafeSnapshot.model_validate(fx(name))
        assert snap.market and snap.trade_colonies and snap.caravans
    assert models.AiSafeSnapshot.model_validate(fx("mid_game_tech")).market.mode == "planned"
    assert models.AiSafeSnapshot.model_validate(fx("west_mid_game")).market.mode == "floating"


def test_a_colony_in_a_zone_the_player_has_not_explored_is_refused():
    snap = fx()
    snap["trade_colonies"][0]["zone"] = "north_depot"
    assert "north_depot" not in snap["explored_zones"]
    with pytest.raises(ValidationError, match="not explored"):
        models.AiSafeSnapshot.model_validate(snap)


@pytest.mark.parametrize("path,extra", [("trade_colonies", {"x": 1.0}), ("trade_colonies", {"player_index": 1}), ("caravans", {"x": 3.0}),
                                        ("caravans", {"owner": "enemy"})])
def test_colonies_and_caravans_carry_no_position_and_no_identity(path, extra):
    snap = fx()
    snap[path][0].update(extra)
    with pytest.raises(ValidationError):
        models.AiSafeSnapshot.model_validate(snap)


def test_the_market_cannot_name_the_currency_a_made_up_good_or_an_enemy_price():
    snap = fx(); snap["market"]["rows"][0]["resource"] = "currency"
    with pytest.raises(ValidationError):
        models.AiSafeSnapshot.model_validate(snap)
    snap = fx(); snap["market"]["rows"][0]["enemy_price"] = 3
    with pytest.raises(ValidationError):
        models.AiSafeSnapshot.model_validate(snap)
    snap = fx(); snap["trade_colonies"][0]["kind"] = "death_star"
    with pytest.raises(ValidationError):
        models.AiSafeSnapshot.model_validate(snap)


def test_a_snapshot_without_trade_sections_is_still_valid():
    snap = fx()
    for k in ("market", "trade_colonies", "caravans"):
        snap.pop(k)
    models.AiSafeSnapshot.model_validate(snap)


# ---- the plan schema --------------------------------------------------------------------------------------------------------
def test_the_contract_lists_the_trade_actions_and_the_goods():
    d = plan_schema.schema()["$defs"]
    assert {"TRADE", "START_ROUTE"} <= set(d) and d["tradable"]["enum"] == GD.tradable_ids
    assert "currency" not in d["tradable"]["enum"]
    assert plan_schema.validate_plan(plan(act("TRADE", resource="coal", direction="sell", count=3))) == []
    assert plan_schema.validate_plan(plan(act("START_ROUTE", resource="steel", target_zone="west_mine", count=2))) == []


@pytest.mark.parametrize("bad", [
    act("TRADE", resource="currency", direction="sell", count=1),
    act("TRADE", resource="coal", direction="swap", count=1),
    act("TRADE", resource="coal", direction="sell", count=0),
    act("TRADE", resource="coal", direction="sell", count=21),
    act("TRADE", resource="coal", count=2),
    act("TRADE", resource="coal", direction="buy", count=2, target_zone="west_mine"),
    act("START_ROUTE", resource="steel", count=2),
    act("START_ROUTE", resource="steel", target_zone="moon_base", count=2),
    act("START_ROUTE", resource="steel", target_zone="west_mine", count=2, direction="sell"),
])
def test_a_malformed_trade_action_is_refused_by_the_schema(bad):
    assert plan_schema.validate_plan(plan(bad))


# ---- the advisory pre-check ----------------------------------------------------------------------------------------------
def check(snap, *actions):
    return rules.validate_actions(plan(*actions), snap)


def test_a_sale_the_player_can_make_is_legal_and_one_without_the_goods_is_not():
    snap = fx()
    assert check(snap, act("TRADE", resource="coal", direction="sell", count=3))[0]["ok"]
    r = check(snap, act("TRADE", resource="coal", direction="sell", count=20))[0]          # 400 coal, 410 in stock, but the quota allows 8 lots
    assert not r["ok"] and "quota" in r["reason"]
    snap["resources"] = [{**e, "amount": 5 if e["id"] == "oil" else e["amount"]} for e in snap["resources"]]
    r = check(snap, act("TRADE", resource="oil", direction="sell", count=1))[0]
    assert not r["ok"] and r["reason"].startswith("Insufficient resources")


def test_a_purchase_needs_the_currency_and_a_planned_market_stops_at_its_quota():
    snap = fx()
    snap["resources"] = [{**e, "amount": 3 if e["id"] == "currency" else e["amount"]} for e in snap["resources"]]
    assert check(snap, act("TRADE", resource="steel", direction="buy", count=2))[0]["reason"].startswith("Insufficient resources")
    snap = fx()
    steel = next(r for r in snap["market"]["rows"] if r["resource"] == "steel")
    assert steel["quota_left"] == 3
    assert not check(snap, act("TRADE", resource="steel", direction="sell", count=4))[0]["ok"]


def test_costs_in_one_plan_add_up():
    snap = fx()
    cash = next(e["amount"] for e in snap["resources"] if e["id"] == "currency")
    res = check(snap, act("TRADE", resource="coal", direction="buy", count=8), act("TRADE", resource="oil", direction="buy", count=8))
    assert res[0]["ok"] and not res[1]["ok"], f"the second purchase finds the money spent (cash {cash})"
    assert rules.plan_cost(plan(act("TRADE", resource="coal", direction="buy", count=2)), snap)["total"]["currency"] > 0


def test_there_is_no_trading_without_the_market_building():
    snap = fx()
    snap["market"]["building_ready"] = False
    r = check(snap, act("TRADE", resource="coal", direction="sell", count=1))[0]
    assert not r["ok"] and "railway_depot" in r["reason"]


def test_a_route_needs_an_idle_caravan_a_found_colony_that_buys_the_good_and_the_goods():
    snap = fx()
    ok = check(snap, act("START_ROUTE", resource="steel", target_zone="west_mine", count=2))[0]
    assert ok["ok"], ok
    assert "colony" in check(snap, act("START_ROUTE", resource="steel", target_zone="south_rail", count=2))[0]["reason"]
    assert "does not buy" in check(snap, act("START_ROUTE", resource="rare_metals", target_zone="west_mine", count=2))[0]["reason"]
    assert "at most" in check(snap, act("START_ROUTE", resource="steel", target_zone="west_mine", count=5))[0]["reason"]      # 100 units > a truck's 80
    snap["caravans"][0]["state"] = "outbound"
    assert "idle" in check(snap, act("START_ROUTE", resource="steel", target_zone="west_mine", count=2))[0]["reason"]


def test_two_routes_in_one_plan_need_two_caravans_and_the_snapshot_is_left_alone():
    snap = fx()
    before = copy.deepcopy(snap)
    two = check(snap, act("START_ROUTE", resource="steel", target_zone="west_mine", count=2), act("START_ROUTE", resource="coal", target_zone="west_mine", count=2))
    assert two[0]["ok"] and not two[1]["ok"] and "idle" in two[1]["reason"]
    assert snap == before
    assert check(snap, act("START_ROUTE", resource="steel", target_zone="west_mine", count=2))[0]["ok"]      # the same check again still passes


def test_the_precheck_never_allows_what_the_host_rules_would_refuse_for_a_far_or_close_colony():
    snap = fx()
    snap["trade_colonies"][0]["distance"] = 5
    assert check(snap, act("START_ROUTE", resource="steel", target_zone="west_mine", count=2))[0]["ok"]      # no minimum: a depot beside a colony may trade with it
    snap["trade_colonies"][0]["distance"] = 400
    assert "too far" in check(snap, act("START_ROUTE", resource="steel", target_zone="west_mine", count=2))[0]["reason"]


# ---- the tools ------------------------------------------------------------------------------------------------------------
@pytest.fixture()
def mid(store):
    session = store.create_session("eval-match-02", 0, "tester")
    store.put_snapshot(session["session_id"], fx())
    return session


def test_the_market_tool_reports_public_prices_the_quota_and_the_building(mid):
    _, out = run_tools(mid["session_id"], [("get_market_prices", {})])
    (err, res), = out
    assert not err and res["mode"] == "planned" and res["building_ready"] and res["lot_size"] == 20
    steel = next(p for p in res["prices"] if p["resource"] == "steel")
    assert steel["buy"] > steel["sell"] and steel["quota_lots_left"] == 3
    assert "enemy" not in json.dumps(res).lower() or "enemy" in res["how"].lower()


def test_the_routes_tool_lists_found_colonies_and_own_caravans_only(mid):
    _, out = run_tools(mid["session_id"], [("get_trade_routes", {})])
    (err, res), = out
    assert not err and [c["zone"] for c in res["colonies"]] == ["west_mine"] and res["idle_caravans"] == 1 and res["caravan_capacity_units"] == 80
    text = json.dumps(res)
    for hidden in ("north_depot", "east_lowlands", "7731", "enemy_resources"):
        assert hidden not in text
    assert res["colonies"][0]["kind_name"] == "Harbour colony"


def test_the_trade_tools_take_no_arguments_at_all(mid):
    tools, _ = run_tools(mid["session_id"], [])
    for t in tools:
        if t.name in ("get_market_prices", "get_trade_routes"):
            assert not t.input_schema.get("properties")


def test_a_trade_plan_goes_through_the_proposal_tool_and_a_bad_one_is_sent_back(mid, store):
    good = plan(act("TRADE", resource="coal", direction="sell", count=3))
    bad = plan(act("TRADE", resource="coal", direction="exchange", count=3))
    _, out = run_tools(mid["session_id"], [("submit_action_plan", {"message": "m", "plan": good}), ("submit_action_plan", {"message": "m", "plan": bad})])
    (_, ok), (_, nope) = out
    assert ok["accepted"] and ok["legal_now"][0]["ok"] and ok["cost"]["total"]["coal"] == 60
    assert not nope["accepted"] and nope["schema_errors"]


# ---- the mirror and the golden numbers --------------------------------------------------------------------------------------
def test_buying_and_selling_back_never_gains_on_either_market():
    for m in GD.trade["markets"]:
        for res in GD.trade["resources"]:
            for lots in (1, 5, 20):
                buy = tm.quote(m, res, 1.0, True, lots, GD.trade["lotSize"])
                sell_after = tm.quote(m, res, min(res["maxMul"], 1.0 + m["impact"] * lots), False, lots, GD.trade["lotSize"])
                assert sell_after <= buy


def test_a_fresh_colony_pays_more_than_home_and_a_full_one_less():
    t = GD.trade
    kind = GD.colony_kind("harbor")
    res = next(r for r in t["resources"] if r["id"] == "steel")
    demand = next(d for d in kind["demand"] if d["resource"] == "steel")
    home = tm.quote(GD.market_of("east"), res, 1.0, False, 4, t["lotSize"])
    fresh = tm.route_revenue(kind, res, demand["mul"], 80, kind["stockCap"], 90, t["route"])
    full = tm.route_revenue(kind, res, demand["mul"], 80, 0, 90, t["route"])
    assert fresh > home > full * 0.5 and full < home


def test_the_golden_trade_numbers_are_up_to_date():
    sys.path.insert(0, str(AI_DIR / "tests" / "golden"))
    import make_trade_snapshot as g
    committed = json.loads((AI_DIR / "tests" / "golden" / "trade_snapshot.json").read_text())
    assert committed == json.loads(json.dumps(g.build())), "trade data changed on purpose? python tests/golden/make_trade_snapshot.py and re-run the C# tests"
