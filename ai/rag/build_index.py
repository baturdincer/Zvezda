"""Builds the Zvezda knowledge index.

    cd ai && python -m rag.build_index

Pipeline: knowledge files (game-data JSON + rules.md) -> one chunk per record/section ->
normalised tokens -> BM25 statistics -> rag/index/index.json. The output is deterministic.
"""
from __future__ import annotations

import hashlib
import json
import math
import re
from collections import Counter
from pathlib import Path

from common import config, gamedata
from rag.retriever import tokenize

VERSION = "v1"


def _cost(c: dict) -> str:
    parts = [f"{amount} {r}" for r, amount in c.items() if amount]
    return ", ".join(parts) if parts else "free"


def _names(ids: list[str], gd: gamedata.GameData) -> str:
    table = {**gd.buildings, **gd.units}
    return ", ".join(table[i]["name"] if i in table else i for i in ids) or "none"


def _production(b: dict, gd: gamedata.GameData) -> str:
    parts = []
    for p in b.get("produces", []):
        name = gd.resource_name(p["resource"])
        text = f"Produces {name}: {p['perSecond']} per second by itself"
        if p["maxWorkers"]:
            text += f", plus {p['perWorker']} per second for each worker assigned to it (up to {p['maxWorkers']})"
        parts.append(text + ".")
    return " ".join(parts) + (" " if parts else "")


def resource_chunks(gd: gamedata.GameData) -> list[dict]:
    kinds = {"gather": "gathered from deposits by workers", "produce": "produced by buildings", "trade_only": "never gathered: starting stock, taxes and trade only"}
    out = []
    for r in gd.resources:
        makers = ", ".join(b["name"] for b in gd.producers_of(r["id"])) or "none"
        counts = [sum(1 for x in table.values() if x["cost"].get(r["id"])) for table in (gd.units, gd.buildings, gd.technologies)]
        text = (f"{r['name']} (resource id {r['id']}) - {kinds[r['collect']]}. Starting amount: {r['startingAmount']}. "
                f"Produced by: {makers}. Needed by {counts[0]} unit types, {counts[1]} building types and {counts[2]} technologies (their own records give the price). {r.get('description', '')}")
        out.append({"id": f"resource_{r['id']}_{VERSION}", "type": "resource", "title": r["name"], "text": text, "faction": "any"})
    return out


def unit_chunks(gd: gamedata.GameData) -> list[dict]:
    out = []
    for u in gd.units.values():
        tech = gd.technologies[u["requiresTech"]]["name"] if u["requiresTech"] else "none"
        bonus = "; ".join(f"x{b['multiplier']} damage vs {b['vs'].replace('_', '-')}" for b in u["bonuses"]) or "none"
        text = (f"{u['name']} (unit id {u['id']}) - {u.get('roleLabel') or u['role'].replace('_', ' ')}. Cost: {_cost(u['cost'])}. "
                f"Population: {u['population']}. Health {u['hp']}, damage {u['damage']}, range {u['range']}, "
                f"attack cooldown {u['cooldown']}s, speed {u['speed']}, sight {u['sight']}. "
                f"Armor class: {u['armorClass'].replace('_', '-')}. Trained at: {gd.buildings[u['trainedAt']]['name']} "
                f"in {u['trainTime']}s. Requires technology: {tech}. Damage modifiers: {bonus}. "
                f"Strong against: {_names(u['strengths'], gd)}. Weak against: {_names(u['weaknesses'], gd)}. "
                f"Role id: {u['role']}; tags: {', '.join(u.get('tags', [])) or 'none'}. {u['description']}")
        out.append({"id": f"unit_{u['id']}_{VERSION}", "type": "unit", "title": u["name"], "text": text, "faction": u.get("faction", "any")})
    return out


