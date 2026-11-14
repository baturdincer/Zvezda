"""Advisory gameplay pre-check of an ActionPlan against a visibility-filtered snapshot.

This mirrors `GameActionValidator.cs` in Unity. It is NOT the authority: Unity re-validates against
the live state after the player approves, and the Fusion host validates every resulting command
again. The Python copy exists so that (a) the approval panel can show likely problems immediately
and (b) the offline evaluation can compute the invalid-action rate without running Unity.
"""
from __future__ import annotations

from . import gamedata

RES = gamedata.RESOURCES
MILITARY_ROLES_EXCLUDED = {"trudovik"}


def _completed(snapshot: dict, building: str) -> bool:
    return any(b["type"] == building and not b.get("under_construction") for b in snapshot["own_buildings"])


def _afford(budget: dict, cost: dict) -> dict:
    return {r: cost[r] - budget[r] for r in RES if cost[r] > budget[r]}


def validate_actions(plan: dict, snapshot: dict) -> list[dict]:
    """Returns one {index, ok, reason} entry per action. Costs accumulate across the plan."""
    gd = gamedata.load()
    budget = {r: int(snapshot["resources"][r]) for r in RES}
    pop_free = int(snapshot["population_cap"]) - int(snapshot["population"])
    queued_research = {r["tech"] for r in snapshot.get("researching", [])}
    results = []

    def spend(cost: dict) -> None:
        for r in RES:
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
            elif not _completed(snapshot, unit["trainedAt"]):
                reason = f"Required building missing: {unit['trainedAt']}"
            elif unit["requiresTech"] and unit["requiresTech"] not in snapshot["researched_tech"]:
                reason = f"Required technology missing: {unit['requiresTech']}"
            else:
                cost = {r: unit["cost"][r] * count for r in RES}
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
                       if (g["type"] == want if want else g["type"] not in MILITARY_ROLES_EXCLUDED))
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
            if res not in RES:
                reason = "Unknown resource"
            elif not 1 <= count <= 20:
                reason = "Invalid count"
            elif snapshot["workers"]["total"] < count:
                reason = "Not enough Trudoviks"
            elif not any(n["type"] == res and n["remaining"] > 0 for n in snapshot.get("visible_resources", [])):
                reason = f"No known {res} deposit"
        else:
            reason = "Unknown action type"
        results.append({"index": i, "ok": reason == "", "reason": reason})
    return results
