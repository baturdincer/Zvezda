"""Python mirror of the pure trade rules (UnityRTS/Assets/Scripts/Sim/Trade/MarketSim.cs and TradeRules.cs), used by the advisory pre-check and the
MCP tools. Unity and the host recompute everything from the live state; the mirror only has to be close enough to warn about a plan that cannot work.
The golden numbers in ai/tests/golden/trade_snapshot.json are produced by the C# code and checked against this mirror (tests/test_trade.py)."""
from __future__ import annotations

import math

from . import gamedata


def _clamp(res: dict, mul: float) -> float:
    return min(max(mul, res["minMul"]), res["maxMul"])


def unit_price(market: dict, res: dict, mul: float, buy: bool) -> float:
    mid = res["basePrice"] * mul
    return mid * (1 + market["spread"]) * (1 + market["commission"]) if buy else mid * (1 - market["spread"]) * (1 - market["commission"])


def quote(market: dict, res: dict, mul: float, buy: bool, lots: int, lot_size: int) -> int:
    """The total in currency of trading `lots` lots, lot by lot (a floating market moves after each one)."""
    total = 0.0
    for _ in range(lots):
        total += unit_price(market, res, mul, buy) * lot_size
        mul = _clamp(res, mul + (market["impact"] if buy else -market["impact"]))
    return math.ceil(total - 1e-4) if buy else math.floor(total + 1e-4)


def mul_from_row(market: dict, res: dict, buy_price: float) -> float:
    """The price multiple behind a published buy price (prices travel rounded to two decimals)."""
    return buy_price / ((1 + market["spread"]) * (1 + market["commission"])) / res["basePrice"]


def distance_bonus(route: dict, distance: float) -> float:
    return min(route["maxDistanceBonus"], max(0.0, distance) * route["distanceBonusPerUnit"])


def stock_factor(kind: dict, room: float) -> float:
    f = 0.0 if kind["stockCap"] <= 0 else min(max(room / kind["stockCap"], 0.0), 1.0)
    return kind["floorMul"] + (1 - kind["floorMul"]) * f


def route_revenue(kind: dict, res: dict, demand_mul: float, units: int, room: float, distance: float, route: dict) -> int:
    used = min(max(room, 0.0), units)
    price = res["basePrice"] * demand_mul * stock_factor(kind, room - used * 0.5) * (1 + distance_bonus(route, distance))
    return math.floor(units * price + 1e-4)


def route_check(gd: gamedata.GameData, kind: dict, resource: str, units: int, capacity: int, distance: float) -> str | None:
    """Mirrors MarketSim.CheckRoute."""
    trade = gd.trade
    if not any(d["resource"] == resource for d in kind["demand"]):
        return "That colony does not buy this good"
    if units < trade["lotSize"] or units % trade["lotSize"]:
        return f"A cargo is a whole number of lots ({trade['lotSize']} units)"
    if units > capacity:
        return f"The caravan carries at most {capacity} units"
    r = trade["route"]
    if distance < r["minDistance"]:
        return f"The colony is too close for a trade route (at least {int(r['minDistance'])})"
    if distance > r["maxDistance"]:
        return f"The colony is too far for a trade route (at most {int(r['maxDistance'])})"
    return None