def building_chunks(gd: gamedata.GameData) -> list[dict]:
    out = []
    builders = ", ".join(u["name"] + "s" for u in gd.units_with_role("worker")) or "workers"
    for b in gd.buildings.values():
        req = gd.buildings[b["requiresBuilding"]]["name"] if b["requiresBuilding"] else "none"
        techs = ", ".join(gd.technologies[t]["name"] for t in b["researches"]) or "none"
        text = (f"{b['name']} (building id {b['id']}). Cost: {_cost(b['cost'])}. Health {b['hp']}, "
                f"build time {b['buildTime']}s. Requires building: {req}. Trains: {_names(b['trains'], gd)}. "
                f"Researches: {techs}. Population provided: {b['populationProvided']}. "
                f"Resource drop-off: {'yes' if b['isDropOff'] else 'no'}. {_production(b, gd)}"
                f"Can be built by {builders}: {'yes' if b['buildable'] else 'no'}. Category: {b.get('category', 'none')}. {b['description']}")
        out.append({"id": f"building_{b['id']}_{VERSION}", "type": "building", "title": b["name"], "text": text, "faction": b.get("faction", "any")})
    return out


def tech_chunks(gd: gamedata.GameData) -> list[dict]:
    out = []
    for t in gd.technologies.values():
        req = gd.technologies[t["requiresTech"]]["name"] if t["requiresTech"] else "none"
        text = (f"{t['name']} (technology id {t['id']}). Cost: {_cost(t['cost'])}. Research time "
                f"{t['researchTime']}s at the {gd.buildings[t['researchedAt']]['name']}. "
                f"Prerequisite technology: {req}. Effect: {t['effect']}")
        out.append({"id": f"tech_{t['id']}_{VERSION}", "type": "technology", "title": t["name"], "text": text, "faction": t.get("faction", "any")})
    return out


def trade_chunks(gd: gamedata.GameData) -> list[dict]:
    """The market of each bloc, each colony kind and the caravans, written from trade.json (so a number in the file is a number in the answer)."""
    t = gd.trade
    lot = t["lotSize"]
    out = []
    prices = ", ".join(f"{r['id'].replace('_', ' ')} {r['basePrice']}" for r in t["resources"])
    for m in t["markets"]:
        b = gd.buildings[m["building"]]["name"]
        if m["mode"] == "planned":
            how = (f"Planned rates: fixed prices, the state buys {round(m['spread'] * 100)} percent under and sells {round(m['spread'] * 100)} percent over the plan price, "
                   f"no commission, a daily quota of {m['dailyQuotaLots']} lots per good per player ({m['dayLength']:g} seconds a day).")
        else:
            how = (f"Free market: prices move {round(m['impact'] * 100)} percent against every lot traded, drift back to the average and swing by themselves "
                   f"(between {round(t['resources'][0]['minMul'] * 100)} and {round(t['resources'][0]['maxMul'] * 100)} percent of the base price); {round(m['commission'] * 100)} percent commission, no quota.")
        out.append({"id": f"market_{m['faction']}_{VERSION}", "type": "trade", "title": m["name"], "faction": m["faction"],
                    "text": f"{m['name']} (market of the {gd.faction(m['faction'])['name']}, needs a finished {b}). Goods are traded in lots of {lot} units, up to {t['maxLots']} lots a trade, for the currency. "
                            f"Base prices per unit: {prices}. {how}"})
    for k in t["colonyKinds"]:
        buys = ", ".join(f"{d['resource'].replace('_', ' ')} at {d['mul']} x the base price" for d in k["demand"])
        out.append({"id": f"colony_{k['id']}_{VERSION}", "type": "trade", "title": k["name"], "faction": "any",
                    "text": f"{k['name']} (trade colony kind {k['id']}): buys {buys}. Room for {k['stockCap']:g} units of each good, recovering {k['regenPerSecond']:g} units a second; "
                            f"the price falls to {round(k['floorMul'] * 100)} percent of that when it is full of your goods. Roads between {t['route']['minDistance']:g} and {t['route']['maxDistance']:g} long."})
    return out


