#!/usr/bin/env python3
"""Validates Resources/GameData/*.json: JSON Schema, reference integrity, acyclic dependencies, producibility.

    python tools/validate_gamedata.py [DATA_DIR]      # exit 1 and a list of problems if anything is wrong

The same checks run in the test suite (ai/tests/test_gamedata.py), so a data edit that breaks a reference, creates a
dependency loop, or adds a unit nobody can ever train is caught before the game or the AI contract sees it.
"""
from __future__ import annotations

import json
import sys
from pathlib import Path

from jsonschema import Draft202012Validator

HERE = Path(__file__).resolve().parent
SCHEMAS = HERE / "gamedata_schema"
DEFAULT_DIR = HERE.parent / "UnityRTS" / "Assets" / "Resources" / "GameData"
FILES = {"resources": "resources", "factions": "factions", "units": "units", "buildings": "buildings", "technologies": "technologies", "map": "map", "zones": "zones", "trade": "trade"}
UNLOCK_TYPES = {"unlock_units"}
STAT_TYPES = {"hp_bonus", "damage_bonus", "gather_rate"}


def _load(d: Path, name: str, problems: list[str]):
    try:
        return json.loads((d / f"{name}.json").read_text(encoding="utf-8"))
    except FileNotFoundError:
        problems.append(f"{name}.json: file is missing")
    except ValueError as exc:
        problems.append(f"{name}.json: not valid JSON ({exc})")
    return None


def _schema_errors(name: str, doc) -> list[str]:
    schema = json.loads((SCHEMAS / f"{name}.schema.json").read_text(encoding="utf-8"))
    out = []
    for err in sorted(Draft202012Validator(schema).iter_errors(doc), key=lambda e: list(e.absolute_path)):
        where = "/".join(str(p) for p in err.absolute_path) or "(root)"
        out.append(f"{name}.json {where}: {err.message[:160]}")
    return out


def _dupes(name: str, kind: str, ids: list[str]) -> list[str]:
    return [f"{name}.json: duplicate {kind} id '{i}'" for i in sorted({i for i in ids if ids.count(i) > 1})]


def _find_cycle(edges: dict[str, set[str]]) -> list[str] | None:
    state: dict[str, int] = {}
    stack: list[str] = []

    def visit(n: str) -> list[str] | None:
        state[n] = 1
        stack.append(n)
        for m in sorted(edges.get(n, ())):
            if state.get(m) == 1:
                return stack[stack.index(m):] + [m]
            if state.get(m) is None:
                found = visit(m)
                if found:
                    return found
        stack.pop()
        state[n] = 2
        return None

    for n in sorted(edges):
        if state.get(n) is None:
            found = visit(n)
            if found:
                return found
    return None


MISSION_MAX = 24            # GameLimits.MaxMissions (network arrays)


