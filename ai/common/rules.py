"""Advisory gameplay pre-check of an ActionPlan against a visibility-filtered snapshot.

This mirrors `GameActionValidator.cs` in Unity. It is NOT the authority: Unity re-validates against
the live state after the player approves, and the Fusion host validates every resulting command
again. The Python copy exists so that (a) the approval panel can show likely problems immediately
and (b) the offline evaluation can compute the invalid-action rate without running Unity.
"""
from __future__ import annotations

from . import gamedata
from .snapshot import stock


def _completed(snapshot: dict, building: str) -> bool:
    return any(b["type"] == building and not b.get("under_construction") for b in snapshot["own_buildings"])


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


def validate_actions(plan: dict, snapshot: dict) -> list[dict]:
    """Returns one {index, ok, reason} entry per action. Costs accumulate across the plan."""
    gd = gamedata.load()
    res_ids = gd.resource_ids
    budget = stock(snapshot)
    pop_free = int(snapshot["population_cap"]) - int(snapshot["population"])
    queued_research = {r["tech"] for r in snapshot.get("researching", [])}
    faction = snapshot.get("faction")
    results = []

    def spend(cost: dict) -> None:
        for r in res_ids:
            budget[r] -= cost[r]

    for i, a in enumerate(plan.get("actions", [])):
        kind, reason = a.get("action_type"), ""
        if kind == "TRAIN_UNIT":
            unit = gd.units.get(a.get("unit_type", ""))
            count = int(a.get("count", 0))
            if unit is None:
                reason = "Unknown unit type"
            elif not 1 <= count <= 20:
                reason = "Invalid count"
            elif not gd.available(unit, faction):
                reason = "Not available to your bloc"
            elif not _completed(snapshot, unit["trainedAt"]):
                reason = f"Required building missing: {unit['trainedAt']}"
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
                    spend(cost); pop_free -= unit["population"] * count
        elif kind == "BUILD":
            b = gd.buildings.get(a.get("building_type", ""))
            zone = a.get("target_zone")
            if b is None or not b.get("buildable", True):
                reason = "Building type is not buildable"
            elif not gd.available(b, faction):
                reason = "Not available to your bloc"
            elif b["requiresBuilding"] and not _completed(snapshot, b["requiresBuilding"]):
                reason = f"Required building missing: {b['requiresBuilding']}"
            elif snapshot["workers"]["total"] < 1:
                reason = "No Trudovik available to build"
            elif zone and zone not in snapshot.get("explored_zones", []):
                reason = "Target zone has not been explored"
            else:
                short = _afford(budget, b["cost"])
                if short:
                    reason = f"Insufficient resources: short {short}"
                else:
                    spend(b["cost"])
        elif kind == "MOVE_GROUP":
            want = a.get("unit_type")
            have = sum(g["count"] for g in snapshot["own_units"]
                       if (g["type"] == want if want else g["type"] not in gd.worker_ids))
            if a.get("target_zone") not in gd.zone_ids:
                reason = "Unknown target zone"
            elif have < 1:
                reason = "No matching units to move"
        elif kind == "RESEARCH":
            t = gd.technologies.get(a.get("tech_id", ""))
            if t is None:
                reason = "Unknown technology"
            elif not _completed(snapshot, t["researchedAt"]):
                reason = f"Required building missing: {t['researchedAt']}"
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
                    names = " or ".join(b["name"] for b in gd.producers_of(res, faction))
                    reason = f"No finished building produces {res}: build a {names} first"
            elif not any(n["type"] == res and n["remaining"] > 0 for n in snapshot.get("visible_resources", [])):
                reason = f"No known {res} deposit"
        else:
            reason = "Unknown action type"
        results.append({"index": i, "ok": reason == "", "reason": reason})
    return results
