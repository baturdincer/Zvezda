"""Plain-language lines and views of the mission trees (phase 11), from missions/{bloc}.json. Mirrors Sim/Missions/MissionText.cs closely enough for the AI's answers."""
from __future__ import annotations

from . import gamedata

STATUSES = ("locked", "available", "active", "completed", "claimed", "failed", "excluded")      # MissionStatus 0..6


def _name(gd: gamedata.GameData, ident: str) -> str:
    for table in (gd.units, gd.buildings, gd.technologies):
        if ident in table:
            return table[ident]["name"]
    zone = next((z for z in gd.map["zones"] if z["id"] == ident), None)
    return zone["name"] if zone else ident.replace("_", " ")


def objective_text(gd: gamedata.GameData, m: dict) -> str:
    o = m["objective"]
    tg, n = o["target"], o["count"]
    t = "" if tg == "any" else _name(gd, tg)
    kind = o["type"]
    if kind == "build":
        return f"Build {n} x {t}"
    if kind == "own":
        return {"village": f"Own {n} villages at once", "army": f"Have an army of {n} units", "population": f"Reach a population of {n}"}.get(tg, f"Own {n} x {t}")
    if kind == "train":
        return f"Train {n} x {t or 'units'}"
    if kind == "gather_total":
        return f"Gather {n} {tg.replace('_', ' ')}"
    if kind == "capture_village":
        return f"Take {n} village(s) by paying the tribute"
    if kind == "trade_profit":
        return f"Earn {n} of profit from caravan trips"
    if kind == "kill":
        return f"Destroy {n} enemy " + (t or "units or buildings")
    if kind == "hold_zone":
        return f"Hold {t} with your army for {n} seconds"
    if kind == "survive":
        return f"Survive {n} seconds"
    if kind == "research":
        return "Finish a research" if tg == "any" else f"Research {t}"
    return kind


def reward_text(gd: gamedata.GameData, m: dict) -> str:
    r = m["reward"]
    parts = [f"{e['amount']} {e['id'].replace('_', ' ')}" for e in r["resources"]]
    parts += [f"{_name(gd, u)} (free technology)" for u in r["unlock"]]
    for mod in r["modifiers"]:
        pct = f"+{round(mod['effectValue'] * 100)}%"
        tg = ", ".join(_name(gd, t) for t in mod["effectTarget"].split(","))
        parts.append({"hp_bonus": f"{pct} hit points to {tg}", "damage_bonus": f"{pct} damage of {tg}",
                      "gather_rate": f"{pct} gathering speed of {tg}", "trade_bonus": f"{pct} pay for caravan deliveries"}[mod["effectType"]])
    return "; ".join(parts)


def penalty_text(m: dict) -> str:
    return ", ".join(f"{e['amount']} {e['id'].replace('_', ' ')}" for e in m.get("penalty", {}).get("resources", []))


def describe(gd: gamedata.GameData, tree: dict, m: dict) -> dict:
    """What the AI is told about one mission (the definition; the player's progress is added by the tool)."""
    by = {x["id"]: x for x in tree["missions"]}
    return {"id": m["id"], "name": m["name"], "branch": next(b["name"] for b in tree["tree"]["branches"] if b["id"] == m["branch"]),
            "goal": objective_text(gd, m), "reward": reward_text(gd, m), "time_limit_s": m["objective"]["timeLimit"] or None,
            "penalty_if_late": penalty_text(m) or None,
            "needs": [by[r]["name"] for r in m["requires"]], "closes": [by[x]["name"] for x in m["exclusiveWith"]]}
