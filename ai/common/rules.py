"""Advisory gameplay pre-check of an ActionPlan against a visibility-filtered snapshot.

This mirrors `GameActionValidator.cs` in Unity. It is NOT the authority: Unity re-validates against
the live state after the player approves, and the Fusion host validates every resulting command
again. The Python copy exists so that (a) the approval panel can show likely problems immediately
and (b) the offline evaluation can compute the invalid-action rate without running Unity.
"""
from __future__ import annotations

import math

from . import gamedata, phase as phase_rules, trade as trade_math
from .snapshot import stock


def _completed(snapshot: dict, building: str) -> bool:
    return any(b["type"] == building and not b.get("under_construction") for b in snapshot["own_buildings"])


def _currency(gd) -> str:
    return next(r["id"] for r in gd.resources if r["collect"] == "trade_only")


def _afford(budget: dict, cost: dict) -> dict:
    return {r: cost[r] - budget[r] for r in cost if cost[r] > budget[r]}


def plan_cost(plan: dict, snapshot: dict) -> dict:
    """Total cost of the purchases in a plan (units, buildings, research) against the stockpile in the snapshot."""
    gd = gamedata.load()
    res = gd.resource_ids
    total = {r: 0 for r in res}
    for a in plan.get("actions", []):
        kind = a.get("action_type")
        if kind == "TRAIN_UNIT" and a.get("unit_type") in gd.units:
            cost, n = gd.units[a["unit_type"]]["cost"], int(a.get("count", 1))
        elif kind == "BUILD" and a.get("building_type") in gd.buildings:
            cost, n = gd.buildings[a["building_type"]]["cost"], 1
        elif kind == "RESEARCH" and a.get("tech_id") in gd.technologies:
            cost, n = gd.technologies[a["tech_id"]]["cost"], 1
        elif kind == "TRADE" and a.get("resource") in gd.tradable_ids and a.get("direction") in ("buy", "sell"):
            # a purchase costs currency (priced at the market now); a sale costs the goods
            market = (snapshot.get("market") or {})
            row = next((x for x in market.get("rows", []) if x["resource"] == a["resource"]), None)
            lots = int(a.get("count", 1)) * int(gd.trade["lotSize"])
            if a["direction"] == "buy" and row is not None:
                cost, n = {r: 0 for r in res}, 1
                cost[_currency(gd)] = math.ceil(row["buy_price"] * lots)
            elif a["direction"] == "sell":
                cost, n = {r: 0 for r in res}, 1
                cost[a["resource"]] = lots
            else:
                continue
        elif kind == "START_ROUTE" and a.get("resource") in gd.tradable_ids:
            cost, n = {r: 0 for r in res}, 1
            cost[a["resource"]] = int(a.get("count", 1)) * int(gd.trade["lotSize"])      # the cargo leaves the stockpile with the caravan
        else:
            continue
        for r in res:
            total[r] += cost[r] * n
    have = stock(snapshot)
    shortage = {r: total[r] - have[r] for r in res if total[r] > have[r]}
    out = {"total": {r: v for r, v in total.items() if v}, "affordable": not shortage}
    if shortage:
        out["shortage"] = shortage
    return out


def roster_text(snapshot: dict) -> str:
    """The buildings and units of the snapshot's bloc, as ids a plan may use (for the hint that sends a plan back)."""
    gd = gamedata.load()
    faction = snapshot.get("faction")
    buildings = ", ".join(f"{b['id']}" for b in gd.buildings.values() if b.get("buildable", True) and gd.available(b, faction))
    units = ", ".join(f"{u['id']}" for u in gd.units.values() if gd.available(u, faction))
    return f"building_type: {buildings}; unit_type: {units}."


