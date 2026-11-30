"""The game phase and the plain-language situation of a player (phase 13), worked out ONLY from the visibility-filtered snapshot.

An LLM that is handed raw numbers (stockpile, army counts) falls back on generic advice ("food is plentiful: train units") even when the enemy army has just been destroyed. This module does the
interpreting that a small or hurried model does badly: a phase from a few plain rules, the strength of the own army against the enemy army that is IN SIGHT, what happened lately, and which actions
are legal but make no sense now (the soft mask). Nothing here reads anything the snapshot does not hold: "no enemy army" always means "none in sight", never "none exists".
"""
from __future__ import annotations

import math

from . import gamedata

UNDER_ATTACK, ENEMY_ARMY_DESTROYED, ARMY_ADVANTAGE, POP_CAPPED, EARLY_ECONOMY, ECONOMY_SURPLUS, STEADY = (
    "UNDER_ATTACK", "ENEMY_ARMY_DESTROYED", "ARMY_ADVANTAGE", "POP_CAPPED", "EARLY_ECONOMY", "ECONOMY_SURPLUS", "STEADY")
PHASES = (UNDER_ATTACK, ENEMY_ARMY_DESTROYED, ARMY_ADVANTAGE, POP_CAPPED, EARLY_ECONOMY, ECONOMY_SURPLUS, STEADY)

EARLY_SECONDS = 300          # before this (or with a tiny army) the player is still building up
MIN_KILLS = 3                # destroyed enemy units in the recent past that make "the army is gone" credible
GONE_AFTER_S = 20            # seconds without an enemy soldier in sight before the army counts as gone
ADVANTAGE_RATIO = 2.0
SURPLUS = 600                # a stockpile of this size is a surplus
ATTACK_EVENT_S = 25

FOCUS = {
    UNDER_ATTACK: "Defend first: train the counter to what is attacking, pull the army back to the base, repair; postpone trade trips and expansion.",
    ENEMY_ARMY_DESTROYED: "The enemy army is gone: press the advantage. Raid the enemy workers and buildings you have seen (MOVE_GROUP to their zone), take villages, expand, invest in the economy, trade and missions. Do NOT train more soldiers.",
    ARMY_ADVANTAGE: "You outnumber what you can see: attack it, keep producing only what the fight needs, and scout for the enemy economy.",
    POP_CAPPED: "The population cap is reached: build housing before anything that trains units.",
    EARLY_ECONOMY: "Build up: workers on every resource, the grain and housing buildings YOUR bloc has, the production building; scout; no attack yet. Never name a building you have not seen in the base status.",
    ECONOMY_SURPLUS: "A stockpile is idle: spend it (units the army lacks, technology, buildings, missions) or sell the surplus at the market.",
    STEADY: "Nothing is urgent: keep the economy growing, work the active missions, scout, and answer what appears.",
}

PRINCIPLES = [
    "If the enemy army is destroyed, do not train more military units: raid the enemy economy, take villages, expand or invest.",
    "If the base is under attack, defend first: counters, army to the base, no caravan trips.",
    "If the population cap is reached, build housing before training anything.",
    "If a resource sits above about 600, spend it or sell the surplus.",
    "Early on (first five minutes) build the economy and scout; do not send the army out.",
    "Use only what the tools show; 'no enemy in sight' is not 'no enemy exists'.",
    "These are advice, not orders: when the player explicitly asks for an action, propose exactly that if it is legal and say your concern in the message.",
]


def _power(gd: gamedata.GameData, unit_id: str, hp_pct: int, count: int) -> float:
    u = gd.units[unit_id]
    dps = u["damage"] / u["cooldown"] if u["cooldown"] else 0.0
    return math.sqrt(max(u["hp"], 1) * dps * (1 + u["range"] / 20.0)) * count * hp_pct / 100.0


def _is_army(gd: gamedata.GameData, unit_id: str) -> bool:
    return gd.units[unit_id].get("role") not in ("worker", "trader")