def _validate_missions(d: Path, factions: dict, units: dict, buildings: dict, techs: dict, resources: set, zones_doc: dict) -> list[str]:
    """One tree per bloc in missions/{bloc}.json: schema, ids, no cycles, every mission reachable, exclusion consistent, rewards and targets exist."""
    problems: list[str] = []
    mdir = d / "missions"
    zone_ids = {z["id"] for z in zones_doc["zones"]}
    roles = {u["role"] for u in units.values()}
    classes = {u["armorClass"] for u in units.values()} | {"building"}
    categories = {b["category"] for b in buildings.values()}
    schema = json.loads((SCHEMAS / "missions.schema.json").read_text(encoding="utf-8"))
    seen: set[str] = set()
    ids_all: set[str] = set()
    for fid in factions:
        path = mdir / f"{fid}.json"
        if not path.exists():
            problems.append(f"missions/{fid}.json: the bloc '{fid}' has no mission tree")
    for path in sorted(mdir.glob("*.json")) if mdir.exists() else []:
        name = f"missions/{path.name}"
        try:
            doc = json.loads(path.read_text(encoding="utf-8"))
        except ValueError as exc:
            problems.append(f"{name}: not valid JSON ({exc})"); continue
        errs = [f"{name} {'/'.join(str(p) for p in e.absolute_path) or '(root)'}: {e.message[:140]}" for e in Draft202012Validator(schema).iter_errors(doc)]
        problems += errs
        if errs:
            continue
        tree, missions = doc["tree"], doc["missions"]
        if tree["faction"] != path.stem or tree["faction"] not in factions:
            problems.append(f"{name}: tree.faction '{tree['faction']}' must be the bloc named by the file")
        if tree["faction"] in seen:
            problems.append(f"{name}: two trees for one bloc")
        seen.add(tree["faction"])
        cb = buildings.get(tree["centerBuilding"])
        if cb is None:
            problems.append(f"{name}: centre building '{tree['centerBuilding']}' does not exist")
        elif cb.get("faction") not in ("any", tree["faction"]):
            problems.append(f"{name}: centre building '{tree['centerBuilding']}' belongs to another bloc")
        if len(missions) > MISSION_MAX:
            problems.append(f"{name}: {len(missions)} missions; the network state holds {MISSION_MAX}")
        by = {m["id"]: m for m in missions}
        problems += _dupes(name, "mission", [m["id"] for m in missions])
        dup = ids_all & set(by)
        for i in sorted(dup):
            problems.append(f"{name}: mission id '{i}' is also used by the other bloc's tree")
        ids_all |= set(by)
        branches = {b["id"] for b in tree["branches"]}
        for m in missions:
            at = f"{name}: mission '{m['id']}'"
            if m["branch"] not in branches:
                problems.append(f"{at}: unknown branch '{m['branch']}'")
            for r in m["requires"]:
                if r not in by:
                    problems.append(f"{at}: requires unknown mission '{r}'")
            for x in m["exclusiveWith"]:
                if x not in by:
                    problems.append(f"{at}: excludes unknown mission '{x}'")
                elif m["id"] not in by[x]["exclusiveWith"]:
                    problems.append(f"{at}: excludes '{x}' but '{x}' does not exclude it back")
                if x == m["id"]:
                    problems.append(f"{at}: excludes itself")
            o = m["objective"]
            t, tg = o["type"], o["target"]
            ok = {"build": tg in buildings or tg in categories,
                  "own": tg in units or tg in buildings or tg in ("army", "village", "population", "caravan"),
                  "train": tg in units or tg in roles or tg in classes or tg == "any",
                  "gather_total": tg in resources,
                  "capture_village": tg == "any",
                  "trade_profit": tg == "any",
                  "kill": tg in units or tg in classes or tg in ("any", "unit", "building"),
                  "hold_zone": tg in zone_ids,
                  "survive": tg == "any",
                  "research": tg in techs or tg == "any"}[t]
            if not ok:
                problems.append(f"{at}: objective {t} has no valid target '{tg}'")
            if o["timeLimit"] and o["timeLimit"] < 30:
                problems.append(f"{at}: a time limit under 30 seconds is not playable")
            if t == "build" and tg in buildings and buildings[tg].get("faction") not in ("any", tree["faction"]):
                problems.append(f"{at}: builds '{tg}', which belongs to the other bloc")
            if t in ("train", "own") and tg in units and units[tg].get("faction") not in ("any", tree["faction"]):
                problems.append(f"{at}: names '{tg}', a unit of the other bloc")
            rw = m["reward"]
            for e in rw["resources"] + m.get("penalty", {}).get("resources", []):
                if e["id"] not in resources:
                    problems.append(f"{at}: reward or penalty names unknown resource '{e['id']}'")
            for u in rw["unlock"]:
                if u not in techs:
                    problems.append(f"{at}: unlocks '{u}', which is not a technology")
                elif techs[u].get("faction") not in ("any", tree["faction"]):
                    problems.append(f"{at}: unlocks '{u}', a technology of the other bloc")
            if not (rw["resources"] or rw["unlock"] or rw["modifiers"]):
                problems.append(f"{at}: the reward is empty")
            for mod in rw["modifiers"]:
                if mod["effectType"] != "trade_bonus" and not any(part in units or part in classes for part in mod["effectTarget"].split(",")):
                    problems.append(f"{at}: modifier target '{mod['effectTarget']}' is neither a unit nor an armour class")
            for r in m["requires"]:
                if r in by and r in m["exclusiveWith"]:
                    problems.append(f"{at}: requires and excludes '{r}'")
        if any(r not in by for m in missions for r in m["requires"] + m["exclusiveWith"]):
            continue                                            # the unknown names are reported above; the graph checks need a closed graph
        # no cycles
        cycle = _find_cycle({m["id"]: {r for r in m["requires"] if r in by} for m in missions})
        if cycle:
            problems.append(f"{name}: requirement cycle " + " -> ".join(cycle))
            continue
        # reachable: claimable at all, given that a mission closes the ones it excludes. A mission is reachable when all its
        # requirements are reachable and no two of them (or their own requirements) exclude each other.
        def closure(i: str, memo: dict) -> set:
            if i not in memo:
                out = {i}
                for r in by[i]["requires"]:
                    out |= closure(r, memo)
                memo[i] = out
            return memo[i]
        closure_memo: dict = {}
        for m in missions:
            need = closure(m["id"], closure_memo)
            clash = next(((a, b) for a in need for b in by[a]["exclusiveWith"] if b in need), None)
            if clash:
                problems.append(f"{name}: mission '{m['id']}' can never be completed: it needs both '{clash[0]}' and '{clash[1]}', which exclude each other")
        if not [m for m in missions if not m["requires"]]:
            problems.append(f"{name}: no mission without a requirement to start from")
    return problems