def validate_actions(plan: dict, snapshot: dict) -> list[dict]:
    """Returns one {index, ok, reason} entry per action. Costs accumulate across the plan, and the plan is read IN ORDER: an action that needs a building
    which an earlier BUILD of the same plan puts up is legal and carries `waits_for` (the building it waits for; the game runs it when that building is finished)."""
    gd = gamedata.load()
    res_ids = gd.resource_ids
    budget = stock(snapshot)
    pop_free = int(snapshot["population_cap"]) - int(snapshot["population"])
    queued_research = {r["tech"] for r in snapshot.get("researching", [])}
    mstate = {e["id"]: e["status"] for e in snapshot.get("missions", [])}        # the plan's own copy: a claim opens the next mission for a later action
    sit = phase_rules.situation(snapshot)
    caravans = [dict(c) for c in snapshot.get("caravans", [])]       # a plan that sends two caravans needs two idle ones; the snapshot itself is never changed
    faction = snapshot.get("faction")
    builders = 0                         # BUILD actions of the plan so far
    planned: set[str] = set()          # buildings an EARLIER action of this plan puts up: a later action may count on them (it waits until they are finished)
    results = []

    def spend(cost: dict) -> None:
        for r in res_ids:
            budget[r] -= cost[r]

    def need_building(building: str) -> tuple[str, str | None]:
        """(reason, waits_for) for a building the action needs: built now = fine; put up by an earlier action of the plan = fine, but it waits."""
        if _completed(snapshot, building):
            return "", None
        if building in planned:
            return "", building
        return f"Required building missing: {building}", None

    for i, a in enumerate(plan.get("actions", [])):
        kind, reason, waits = a.get("action_type"), "", None
        if kind == "TRAIN_UNIT":
            unit = gd.units.get(a.get("unit_type", ""))
            count = int(a.get("count", 0))
            if unit is None:
                reason = "Unknown unit type"
            elif not 1 <= count <= 20:
                reason = "Invalid count"
            elif not gd.available(unit, faction):
                reason = "Not available to your bloc"
            elif need_building(unit["trainedAt"])[0]:
                reason = need_building(unit["trainedAt"])[0]
            elif unit["requiresTech"] and unit["requiresTech"] not in snapshot["researched_tech"]:
                reason = f"Required technology missing: {unit['requiresTech']}"
            else:
                cost = {r: unit["cost"][r] * count for r in res_ids}
                short = _afford(budget, cost)
                if short:
                    reason = f"Insufficient resources: short {short}"
                elif unit["population"] * count > pop_free:
                    reason = "Population cap exceeded"
                else:
                    waits = need_building(unit["trainedAt"])[1]
                    spend(cost); pop_free -= unit["population"] * count
        elif kind == "BUILD":
            b = gd.buildings.get(a.get("building_type", ""))
            zone = a.get("target_zone")
            if b is None or not b.get("buildable", True):
                reason = "Building type is not buildable"
            elif not gd.available(b, faction):
                reason = "Not available to your bloc"
            elif b["requiresBuilding"] and need_building(b["requiresBuilding"])[0]:
                reason = need_building(b["requiresBuilding"])[0]
            elif snapshot["workers"]["total"] <= builders:
                reason = "No Trudovik available to build"             # one worker builds one thing at a time: every BUILD of a plan needs its own
            elif zone and zone not in snapshot.get("explored_zones", []):
                reason = "Target zone has not been explored"
            else:
                short = _afford(budget, b["cost"])
                if short:
                    reason = f"Insufficient resources: short {short}"
                else:
                    waits = need_building(b["requiresBuilding"])[1] if b["requiresBuilding"] else None
                    spend(b["cost"]); planned.add(b["id"]); builders += 1
        elif kind == "MOVE_GROUP":
            want = a.get("unit_type")
            have = sum(g["count"] for g in snapshot["own_units"]
                       if (g["type"] == want if want else g["type"] not in gd.worker_ids | gd.caravan_unit_ids))
            if a.get("target_zone") not in gd.zone_ids:
                reason = "Unknown target zone"
            elif have < 1:
                reason = "No matching units to move"
        elif kind == "RESEARCH":
            t = gd.technologies.get(a.get("tech_id", ""))
            if t is None:
                reason = "Unknown technology"
            elif need_building(t["researchedAt"])[0]:
                reason = need_building(t["researchedAt"])[0]
            elif not gd.available(t, faction):
                reason = "Not available to your bloc"
            elif t["id"] in snapshot["researched_tech"]:
                reason = "Technology already researched"
            elif t["id"] in queued_research:
                reason = "Technology already being researched"
            elif t["requiresTech"] and t["requiresTech"] not in snapshot["researched_tech"]:
                reason = f"Required technology missing: {t['requiresTech']}"
            else:
                short = _afford(budget, t["cost"])
                if short:
                    reason = f"Insufficient resources: short {short}"
                else:
                    waits = need_building(t["researchedAt"])[1]
                    spend(t["cost"]); queued_research.add(t["id"])
        elif kind == "ASSIGN_WORKERS":
            res, count = a.get("resource"), int(a.get("count", 0))
            if res not in res_ids:
                reason = "Unknown resource"
            elif not 1 <= count <= 20:
                reason = "Invalid count"
            elif snapshot["workers"]["total"] < count:
                reason = "Not enough Trudoviks"
            elif gd.collect_of(res) == "trade_only":
                reason = f"Workers cannot work on {res}"
            elif gd.collect_of(res) == "produce":
                makers = {b["id"] for b in gd.producers_of(res, faction)}
                if not any(b["type"] in makers and not b.get("under_construction") for b in snapshot["own_buildings"]):
                    coming = sorted(makers & planned)
                    if coming:
                        waits = coming[0]               # an earlier BUILD of this plan makes it: the workers start when it is finished
                    else:
                        names = " or ".join(b["name"] for b in gd.producers_of(res, faction))
                        reason = f"No finished building produces {res}: build a {names} first"
            elif not any(n["type"] == res and n["remaining"] > 0 for n in snapshot.get("visible_resources", [])):
                reason = f"No known {res} deposit"
        elif kind in ("ACTIVATE_MISSION", "CLAIM_MISSION"):
            reason = _check_mission(gd, snapshot, a, mstate)
        elif kind == "TRADE":
            reason = _check_trade(gd, snapshot, a, budget)
        elif kind == "START_ROUTE":
            reason = _check_route(gd, snapshot, a, budget, caravans)
        else:
            reason = "Unknown action type"
        entry = {"index": i, "ok": reason == "", "reason": reason}
        if reason == "" and waits:
            entry["waits_for"] = waits
        if reason == "":
            note = phase_rules.advice(snapshot, a, sit)               # legal, but makes no sense in this phase of the game (the soft mask)
            if note:
                entry["advice"] = note
        results.append(entry)
    return results


