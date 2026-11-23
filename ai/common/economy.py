"""What the player's economy is missing, worked out from the snapshot and the game data (never from hidden state).

`bottleneck` answers "what is stopping me from buying things right now?": among everything the player could start (units whose
building stands, buildings whose prerequisite stands, technologies whose building and prerequisite stand), which resource is
the one that is short most often - with the income that resource currently has, and what to do about it (data-driven: the buildings
that produce it, or the workers who gather it). It is advice for the commander, not a rule; the live validators decide what is legal.
"""
from __future__ import annotations

from . import gamedata
from .snapshot import stock


def trip_seconds(gather_time: float, distance: float, speed: float, harvest_multiplier: float = 1.0) -> float:
    """One gathering trip: the harvest, then a walk to the drop-off and back. Mirrors EconomyMath.TripSeconds in Sim/Economy.cs."""
    return gather_time / max(0.1, harvest_multiplier) + 2.0 * max(0.0, distance) / max(0.1, speed)


def gather_per_minute(amount: float, gather_time: float, distance: float, speed: float, harvest_multiplier: float = 1.0) -> float:
    """Units per minute one worker brings in. Mirrors EconomyMath.GatherPerMinute (checked against the same samples in tools/simtests)."""
    return 60.0 * amount / trip_seconds(gather_time, distance, speed, harvest_multiplier)


def production_per_second(production: dict, workers: int) -> float:
    """What a building makes per second of one resource with this many workers. Mirrors EconomyMath.ProductionPerSecond."""
    return production["perSecond"] + production["perWorker"] * max(0, min(workers, production["maxWorkers"]))


def income(snapshot: dict) -> dict[str, int]:
    """{resource_id: estimated income per minute} for every resource (0 when the game did not report one)."""
    gd = gamedata.load()
    reported = {e["id"]: int(e["amount"]) for e in snapshot.get("income_per_min", [])}
    return {r: reported.get(r, 0) for r in gd.resource_ids}


def _completed(snapshot: dict) -> set[str]:
    return {b["type"] for b in snapshot["own_buildings"] if not b.get("under_construction")}


def options(snapshot: dict) -> list[tuple[str, str, dict[str, int]]]:
    """(kind, id, cost) of everything the player could start if the money were there."""
    gd = gamedata.load()
    have_buildings = _completed(snapshot)
    faction = snapshot.get("faction")
    done = set(snapshot["researched_tech"]) | {r["tech"] for r in snapshot.get("researching", [])}
    out = []
    for u in (u for u in gd.units.values() if gd.available(u, faction)):
        if u["trainedAt"] in have_buildings and (not u["requiresTech"] or u["requiresTech"] in snapshot["researched_tech"]):
            out.append(("unit", u["id"], u["cost"]))
    for b in (b for b in gd.buildings.values() if gd.available(b, faction)):
        if b.get("buildable") and (not b["requiresBuilding"] or b["requiresBuilding"] in have_buildings):
            out.append(("building", b["id"], b["cost"]))
    for t in (t for t in gd.technologies.values() if gd.available(t, faction)):
        if t["id"] not in done and t["researchedAt"] in have_buildings and (not t["requiresTech"] or t["requiresTech"] in snapshot["researched_tech"]):
            out.append(("technology", t["id"], t["cost"]))
    return out


def _advice(resource: str, snapshot: dict, income_now: int) -> str:
    gd = gamedata.load()
    kind = gd.collect_of(resource)
    name = gd.resource_name(resource)
    if kind == "produce":
        makers = gd.producers_of(resource, snapshot.get("faction"))
        names = ", ".join(b["name"] for b in makers) or "a producing building"
        owned = sum(1 for b in snapshot["own_buildings"] if b["type"] in {m["id"] for m in makers} and not b.get("under_construction"))
        if owned == 0:
            return f"{name} is produced, not mined, and you have no {names}: build one and put workers on it."
        return f"{name} comes from your {names}: put more workers on it (idle workers: {snapshot['workers']['idle']}) or build another."
    if kind == "trade_only":
        makers = gd.producers_of(resource, snapshot.get("faction"))
        names = ", ".join(b["name"] for b in makers)
        return f"{name} cannot be gathered: it comes from taxes ({names or 'no building yet'}), trade and your starting stock."
    deposits = [d for d in snapshot.get("visible_resources", []) if d["type"] == resource and d["remaining"] > 0]
    if not deposits:
        return f"No {name} deposit is known: scout to find one before assigning workers."
    return f"Send more workers to the known {name} deposits ({len(deposits)} visible)" + ("; income is zero now." if income_now == 0 else ".")


def shortages(snapshot: dict) -> list[dict]:
    """Every resource that blocks at least one purchase the player could start, the one blocking the most first. Each entry has the stock,
    the income, what it blocks and what to do about it."""
    have = stock(snapshot)
    earn = income(snapshot)
    blocked: dict[str, list[str]] = {}
    for _, item_id, cost in options(snapshot):
        for r in [r for r, amount in cost.items() if amount > have.get(r, 0)]:
            blocked.setdefault(r, []).append(item_id)
    # the resource that blocks the most things first; with a tie the one that earns the least
    order = sorted(blocked, key=lambda r: (-len(blocked[r]), earn.get(r, 0), r))
    return [{"resource": r, "stock": have.get(r, 0), "income_per_min": earn.get(r, 0), "blocks": sorted(blocked[r])[:5],
             "advice": _advice(r, snapshot, earn.get(r, 0))} for r in order]


def bottleneck(snapshot: dict) -> dict | None:
    """The resource that blocks the most purchases right now, or None when nothing the player could start is short of anything."""
    found = shortages(snapshot)
    return found[0] if found else None