def validate(data_dir: Path | str | None = None) -> list[str]:
    d = Path(data_dir) if data_dir else DEFAULT_DIR
    problems: list[str] = []
    docs = {name: _load(d, name, problems) for name in FILES}
    if any(doc is None for doc in docs.values()):
        return problems
    for name, doc in docs.items():
        problems += _schema_errors(name, doc)
    if problems:                                   # references are only meaningful in well-formed files
        return problems

    resource_defs = {r["id"]: r for r in docs["resources"]["resources"]}
    resources = set(resource_defs)
    units = {u["id"]: u for u in docs["units"]["units"]}
    buildings = {b["id"]: b for b in docs["buildings"]["buildings"]}
    techs = {t["id"]: t for t in docs["technologies"]["technologies"]}
    game_map = docs["map"]
    factions = {f["id"]: f for f in docs["factions"]["factions"]}
    problems += _dupes("factions", "faction", [f["id"] for f in docs["factions"]["factions"]])
    problems += _dupes("resources", "resource", [r["id"] for r in docs["resources"]["resources"]])
    problems += _dupes("units", "unit", [u["id"] for u in docs["units"]["units"]])
    problems += _dupes("buildings", "building", [b["id"] for b in docs["buildings"]["buildings"]])
    problems += _dupes("technologies", "technology", [t["id"] for t in docs["technologies"]["technologies"]])
    problems += _dupes("zones", "zone", [z["id"] for z in docs["zones"]["zones"]])
    problems += _dupes("map", "preset", [p["id"] for p in game_map["presets"]])

    armor_classes = {u["armorClass"] for u in units.values()} | {"building"}
    zone_ids = {z["id"] for z in docs["zones"]["zones"]}

    def costs(kind: str, table: dict) -> None:
        for i, rec in table.items():
            seen = [c["id"] for c in rec["cost"]]
            for rid in seen:
                if rid not in resources:
                    problems.append(f"{kind} '{i}': cost uses unknown resource '{rid}'")
            if len(seen) != len(set(seen)):
                problems.append(f"{kind} '{i}': a resource appears twice in the cost")

    costs("unit", units); costs("building", buildings); costs("technology", techs)

    # ---- the economy: costs, production, deposits ------------------------------------------------------------------
    MAX_COST_RESOURCES = 4
    spent: set[str] = set()
    for kind, table in (("unit", units), ("building", buildings), ("technology", techs)):
        for i, rec in table.items():
            used = {c["id"] for c in rec["cost"]}
            spent |= used
            if len(used) > MAX_COST_RESOURCES:
                problems.append(f"{kind} '{i}': costs {len(used)} different resources; at most {MAX_COST_RESOURCES} are allowed (a six-resource price line does not fit the interface)")
    for rid in sorted(resources - spent):
        problems.append(f"resource '{rid}' appears in no cost: there is nothing to spend it on")
    producers: dict[str, list[str]] = {rid: [] for rid in resources}
    for i, b in buildings.items():
        for p in b.get("produces", []):
            rid = p["resource"]
            if rid not in resources:
                problems.append(f"building '{i}': produces unknown resource '{rid}'")
                continue
            kind = resource_defs[rid]["collect"]
            if kind == "gather":
                problems.append(f"building '{i}': produces '{rid}', which is a gathered resource (workers mine it from deposits)")
            if kind == "trade_only" and (p["perWorker"] > 0 or p["maxWorkers"] > 0):
                problems.append(f"building '{i}': '{rid}' cannot be produced by workers (trade_only): perWorker and maxWorkers must be 0")
            if kind == "produce" and p["perWorker"] > 0 and p["maxWorkers"] == 0:
                problems.append(f"building '{i}': perWorker > 0 needs maxWorkers > 0")
            if p["perSecond"] == 0 and p["perWorker"] == 0:
                problems.append(f"building '{i}': production of '{rid}' is zero")
            producers[rid].append(i)
    for rid, r in resource_defs.items():
        if r["collect"] == "produce" and not any(buildings[b]["buildable"] for b in producers[rid]):
            problems.append(f"resource '{rid}' is 'produce' but no buildable building produces it")

    # ---- references --------------------------------------------------------------------------
    for i, u in units.items():
        b = buildings.get(u["trainedAt"])
        if b is None:
            problems.append(f"unit '{i}': trainedAt '{u['trainedAt']}' is not a building")
        elif i not in b["trains"]:
            problems.append(f"unit '{i}': building '{b['id']}' does not list it in trains")
        if u["requiresTech"] and u["requiresTech"] not in techs:
            problems.append(f"unit '{i}': requiresTech '{u['requiresTech']}' is not a technology")
        for bonus in u["bonuses"]:
            if bonus["vs"] not in armor_classes:
                problems.append(f"unit '{i}': bonus vs '{bonus['vs']}' is not an armour class of any unit")
        for key in ("strengths", "weaknesses"):
            for other in u[key]:
                if other not in units and other not in armor_classes:
                    problems.append(f"unit '{i}': {key} names '{other}', which is neither a unit nor an armour class")
    # ---- blocs and abilities (phase 8) -------------------------------------------------------
    def bloc_ok(kind, i, f):
        if f != "any" and f not in factions:
            problems.append(f"{kind} '{i}': faction '{f}' is neither 'any' nor a bloc")
    for i, u in units.items():
        uf = u.get("faction", "any")
        bloc_ok("unit", i, uf)
        site = buildings.get(u["trainedAt"])
        if site and uf != "any" and site.get("faction", "any") not in ("any", uf):
            problems.append(f"unit '{i}' (bloc {uf}) is trained at '{site['id']}' of bloc {site['faction']}")
        tech = techs.get(u["requiresTech"]) if u["requiresTech"] else None
        if tech and uf != "any" and tech.get("faction", "any") not in ("any", uf):
            problems.append(f"unit '{i}' (bloc {uf}) needs technology '{tech['id']}' of bloc {tech['faction']}")
        seen = set()
        for a in u.get("abilities", []):
            k = a["kind"]
            if k in seen:
                problems.append(f"unit '{i}': ability '{k}' is listed twice")
            seen.add(k)
            if k in ("repair", "heal", "capture") and not (a.get("rate", 0) > 0 and a.get("range", 0) > 0):
                problems.append(f"unit '{i}': ability '{k}' needs rate > 0 and range > 0")
            if k == "aura" and not (a.get("stat") and a.get("value", 0) > 0 and a.get("range", 0) > 0):
                problems.append(f"unit '{i}': aura needs stat, value > 0 and range > 0")
            for t in a.get("targets", []):
                if t not in armor_classes:
                    problems.append(f"unit '{i}': ability '{k}' targets '{t}', which is not an armour class")
    for i, b in buildings.items():
        bf = b.get("faction", "any")
        bloc_ok("building", i, bf)
        req = buildings.get(b["requiresBuilding"]) if b["requiresBuilding"] else None
        if req and bf != "any" and req.get("faction", "any") not in ("any", bf):
            problems.append(f"building '{i}' (bloc {bf}) requires '{req['id']}' of bloc {req['faction']}")
    for i, t in techs.items():
        bloc_ok("technology", i, t.get("faction", "any"))
    for i, b in buildings.items():
        if b["requiresBuilding"] and b["requiresBuilding"] not in buildings:
            problems.append(f"building '{i}': requiresBuilding '{b['requiresBuilding']}' is not a building")
        for t in b["trains"]:
            if t not in units:
                problems.append(f"building '{i}': trains unknown unit '{t}'")
            elif units[t]["trainedAt"] != i:
                problems.append(f"building '{i}': trains '{t}' but that unit is trainedAt '{units[t]['trainedAt']}'")
        for t in b["researches"]:
            if t not in techs:
                problems.append(f"building '{i}': researches unknown technology '{t}'")
            elif techs[t]["researchedAt"] != i:
                problems.append(f"building '{i}': researches '{t}' but that technology is researchedAt '{techs[t]['researchedAt']}'")
    for i, t in techs.items():
        b = buildings.get(t["researchedAt"])
        if b is None:
            problems.append(f"technology '{i}': researchedAt '{t['researchedAt']}' is not a building")
        elif i not in b["researches"]:
            problems.append(f"technology '{i}': building '{b['id']}' does not list it in researches")
        if t["requiresTech"] and t["requiresTech"] not in techs:
            problems.append(f"technology '{i}': requiresTech '{t['requiresTech']}' is not a technology")
        targets = [x for x in t["effectTarget"].split(",") if x]
        if t["effectType"] in UNLOCK_TYPES:
            for x in targets:
                if x not in units:
                    problems.append(f"technology '{i}': unlocks unknown unit '{x}'")
        elif t["effectType"] in STAT_TYPES:
            if not targets:
                problems.append(f"technology '{i}': effectTarget is empty")
            for x in targets:
                if x not in units and x not in armor_classes:
                    problems.append(f"technology '{i}': effectTarget '{x}' is neither a unit nor an armour class")
    # ---- the map: zones, presets, the deposit plan, villages and colonies (the map itself is generated from a seed; its fairness is tested in tools/simtests) ----
    cells = {(z["col"], z["row"]) for z in docs["zones"]["zones"]}
    if cells != {(c, r) for c in range(5) for r in range(5)}:
        problems.append("zones: the 25 zones must cover every column 0-4 and row 0-4 of the 5 x 5 grid exactly once")
    preset_ids = {p["id"] for p in game_map["presets"]}
    if game_map["defaultPreset"] not in preset_ids:
        problems.append(f"map: defaultPreset '{game_map['defaultPreset']}' is not one of the presets")
    planned: dict[str, int] = {}
    for plan in game_map["resourcePlan"]:
        rid = plan["type"]
        if rid not in resources:
            problems.append(f"map: resourcePlan names unknown resource '{rid}'")
            continue
        if resource_defs[rid]["collect"] != "gather":
            problems.append(f"map: a deposit of '{rid}' makes no sense: it is {resource_defs[rid]['collect']}, not gathered from deposits")
        planned[rid] = planned.get(rid, 0) + 1
        for slot in plan["home"]:
            if slot["minDist"] > slot["maxDist"]:
                problems.append(f"map: resourcePlan '{rid}': a home slot has minDist {slot['minDist']} above maxDist {slot['maxDist']}")
        for slot in plan.get("shared", []):
            if slot["minRing"] > slot["maxRing"]:
                problems.append(f"map: resourcePlan '{rid}': a shared slot has minRing above maxRing")
    for rid in sorted(r for r in resources if resource_defs[r]["collect"] == "gather" and r not in planned):
        problems.append(f"map: no deposit of resource '{rid}' in the resourcePlan - it could never be gathered")
    for kind in ("tributeCost", "yield"):
        for e in game_map["village"][kind]:
            if e["id"] not in resources:
                problems.append(f"map: village {kind} names unknown resource '{e['id']}'")
    if not any(not b["buildable"] for b in buildings.values()):
        problems.append("buildings: no starting building (buildable: false): nobody could ever train or build")
    if not any(u["role"] == "worker" for u in units.values()):
        problems.append("units: no unit has role 'worker'")

    # ---- factions ---------------------------------------------------------------------------------------
    for fid, f in factions.items():
        cap = buildings.get(f["capitalBuilding"])
        if cap is None:
            problems.append(f"faction '{fid}': capitalBuilding '{f['capitalBuilding']}' is not a building")
        else:
            if cap["buildable"]:
                problems.append(f"faction '{fid}': capitalBuilding '{cap['id']}' must not be buildable (it is the starting building)")
            if f["workerUnit"] not in cap["trains"]:
                problems.append(f"faction '{fid}': capital '{cap['id']}' does not train its worker '{f['workerUnit']}'")
        w = units.get(f["workerUnit"])
        if w is None:
            problems.append(f"faction '{fid}': workerUnit '{f['workerUnit']}' is not a unit")
        elif w["role"] != "worker":
            problems.append(f"faction '{fid}': workerUnit '{w['id']}' does not have role 'worker'")
        for b in f["start"]["buildings"]:
            if b not in buildings:
                problems.append(f"faction '{fid}': starting building '{b}' does not exist")
        if f["capitalBuilding"] not in f["start"]["buildings"]:
            problems.append(f"faction '{fid}': the capital building is not among its starting buildings")
        for u in f["start"]["units"]:
            if u["id"] not in units:
                problems.append(f"faction '{fid}': starting unit '{u['id']}' does not exist")
        if not any(u["id"] == f["workerUnit"] for u in f["start"]["units"]):
            problems.append(f"faction '{fid}': it starts without a single worker")
    for kind, table in (("unit", units), ("building", buildings), ("technology", techs)):
        for i, rec in table.items():
            if rec.get("faction") and rec["faction"] != "any" and rec["faction"] not in factions:
                problems.append(f"{kind} '{i}': faction '{rec['faction']}' is not a faction")

    # ---- trade (phase 10) --------------------------------------------------------------------------------------
    trade = docs["trade"]
    traded = [r["id"] for r in trade["resources"]]
    problems += _dupes("trade", "tradable resource", traded)
    for r in trade["resources"]:
        if r["id"] not in resources:
            problems.append(f"trade.json: resource '{r['id']}' does not exist")
        elif resource_defs[r["id"]]["collect"] == "trade_only":
            problems.append(f"trade.json: '{r['id']}' is the currency; goods are priced in it, it cannot be traded for itself")
    if not any(r["collect"] == "trade_only" for r in resource_defs.values()):
        problems.append("trade.json: the game has no trade-only resource (the currency) to price goods in")
    seen_markets = set()
    for m in trade["markets"]:
        if m["faction"] not in factions:
            problems.append(f"trade.json: market of unknown bloc '{m['faction']}'")
        if m["faction"] in seen_markets:
            problems.append(f"trade.json: bloc '{m['faction']}' has two markets")
        seen_markets.add(m["faction"])
        b = buildings.get(m["building"])
        if b is None:
            problems.append(f"trade.json: market building '{m['building']}' does not exist")
        elif b.get("faction") not in ("any", m["faction"]):
            problems.append(f"trade.json: market building '{m['building']}' belongs to another bloc")
        if m["mode"] == "planned" and (m["impact"] or m["volatility"] or m["reversion"]):
            problems.append(f"trade.json: the planned market of '{m['faction']}' has fixed rates: impact, volatility and reversion must be 0")
        if m["mode"] == "floating" and m["dailyQuotaLots"]:
            problems.append(f"trade.json: the floating market of '{m['faction']}' has no quota")
    for f in factions:
        if f not in seen_markets:
            problems.append(f"trade.json: bloc '{f}' has no market")
    problems += _dupes("trade", "colony kind", [k["id"] for k in trade["colonyKinds"]])
    for k in trade["colonyKinds"]:
        for dm in k["demand"]:
            if dm["resource"] not in traded:
                problems.append(f"trade.json: colony kind '{k['id']}' buys '{dm['resource']}', which is not tradable")
    for c in trade["caravans"]:
        u = units.get(c["unit"])
        if u is None:
            problems.append(f"trade.json: caravan unit '{c['unit']}' does not exist")
            continue
        if u["role"] != "trader":
            problems.append(f"trade.json: caravan unit '{c['unit']}' must have the role 'trader'")
        if c["capacity"] < trade["lotSize"]:
            problems.append(f"trade.json: caravan '{c['unit']}' cannot carry one lot")
        b = buildings.get(u["trainedAt"])
        if b is None or c["unit"] not in b.get("trains", []):
            problems.append(f"trade.json: caravan '{c['unit']}' is not trained anywhere")
    for u in units.values():
        if u["role"] == "trader" and u["id"] not in {c["unit"] for c in trade["caravans"]}:
            problems.append(f"unit '{u['id']}': role 'trader' but trade.json lists no caravan for it")
    if trade["route"]["minDistance"] >= trade["route"]["maxDistance"]:
        problems.append("trade.json: route.minDistance must be below route.maxDistance")

    # ---- mission trees (phase 11) ---------------------------------------------------------------------------------
    problems += _validate_missions(d, factions, units, buildings, techs, resources, docs["zones"])

    # ---- bot personalities ---------------------------------------------------------------------------------
    roles = {u["role"] for u in units.values()}
    categories = {b["category"] for b in buildings.values()}
    bot_dir = d / "bots"
    seen_bots: set[tuple[str, str]] = set()
    bot_schema = json.loads((SCHEMAS / "bot.schema.json").read_text(encoding="utf-8"))
    for path in sorted(bot_dir.glob("*.json")) if bot_dir.exists() else []:
        try:
            bot = json.loads(path.read_text(encoding="utf-8"))
        except ValueError as exc:
            problems.append(f"bots/{path.name}: not valid JSON ({exc})"); continue
        errs = [f"bots/{path.name} {'/'.join(str(p) for p in e.absolute_path) or '(root)'}: {e.message[:140]}" for e in Draft202012Validator(bot_schema).iter_errors(bot)]
        problems += errs
        if errs:
            continue
        if bot["id"] != path.stem:
            problems.append(f"bots/{path.name}: id '{bot['id']}' must equal the file name")
        if bot["faction"] not in factions:
            problems.append(f"bots/{path.name}: faction '{bot['faction']}' is not a faction")
        seen_bots.add((bot["faction"], bot["difficulty"]))
        tree_path = d / "missions" / f"{bot['faction']}.json"
        own = {m["id"] for m in json.loads(tree_path.read_text(encoding="utf-8"))["missions"]} if tree_path.exists() else set()
        for mid in bot.get("missionPriority", []):
            if mid not in own:
                problems.append(f"bots/{path.name}: missionPriority names '{mid}', which is not a mission of the bloc's own tree")
        for t in bot["workerTargets"]:
            if t["resource"] not in resources:
                problems.append(f"bots/{path.name}: workerTargets names unknown resource '{t['resource']}'")
            elif resource_defs[t["resource"]]["collect"] == "trade_only":
                problems.append(f"bots/{path.name}: workers cannot work on trade_only resource '{t['resource']}'")
        for step in bot["structures"]:
            if step["category"] not in categories:
                problems.append(f"bots/{path.name}: structure category '{step['category']}' is not a building category")
        for share in bot["army"]:
            if share["role"] not in roles:
                problems.append(f"bots/{path.name}: army role '{share['role']}' is not a unit role")
        if "housing" not in categories:
            problems.append("buildings: no building of category 'housing' - bots could not raise their population cap")
    for fid in factions:
        for diff in ("easy", "normal", "hard"):
            if (fid, diff) not in seen_bots:
                problems.append(f"bots: faction '{fid}' has no personality for difficulty '{diff}' (bots/{fid}_{diff}.json)")

    # ---- no dependency loops -------------------------------------------------------------------
    needs: dict[str, set[str]] = {}
    for i, u in units.items():
        needs[f"unit:{i}"] = {f"building:{u['trainedAt']}"} | ({f"tech:{u['requiresTech']}"} if u["requiresTech"] else set())
    for i, b in buildings.items():
        needs[f"building:{i}"] = {f"building:{b['requiresBuilding']}"} if b["requiresBuilding"] else set()
    for i, t in techs.items():
        needs[f"tech:{i}"] = {f"building:{t['researchedAt']}"} | ({f"tech:{t['requiresTech']}"} if t["requiresTech"] else set())
    needs = {k: {x for x in v if x in needs} for k, v in needs.items()}
    cycle = _find_cycle(needs)
    if cycle:
        problems.append("dependency loop: " + " -> ".join(cycle))

    # ---- everything can be obtained ---------------------------------------------------------------
    if not cycle:
        have: set[str] = {f"building:{i}" for i, b in buildings.items() if not b["buildable"]}
        changed = True
        while changed:
            changed = False
            for node, req in needs.items():
                if node not in have and req <= have and (not node.startswith("building:") or buildings[node[9:]]["buildable"]):
                    have.add(node); changed = True
        for node in sorted(needs):
            if node not in have:
                problems.append(f"{node.replace(':', ' ')} can never be obtained (its prerequisites are unreachable from the starting buildings)")
    return problems


def main(argv: list[str]) -> int:
    d = Path(argv[1]) if len(argv) > 1 else DEFAULT_DIR
    problems = validate(d)
    if problems:
        print(f"{len(problems)} problem(s) in {d}:")
        for p in problems:
            print("  - " + p)
        return 1
    print(f"game data in {d} is valid")
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv))