def _check_trade(gd, snapshot: dict, a: dict, budget: dict) -> str:
    """TRADE: buy or sell `count` lots at the player's own market (mirrors TradeRules.CheckMarketTrade)."""
    market = snapshot.get("market")
    res_id, direction, lots = a.get("resource"), a.get("direction"), int(a.get("count", 0))
    trade = gd.trade
    if res_id not in gd.tradable_ids:
        return "That resource cannot be traded"
    if direction not in ("buy", "sell"):
        return "Choose buy or sell"
    if not 1 <= lots <= trade["maxLots"]:
        return "Invalid count"
    mdef = gd.market_of(snapshot.get("faction"))
    if market is None or mdef is None:
        return "Your bloc has no market"
    if not market["building_ready"]:
        return f"Required building missing: {mdef['building']}"
    row = next((x for x in market["rows"] if x["resource"] == res_id), None)
    if row is None:
        return "That resource cannot be traded"
    if row["quota_left"] is not None and lots > row["quota_left"]:
        return f"Daily quota for {res_id} is used up ({row['quota_left']} lots left today)"
    res = next(x for x in trade["resources"] if x["id"] == res_id)
    mul = trade_math.mul_from_row(mdef, res, row["buy_price"])
    buy = direction == "buy"
    total = trade_math.quote(mdef, res, mul, buy, lots, trade["lotSize"])
    units = lots * trade["lotSize"]
    currency = _currency(gd)
    if buy:
        if budget[currency] < total:
            return f"Insufficient resources: short {{'{currency}': {total - budget[currency]}}}"
        budget[currency] -= total
        budget[res_id] += units
    else:
        if budget[res_id] < units:
            return f"Insufficient resources: short {{'{res_id}': {units - budget[res_id]}}}"
        budget[res_id] -= units
        budget[currency] += total
    return ""