def situation(snapshot: dict) -> dict:
    """The phase and the numbers behind it. Deterministic: the same snapshot gives the same answer."""
    gd = gamedata.load()
    own = sum(_power(gd, g["type"], g["avg_hp_pct"], g["count"]) for g in snapshot["own_units"] if _is_army(gd, g["type"]))
    own_units = sum(g["count"] for g in snapshot["own_units"] if _is_army(gd, g["type"]) and gd.units[g["type"]].get("role") != "scout")
    enemy_units = [e for e in snapshot["visible_enemies"] if e["kind"] == "unit"]
    enemy_army = [e for e in enemy_units if _is_army(gd, e["type"])]
    enemy = sum(_power(gd, e["type"], e["avg_hp_pct"], e["count"]) for e in enemy_army)
    workers_seen = sum(e["count"] for e in enemy_units if gd.units[e["type"]].get("role") == "worker")
    buildings_seen = sum(e["count"] for e in snapshot["visible_enemies"] if e["kind"] == "building")
    my_zones = {b["zone"] for b in snapshot["own_buildings"]}
    near_base = [e for e in enemy_army if e["zone"] in my_zones]
    attacked = any(ev["type"] == "UNDER_ATTACK" and ev["seconds_ago"] <= ATTACK_EVENT_S for ev in snapshot.get("recent_events", []))
    kills = int(snapshot.get("enemy_kills_recent", 0))
    since_seen = int(snapshot.get("seconds_since_enemy_seen", -1))
    stock = {e["id"]: e["amount"] for e in snapshot["resources"]}
    surplus = sorted(r for r, a in stock.items() if a >= SURPLUS and gd.collect_of(r) != "trade_only")
    ratio = own / enemy if enemy > 0 else None

    reasons: list[str] = []
    if near_base or attacked:
        phase = UNDER_ATTACK
        if near_base:
            reasons.append(f"{sum(e['count'] for e in near_base)} enemy soldier(s) are in zones where you have buildings")
        if attacked:
            reasons.append("one of your units or buildings was hit in the last %d seconds" % ATTACK_EVENT_S)
    elif not enemy_army and kills >= MIN_KILLS and since_seen >= GONE_AFTER_S and own_units >= 3:
        phase = ENEMY_ARMY_DESTROYED
        reasons.append(f"you destroyed {kills} enemy units or buildings lately and have seen no enemy soldier for {since_seen} s")
    elif ratio is not None and ratio >= ADVANTAGE_RATIO and own_units >= 5:
        phase = ARMY_ADVANTAGE
        reasons.append(f"your army is about {ratio:.1f} times as strong as the enemy army in sight")
    elif snapshot["population_cap"] and snapshot["population"] >= snapshot["population_cap"] and snapshot["population_cap"] < gd.max_population:
        phase = POP_CAPPED
        reasons.append(f"population {snapshot['population']} / {snapshot['population_cap']}")
    elif snapshot["game_time"] < EARLY_SECONDS or own_units < 4:
        phase = EARLY_ECONOMY
        reasons.append("the match is young or the army is still small")
    elif surplus:
        phase = ECONOMY_SURPLUS
        reasons.append("idle stockpile: " + ", ".join(f"{r} {stock[r]}" for r in surplus))
    else:
        phase = STEADY
        reasons.append("no pressure, no big surplus, no cap")
    if enemy_army and phase not in (UNDER_ATTACK,):
        reasons.append(f"enemy army in sight: {sum(e['count'] for e in enemy_army)} unit(s)")
    if workers_seen:
        reasons.append(f"{workers_seen} enemy worker(s) in sight")
    if buildings_seen:
        reasons.append(f"{buildings_seen} enemy building(s) in sight")
    return {
        "phase": phase, "reasons": reasons, "focus": FOCUS[phase],
        "my_army_power": round(own), "visible_enemy_power": round(enemy), "my_army_units": own_units,
        "army_ratio": (f"{ratio:.1f}:1" if ratio is not None else "no enemy army in sight"),
        "enemy_workers_visible": workers_seen, "enemy_buildings_visible": buildings_seen, "enemy_kills_recent": kills,
        "seconds_since_enemy_seen": since_seen if since_seen >= 0 else None, "surplus": surplus,
        "_ratio": ratio,
    }


def advice(snapshot: dict, action: dict, sit: dict | None = None) -> str:
    """The soft mask: why a LEGAL action makes no sense in this phase ('' when it is fine). It narrows the options; it never forbids and never replaces the rules."""
    gd = gamedata.load()
    sit = sit or situation(snapshot)
    phase, kind = sit["phase"], action.get("action_type")
    if kind == "TRAIN_UNIT":
        unit = gd.units.get(action.get("unit_type", ""))
        military = unit is not None and unit.get("role") not in ("worker", "trader", "scout")
        if military and (phase == ENEMY_ARMY_DESTROYED or (phase == ARMY_ADVANTAGE and (sit["_ratio"] or 0) >= 3.0)):
            return ("the enemy army is gone or far weaker than yours: more soldiers add nothing now; raid the enemy economy you have seen (MOVE_GROUP), take villages, "
                    "expand or invest in the economy")
    if kind == "START_ROUTE" and phase == UNDER_ATTACK:
        return "the base is under attack and caravans are unarmed: defend first, trade trips later"
    if kind == "MOVE_GROUP" and phase == EARLY_ECONOMY and not action.get("unit_type"):
        return "it is early: keep the army at home and build the economy (a scout may go out: set unit_type to the scout)"
    return ""