def mission_chunks(gd: gamedata.GameData) -> list[dict]:
    """One overview chunk per bloc tree and one per mission, all written from missions/{bloc}.json and kept for that bloc only."""
    from common import missions as mt
    out = []
    for faction, tree in gd.missions.items():
        t = tree["tree"]
        by = {m["id"]: m for m in tree["missions"]}
        branches = "; ".join(f"{br['name']}: " + ", ".join(m["name"] for m in tree["missions"] if m["branch"] == br["id"]) for br in t["branches"])
        centre = gd.buildings[t["centerBuilding"]]["name"]
        out.append({"id": f"mission_tree_{faction}_{VERSION}", "type": "mission", "title": t["name"], "faction": faction,
                    "text": f"{t['name']} (mission tree of the {gd.faction(faction)['name']}, shown at the {centre}; at most {t['maxActive']} missions active at once). {t['description']} "
                            f"Missions cost no resources: they ask for results and pay a reward. Branches - {branches}."})
        for m in tree["missions"]:
            d = mt.describe(gd, tree, m)
            late = (f" Time limit {d['time_limit_s']} seconds from activation; if it runs out the mission fails, a penalty of {d['penalty_if_late']} is taken and it may be tried again."
                    if d["time_limit_s"] else " No time limit.")
            needs = f" Needs: {', '.join(d['needs'])} (claimed)." if d["needs"] else " No requirement: available from the start."
            closes = f" Choosing it closes: {', '.join(d['closes'])}." if d["closes"] else ""
            out.append({"id": f"mission_{m['id']}_{VERSION}", "type": "mission", "title": m["name"], "faction": faction,
                        "text": f"{m['name']} (mission id {m['id']}, branch {d['branch']}). {m['description']} Goal: {d['goal']}. Reward: {d['reward']}.{late}{needs}{closes}"})
        del by
    return out


def rule_chunks(path: Path) -> list[dict]:
    out = []
    for section in re.split(r"^## ", path.read_text(encoding="utf-8"), flags=re.M)[1:]:
        title, _, body = section.partition("\n")
        m = re.search(r"<!--\s*id:\s*([a-z0-9_]+)\s*-->", body)
        if not m:
            raise ValueError(f"section '{title}' in {path.name} has no <!-- id: ... --> marker")
        text = " ".join(re.sub(r"<!--.*?-->", "", body, flags=re.S).split())
        faction = re.search(r"<!--\s*faction:\s*([a-z0-9_]+)\s*-->", body)
        out.append({"id": m.group(1), "type": "strategy" if m.group(1).startswith("strategy") else "rule",
                    "title": title.strip(), "text": text, "faction": faction.group(1) if faction else "any"})
    return out


def build_index(out_path: Path | None = None) -> dict:
    gd = gamedata.load()
    chunks = unit_chunks(gd) + building_chunks(gd) + tech_chunks(gd) + resource_chunks(gd) + trade_chunks(gd) + mission_chunks(gd) + rule_chunks(config.KNOWLEDGE_DIR / "rules.md")
    ids = [c["id"] for c in chunks]
    if len(ids) != len(set(ids)):
        raise ValueError("duplicate chunk ids")
    df: Counter = Counter()
    for c in chunks:
        # The title is repeated so that an exact name match outranks incidental mentions.
        c["tokens"] = tokenize(c["title"] + " " + c["title"] + " " + c["text"])
        df.update(set(c["tokens"]))
    n = len(chunks)
    idf = {t: round(math.log(1 + (n - d + 0.5) / (d + 0.5)), 5) for t, d in sorted(df.items())}
    aliases = json.loads((config.KNOWLEDGE_DIR / "aliases.json").read_text(encoding="utf-8"))
    aliases.pop("_comment", None)
    payload = {"version": VERSION, "chunks": chunks, "idf": idf,
               "avgdl": round(sum(len(c["tokens"]) for c in chunks) / n, 3), "aliases": aliases}
    payload["content_hash"] = hashlib.sha256(json.dumps(payload, sort_keys=True).encode()).hexdigest()[:16]
    out_path = out_path or config.INDEX_PATH
    out_path.parent.mkdir(parents=True, exist_ok=True)
    out_path.write_text(json.dumps(payload, indent=1, ensure_ascii=False), encoding="utf-8")
    return payload


if __name__ == "__main__":
    p = build_index()
    kinds = Counter(c["type"] for c in p["chunks"])
    print(f"indexed {len(p['chunks'])} chunks {dict(kinds)} -> {config.INDEX_PATH} (hash {p['content_hash']})")