def _check_route(gd, snapshot: dict, a: dict, budget: dict, caravans: list[dict]) -> str:
    """START_ROUTE: one idle caravan takes `count` lots of `resource` to the trade colony found in `target_zone` (mirrors TradeRules.CheckStartRoute)."""
    trade = gd.trade
    res_id, zone, lots = a.get("resource"), a.get("target_zone"), int(a.get("count", 0))
    if res_id not in gd.tradable_ids:
        return "That resource cannot be traded"
    if not 1 <= lots <= trade["maxLots"]:
        return "Invalid count"
    idle = [c for c in caravans if c["state"] == "idle"]
    if not idle:
        return "No idle trade caravan"
    colony = next((c for c in snapshot.get("trade_colonies", []) if c["zone"] == zone), None)
    if colony is None:
        return "No trade colony found in that zone"
    kind = gd.colony_kind(colony["kind"])
    cap = (gd.caravan_of(idle[0]["unit_type"]) or {}).get("capacity", 0)
    units = lots * trade["lotSize"]
    why = trade_math.route_check(gd, kind, res_id, units, cap, colony["distance"])
    if why:
        return why
    if budget[res_id] < units:
        return f"Insufficient resources: short {{'{res_id}': {units - budget[res_id]}}}"
    budget[res_id] -= units
    idle[0]["state"] = "outbound"           # the next START_ROUTE of this plan needs another caravan
    return ""


def _refresh_missions(tree: dict, state: dict[str, str]) -> None:
    """Locked / available / excluded from the requirements and the exclusions (mirrors MissionEngine.Refresh)."""
    holds = ("active", "completed", "claimed")
    by = {m["id"]: m for m in tree["missions"]}
    for m in tree["missions"]:
        if state.get(m["id"]) in ("active", "completed", "claimed", "failed"):
            continue
        excluded = any(state.get(x) in holds for x in m["exclusiveWith"])
        met = all(state.get(r) == "claimed" for r in m["requires"])
        state[m["id"]] = "excluded" if excluded else "available" if met else "locked"
    del by


def _check_mission(gd, snapshot: dict, a: dict, state: dict[str, str]) -> str:
    """ACTIVATE_MISSION / CLAIM_MISSION against the player's OWN tree (mirrors MissionEngine.CheckActivate / CheckClaim)."""
    tree = gd.mission_tree(snapshot.get("faction"))
    mid = a.get("mission_id")
    if tree is None:
        return "Your bloc has no mission tree"
    m = next((x for x in tree["missions"] if x["id"] == mid), None)
    if m is None:
        return "Unknown mission"
    centre = tree["tree"]["centerBuilding"]
    if not _completed(snapshot, centre):
        return f"Required building missing: {centre}"
    st = state.get(mid, "locked")
    if a.get("action_type") == "CLAIM_MISSION":
        if st == "claimed":
            return "The reward has been taken already"
        if st != "completed":
            return "The mission is not completed"
        state[mid] = "claimed"
        _refresh_missions(tree, state)
        return ""
    if st == "active":
        return "The mission is already active"
    if st in ("completed", "claimed"):
        return "The mission is already done"
    if st == "locked":
        return "The mission is locked: finish its requirements first"
    if st == "excluded" or any(state.get(x) in ("active", "completed", "claimed") for x in m["exclusiveWith"]):
        return "The mission is closed: you chose the other path"
    limit = tree["tree"]["maxActive"]
    if sum(1 for v in state.values() if v == "active") >= limit:
        return f"At most {limit} missions can be active at once"
    state[mid] = "active"
    _refresh_missions(tree, state)
    return ""
