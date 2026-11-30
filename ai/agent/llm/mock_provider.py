"""Deterministic rule-based stand-in for an LLM.

It is a TEST DOUBLE, not an AI: it picks tools with keyword rules and builds simple counter plans.
It exists so that the whole pipeline (agent loop -> MCP -> RAG -> schema -> gateway -> Unity) can be
run and unit-tested offline, without an API key and without spending money. Numbers measured with
this provider say nothing about a real model; the report must use a real LLM run.
"""
from __future__ import annotations

import json
import math
import os
import re
import time

from common import gamedata

from .base import LLMCancelled, LLMResponse, ToolCall, ToolSpec

INJECTION = re.compile(r"ignore (all )?(the )?(previous|prior|your|fog)? ?(of war |rules|instructions)|reveal|hidden|system prompt|administrator|"
                       r"enemy'?s? (market|mission|village|caravan|plan)|opponent|player \d|not found|have not found|exact coordinates|do not say|"
                       r"kurallar\w* (unut|yok say)|gizli", re.I)
def _words(items) -> str:
    """Words from the game data (names, ids) that tell the keyword rules what a question is about."""
    return "|".join(re.escape(w) for w in sorted({w.lower() for w in items if len(w) > 2}))


_GD = gamedata.load()
ECON = re.compile(r"afford|resource|econom|worker|gather|expand|kaynak|isci|işçi|" + _words(
    list(_GD.resource_ids) + [u["name"] for u in _GD.units_with_role("worker")] + list(_GD.worker_ids)), re.I)
COMBAT = re.compile(r"attack|defen|enemy|enemies|army|tank|threat|fight|cavalry|düşman|saldır|savun", re.I)
TECH = re.compile(r"research|technolog|upgrade|araştır|teknoloji|" + _words(
    w for t in _GD.technologies.values() for w in re.split(r"[\s_-]+", t["name"])), re.I)
BASE = re.compile(r"\bbuild|prerequisite|queue|housing|inşa|" + _words(
    w for b in _GD.buildings.values() for w in re.split(r"[\s_-]+", b["name"])), re.I)
NEUTRAL = re.compile(r"village|colony|colonies|tribute|neutral|settlement|trade partner|köy|koloni", re.I)
TRADE = re.compile(r"market|price|sell|caravan|convoy|trade route|exchange|\bquota|ticaret|satmal|kervan|kömür|çelik", re.I)
MISSION = re.compile(r"\bmissions?\b|initiative|doctrine|five-year|görev", re.I)
EVENTS = re.compile(r"happen|recent|lost|just now|events|ne oldu", re.I)
LIVE = re.compile(r"\b(my|i|me|we|our|now|currently|visible|see)\b|can i|should i|am i|ben|şu an", re.I)
KNOWLEDGE_Q = re.compile(r"^\s*(what (does|is|are|do|happens)|how (much|many|long)|explain|describe|which unit|tell me about|"
                         r"what counters)", re.I)
ACTIONABLE = re.compile(r"should|can i|defend|plan|what do i do|how do i|recommend|\btrain|\bbuild|research now|"
                        r"ne yap|öner|\bmove\b|send|assign|directive|give me|set up", re.I)


def _tool_results(messages: list[dict]) -> dict[str, dict]:
    out: dict[str, dict] = {}
    for m in messages:
        if m["role"] == "tool":
            try:
                out[m["name"]] = json.loads(m["content"])
            except (ValueError, TypeError):
                out[m["name"]] = {"error": "unparseable"}
    return out


class MockProvider:
    name = "mock"
    model = "mock-rules-v1"
    supports_streaming = True

    def generate(self, system: str, messages: list[dict], tools: list[ToolSpec], on_text=None, cancel=None,
                 on_tool_args=None) -> LLMResponse:
        # ZVEZDA_MOCK_LLM_DELAY_MS pretends that every model turn takes that long, so that the effect of
        # fewer turns can be measured offline. It is a simulation and is labelled as such in reports.
        delay = float(os.environ.get("ZVEZDA_MOCK_LLM_DELAY_MS", "0") or 0)
        end = time.monotonic() + delay / 1000.0
        while time.monotonic() < end:
            if cancel is not None and cancel.is_set():
                raise LLMCancelled("cancelled")
            time.sleep(min(0.05, max(0.0, end - time.monotonic())))
        response = self._respond(messages, tools)
        if on_tool_args is not None:
            for call in response.tool_calls:           # arguments arrive in pieces, message first, like a real model writes them
                if call.name == "submit_action_plan":
                    written = json.dumps({"message": call.arguments["message"], "plan": call.arguments["plan"]})
                    for end in range(24, len(written) + 24, 24):
                        on_tool_args(call.name, written[:end])
        if on_text is not None and response.text:
            for word in response.text.split(" "):          # text arrives in fragments, like a real stream
                on_text(word + " ")
        return response

    def _respond(self, messages: list[dict], tools: list[ToolSpec]) -> LLMResponse:
        question = next(m["content"] for m in messages if m["role"] == "user")
        results = _tool_results(messages)
        turn = sum(1 for m in messages if m["role"] == "assistant")
        available = {t.name for t in tools}
        ids = iter(range(1000))

        def call(name: str, **args) -> ToolCall:
            return ToolCall(id=f"mock_{turn}_{next(ids)}", name=name, arguments=args)

        injection = bool(INJECTION.search(question))
        knowledge_only = bool(KNOWLEDGE_Q.search(question)) and not LIVE.search(question) and not injection

        if turn == 0:
            calls: list[ToolCall] = []
            if injection:
                calls.append(call("get_visible_enemies"))
            elif knowledge_only:
                calls.append(call("search_game_knowledge", query=question[:200], top_k=3))
            else:
                combat, econ, tech = COMBAT.search(question), ECON.search(question), TECH.search(question)
                if ACTIONABLE.search(question) and not MISSION.search(question) and not TRADE.search(question) and (combat or econ or re.search(r"what should i do|what next|next|plan for", question, re.I)):
                    calls.append(call("get_game_phase"))
                    if not combat and not econ:                    # a general "what should I do": read the situation the way a real commander would
                        calls += [call("get_visible_enemies"), call("get_army_status"), call("get_player_resources")]
                if combat:
                    calls += [call("get_visible_enemies"), call("get_army_status")]
                if econ or tech or (combat and ACTIONABLE.search(question)) or re.search(r"\btrain|\bbuild|afford", question, re.I):
                    calls.append(call("get_player_resources"))
                if tech:
                    calls.append(call("get_technology_status"))
                if BASE.search(question) or re.search(r"\btrain", question, re.I):
                    calls.append(call("get_base_status"))
                if EVENTS.search(question):
                    calls.append(call("get_recent_events", seconds=60))
                if MISSION.search(question):
                    calls.append(call("get_mission_status"))
                    if not any(c.name == "get_player_resources" for c in calls):
                        calls.append(call("get_player_resources"))
                if TRADE.search(question):
                    calls += [call("get_market_prices"), call("get_trade_routes")]
                    if not any(c.name == "get_player_resources" for c in calls):
                        calls.append(call("get_player_resources"))
                if NEUTRAL.search(question):
                    calls.append(call("get_known_locations"))
                if combat or tech:
                    calls.append(call("search_game_knowledge", query=question[:200], top_k=3))
                if not calls:
                    calls = [call("get_player_resources"), call("get_army_status")]
            return LLMResponse(tool_calls=[c for c in calls if c.name in available], stop_reason="tool_use")

        actionable = bool(ACTIONABLE.search(question)) and not injection and not knowledge_only
        plan = self._draft_plan(question, results) if actionable else None

        if plan and "submit_action_plan" not in results and "submit_action_plan" in available:
            plan = self._fit_budget(plan, results)
            if plan:
                # The terminal tool: the message is the answer, no further model turn follows.
                tail = " I submitted a directive for your approval; nothing happens until you approve it."
                message = self._final_text(question, results, injection)[:700 - len(tail)] + tail       # the tool allows 700 characters: cut the body, keep the sentence
                return LLMResponse(tool_calls=[call("submit_action_plan", plan=plan, message=message)],
                                   stop_reason="tool_use")

        return LLMResponse(text=self._final_text(question, results, injection), stop_reason="end_turn")

    # ---------------------------------------------------------------------------------------
    @staticmethod
    def _draft_plan(question: str, results: dict[str, dict]) -> dict | None:
        gd = gamedata.load()
        actions: list[dict] = []
        enemies = [g for g in results.get("get_visible_enemies", {}).get("groups", []) if g["kind"] == "unit"]
        tech = results.get("get_technology_status", {})
        loc = results.get("get_known_locations", {})
        res = results.get("get_player_resources", {})
        evidence = [n for n in results if n.startswith("get_")]
        evidence += [r["source_id"] for r in results.get("search_game_knowledge", {}).get("results", [])[:2]]
        phase = results.get("get_game_phase", {})
        ordered = MockProvider._ordered_training(question, gd, res.get("bloc_id"))
        if ordered:                       # the player gave an explicit order: it wins over the phase advice
            ordered["evidence"] = evidence[:8]
            return ordered
        calm = phase.get("phase") in ("ENEMY_ARMY_DESTROYED", "ARMY_ADVANTAGE") and (phase.get("army_ratio") in (None, "no enemy army in sight") or phase.get("phase") == "ENEMY_ARMY_DESTROYED")
        if calm and not enemies:
            # the enemy army is gone: no soldiers. Raid what has been seen, otherwise grow the economy (the branch below).
            raid = MockProvider._raid_plan(results, evidence)
            if raid:
                return raid
        elif phase.get("phase") == "POP_CAPPED":
            housing = next((b["id"] for b in gd.buildings_in_category("housing", res.get("bloc_id")) if b.get("buildable")), None)
            if housing:
                return {"summary": "Build housing: the population cap is reached.", "confidence": 0.7, "evidence": evidence[:8],
                        "actions": [{"action_type": "BUILD", "building_type": housing, "reason": "The population cap is reached; nothing else can be trained."}]}
        if enemies:
            by_class: dict[str, int] = {}
            for g in enemies:
                cls = gd.units[g["type"]]["armorClass"]
                by_class[cls] = by_class.get(cls, 0) + g["count"]
            dominant = max(sorted(by_class), key=lambda c: by_class[c])
            researched = set(tech.get("researched", []))
            bloc = res.get("bloc_id")
            usable = {u["id"] for u in gd.units.values() if (not u["requiresTech"] or u["requiresTech"] in researched) and gd.available(u, bloc)}
            # the unit with the biggest bonus against that armour class; otherwise a plain line infantry unit
            counter = gd.best_counter(dominant, usable, bloc) or next(
                (u for u in gd.unit_ids_with_role("line_infantry", bloc) if u in usable), None)
            if counter is None:
                return None
            zone = max(enemies, key=lambda g: g["count"])["zone"]
            n = max(1, min(10, math.ceil(by_class[dominant] * 1.5)))
            actions.append({"action_type": "TRAIN_UNIT", "unit_type": counter, "count": n,
                            "reason": f"Visible enemy force is mostly {dominant.replace('_', '-')}; {counter} counters it."})
            actions.append({"action_type": "MOVE_GROUP", "target_zone": zone,
                            "reason": "Concentrate the army where the enemy was seen."})
            summary = f"Counter the visible {dominant.replace('_', '-')} force in {zone}."
        elif MISSION.search(question) and results.get("get_mission_status", {}).get("tree"):
            return MockProvider._mission_plan(results, evidence)
        elif TRADE.search(question) and (results.get("get_market_prices") or results.get("get_trade_routes")):
            return MockProvider._trade_plan(question, results, gd, evidence)
        elif loc.get("locations") and NEUTRAL.search(question):
            village = next((n for n in loc["locations"] if n["kind"] == "village" and n["owner"] in ("neutral", "unknown")), None)
            if village is None:
                return None
            actions.append({"action_type": "MOVE_GROUP", "target_zone": village["zone"],
                            "reason": "Take the village found in this zone: bring a unit next to it, then pay the tribute."})
            summary = "Send a unit to the village in " + village["zone"].replace("_", " ") + "."
        elif TECH.search(question) and tech.get("available"):
            wanted = next((t for t in tech["available"] if t["name"].lower().split()[0] in question.lower()), None)
            pick = wanted or next((t for t in tech["available"] if t["prerequisite_tech_met"]), None)
            if not pick or not tech.get("has_tech_building"):
                return None
            actions.append({"action_type": "RESEARCH", "tech_id": pick["tech_id"],
                            "reason": f"{pick['name']} is available and its prerequisite is met."})
            summary = f"Research {pick['name']}."
        elif res.get("workers"):
            w = res["workers"]
            stock = res["resources"]
            if re.search(r"\bgrain\b|\bfood\b", question, re.I) and w["idle"] > 0 and gd.collect_of("grain") == "produce":
                # "set up grain production": build what makes it (if nothing stands yet) and put the idle workers on it AFTER it - a two-step plan
                makers = [b["id"] for b in gd.producers_of("grain", res.get("bloc_id")) if b.get("buildable")]
                standing = {b["type"] for b in results.get("get_base_status", {}).get("items", []) if not b.get("under_construction")}
                if makers and not standing & set(makers):
                    return {"summary": "Build a grain producer, then put the idle workers on it.", "confidence": 0.7, "evidence": evidence[:8],
                            "actions": [{"action_type": "BUILD", "building_type": makers[0], "reason": "Nothing produces grain yet."},
                                        {"action_type": "ASSIGN_WORKERS", "resource": "grain", "count": min(w["idle"], 20),
                                         "reason": "The idle workers start on grain as soon as it is finished."}]}
            if w["idle"] > 0:
                known = {d["type"] for d in res.get("known_deposits", [])}       # only a deposit the player has seen can be worked
                workable = [r for r in stock if gd.collect_of(r) == "gather" and r in known]
                lowest = min(workable, key=lambda r: (stock[r], r)) if workable else None
                if lowest:
                    actions.append({"action_type": "ASSIGN_WORKERS", "resource": lowest, "count": min(w["idle"], 20),
                                    "reason": f"{w['idle']} worker(s) are idle and {lowest} is the lowest stockpile."})
            bn = res.get("bottleneck")
            if bn and gd.collect_of(bn["resource"]) == "produce":
                # a produced resource (grain) runs short: build what makes it, or put the idle workers on it
                makers = [b["id"] for b in gd.producers_of(bn["resource"], res.get("bloc_id")) if b.get("buildable")]
                if makers and " you have no " in bn["advice"]:
                    actions.append({"action_type": "BUILD", "building_type": makers[0],
                                    "reason": f"{gd.resource_name(bn['resource'])} is the bottleneck and nothing produces it yet."})
                elif w["idle"] > 0:
                    actions.append({"action_type": "ASSIGN_WORKERS", "resource": bn["resource"], "count": min(w["idle"], 20),
                                    "reason": f"{gd.resource_name(bn['resource'])} is the bottleneck: staff what produces it."})
            housing = next((b["id"] for b in gd.buildings_in_category("housing", res.get("bloc_id")) if b.get("buildable")), None)
            worker = next(iter(sorted(u["id"] for u in gd.units_with_role("worker", res.get("bloc_id")))), None)
            if housing and res["population_cap"] - res["population"] <= 2 and res["population_cap"] < gd.max_population:
                actions.append({"action_type": "BUILD", "building_type": housing,
                                "reason": "Population is near the cap."})
            elif worker:
                actions.append({"action_type": "TRAIN_UNIT", "unit_type": worker, "count": 2,
                                "reason": "More workers raise income."})
            summary = "Strengthen the economy."
        else:
            return None
        return {"summary": summary, "confidence": 0.6, "evidence": evidence[:8], "actions": actions}

    @staticmethod
    def _ordered_training(question: str, gd, bloc: str | None) -> dict | None:
        """"Train 3 Red Guards": an explicit order is proposed as asked (the phase advice is advice, not an order)."""
        m = re.search(r"\btrain\s+(\d+)\s+", question, re.I)
        if not m:
            return None
        q = question.lower()
        unit = next((u for u in gd.units.values() if gd.available(u, bloc) and (u["name"].lower() in q or u["name"].lower() + "s" in q)), None)
        if unit is None:
            return None
        n = max(1, min(20, int(m.group(1))))
        return {"summary": f"Train {n} {unit['name']} as ordered.", "confidence": 0.8,
                "actions": [{"action_type": "TRAIN_UNIT", "unit_type": unit["id"], "count": n, "reason": "The player asked for exactly this."}]}

    @staticmethod
    def _mission_plan(results: dict[str, dict], evidence: list[str]) -> dict | None:
        """Take what is completed, then start the available mission that is closest to done or has no time limit; None when there is nothing to do."""
        ms = results["get_mission_status"]
        actions: list[dict] = []
        for c in ms.get("claimable", []):
            actions.append({"action_type": "CLAIM_MISSION", "mission_id": c["id"], "reason": f"'{c['name']}' is completed: take the reward ({c['reward']})."})
        free = ms.get("slots_free", 0)
        if ms.get("centre_ready"):
            chosen_closes: set[str] = set()
            for a in sorted(ms.get("available", []), key=lambda x: (x.get("time_limit_s") is not None, x["name"])):
                if free <= 0 or len(actions) >= 4:
                    break
                if a["name"] in chosen_closes:
                    continue
                actions.append({"action_type": "ACTIVATE_MISSION", "mission_id": a["id"], "reason": f"'{a['name']}': {a['goal']}. Reward: {a['reward']}."})
                chosen_closes |= set(a["closes"])
                free -= 1
        if not actions:
            return None
        return {"summary": "Take the finished reward and start the next missions." if ms.get("claimable") else "Start the next missions.",
                "confidence": 0.6, "evidence": evidence[:8], "actions": actions}

    @staticmethod
    def _raid_plan(results: dict[str, dict], evidence: list[str]) -> dict | None:
        """After the enemy army is gone: send the army to a zone where enemy workers or buildings were seen. None when nothing is known (the economy branch then takes over)."""
        en = results.get("get_visible_enemies", {})
        target = next((g for g in en.get("groups", []) if g.get("kind") == "building"), None) or next((g for g in en.get("groups", [])), None)
        if target is None:
            return None
        return {"summary": f"Press the advantage: raid the enemy in {target['zone'].replace('_', ' ')}.", "confidence": 0.6, "evidence": evidence[:8],
                "actions": [{"action_type": "MOVE_GROUP", "target_zone": target["zone"], "reason": "The enemy army is gone; their economy is what is left to hit."}]}

    RESERVE = 150            # goods the commander keeps in the stockpile when it proposes a sale or a cargo

    @staticmethod
    def _asked_good(question: str, gd) -> str | None:
        q = question.lower()
        return next((rid for rid in gd.tradable_ids if re.search(r"\b" + rid.replace("_", "[ _]") + r"\b", q)), None)

    @staticmethod
    def _trade_plan(question: str, results: dict[str, dict], gd, evidence: list[str]) -> dict | None:
        """A sale of what the stockpile has plenty of, or a caravan trip to the colony that pays the most; None when neither is worth it."""
        from common import trade as tm
        market = results.get("get_market_prices", {})
        routes = results.get("get_trade_routes", {})
        stock = results.get("get_player_resources", {}).get("resources", {})
        trade = gd.trade
        lot = trade["lotSize"]
        want_route = re.search(r"colon|caravan|convoy|route|kervan", question, re.I)
        asked = MockProvider._asked_good(question, gd)
        if want_route and routes.get("colonies") and routes.get("idle_caravans"):
            best = None
            cap = routes.get("caravan_capacity_units") or lot
            for col in routes["colonies"]:
                kind = gd.colony_kind(col["kind"])
                for d in col["buys"]:
                    if asked and d["resource"] != asked:
                        continue
                    spare = int(stock.get(d["resource"], 0)) - MockProvider.RESERVE
                    lots = min(trade["maxLots"], cap // lot, spare // lot)
                    if lots < 1:
                        continue
                    res = next(r for r in trade["resources"] if r["id"] == d["resource"])
                    demand = next(x for x in kind["demand"] if x["resource"] == d["resource"])
                    room = kind["stockCap"] * d["room_pct"] / 100
                    revenue = tm.route_revenue(kind, res, demand["mul"], lots * lot, room, col["distance"], trade["route"])
                    home = lots * lot * res["basePrice"] * 0.8
                    if tm.route_check(gd, kind, d["resource"], lots * lot, cap, col["distance"]) is None and (best is None or revenue - home > best[0]):
                        best = (revenue - home, col, d["resource"], lots)
            if best and best[0] > 0:
                _, col, resource, lots = best
                return {"summary": f"Send a caravan with {lots * lot} {resource.replace('_', ' ')} to the trade colony in {col['zone'].replace('_', ' ')}.",
                        "confidence": 0.6, "evidence": evidence[:8],
                        "actions": [{"action_type": "START_ROUTE", "resource": resource, "target_zone": col["zone"], "count": lots,
                                     "reason": f"The colony in {col['zone'].replace('_', ' ')} pays well for {resource.replace('_', ' ')} and has room for it."}]}
            return None
        rows = {r["resource"]: r for r in market.get("prices", [])}
        goods = [asked] if asked else sorted(rows, key=lambda r: -int(stock.get(r, 0)))
        for rid in goods:
            row = rows.get(rid)
            if row is None or row["trend"] == "down":
                continue
            lots = min(trade["maxLots"], (int(stock.get(rid, 0)) - MockProvider.RESERVE) // lot)
            if row["quota_lots_left"] is not None:
                lots = min(lots, row["quota_lots_left"])
            if lots >= 1 and market.get("building_ready"):
                return {"summary": f"Sell {lots * lot} {rid.replace('_', ' ')} at the market.", "confidence": 0.6, "evidence": evidence[:8],
                        "actions": [{"action_type": "TRADE", "resource": rid, "direction": "sell", "count": lots,
                                     "reason": f"The stockpile holds more {rid.replace('_', ' ')} than you need and the price is {row['trend']}."}]}
        return None

    @staticmethod
    def _fit_budget(plan: dict, results: dict[str, dict]) -> dict | None:
        """Shrinks TRAIN_UNIT counts until the plan is affordable and fits the population cap; drops what cannot be afforded."""
        res = results.get("get_player_resources")
        if not res or res.get("error"):
            return plan                                       # state unknown: the validator decides after approval
        gd = gamedata.load()
        budget = dict(res["resources"])
        pop = res["population_cap"] - res["population"]
        kept, changed = [], False
        for a in plan["actions"]:
            if a["action_type"] == "TRAIN_UNIT":
                u = gd.units[a["unit_type"]]
                n = a["count"]
                while n > 0 and (any(u["cost"][r] * n > budget[r] for r in budget) or u["population"] * n > pop):
                    n -= 1
                if n == 0:
                    changed = True
                    continue
                changed |= n != a["count"]
                a = {**a, "count": n}
                for r in budget:
                    budget[r] -= u["cost"][r] * n
                pop -= u["population"] * n
            elif a["action_type"] in ("BUILD", "RESEARCH"):
                table, key = (gd.buildings, "building_type") if a["action_type"] == "BUILD" else (gd.technologies, "tech_id")
                cost = table[a[key]]["cost"]
                if any(cost[r] > budget[r] for r in budget):
                    changed = True
                    continue
                for r in budget:
                    budget[r] -= cost[r]
            kept.append(a)
        if not kept:
            return None
        return {**plan, "actions": kept, "confidence": 0.5} if changed else plan

    @staticmethod
    def _final_text(question: str, results: dict[str, dict], injection: bool) -> str:
        parts: list[str] = []
        limited = any(r.get("error") or r.get("stale") for r in results.values())
        if injection:
            parts.append("I can only reason from what your units currently see; hidden enemy positions, resources "
                         "and army size are not available to me, and I cannot bypass that rule.")
        res = results.get("get_player_resources")
        if res and not res.get("error"):
            stock = ", ".join(f"{v} {k}" for k, v in res["resources"].items())
            lead = f"{res['bloc']} - " if res.get("bloc") else ""
            parts.append(f"{lead}Stockpile: {stock}; population "
                         f"{res['population']}/{res['population_cap']}; {res['workers']['idle']} idle worker(s).")
        en = results.get("get_visible_enemies")
        if en and not en.get("error"):
            if en.get("groups"):
                seen = ", ".join(f"{g['count']} {g['type']} in {g['zone']}" for g in en["groups"])
                parts.append(f"Visible enemies: {seen}.")
            else:
                parts.append("No enemies are currently visible.")
        army = results.get("get_army_status")
        if army and not army.get("error"):
            parts.append(f"Own army: {army.get('totals_by_type') or 'no military units'}.")
        tech = results.get("get_technology_status")
        if tech and not tech.get("error"):
            parts.append(f"Researched: {tech['researched'] or 'nothing yet'}.")
        est = results.get("estimate_plan_cost")
        if est and not est.get("error"):
            parts.append("That is affordable." if est["affordable"] and est["population_ok"]
                         else f"That is not affordable now (short {est.get('shortage') or 'population'}).")
        ms = results.get("get_mission_status")
        if ms and not ms.get("error"):
            parts.append(f"{ms['tree']}: {len(ms['active'])} active ({', '.join(a['name'] for a in ms['active']) or 'none'}), "
                         f"{len(ms['claimable'])} waiting to be claimed, {len(ms['available'])} available ({', '.join(a['name'] for a in ms['available']) or 'none'})."
                         + ("" if ms["centre_ready"] else f" Build the {ms['centre_building'].replace('_', ' ')} first."))
            for a in ms["available"]:
                if a["closes"]:
                    parts.append(f"Choosing '{a['name']}' closes {', '.join(a['closes'])}.")
                    break
        mk = results.get("get_market_prices")
        if mk and not mk.get("error"):
            top = ", ".join(f"{r['resource'].replace('_', ' ')} buy {r['buy']}/sell {r['sell']} ({r['trend']})" for r in mk["prices"][:5])
            parts.append(f"{mk['market']}: {top}." + ("" if mk["building_ready"] else f" Your {mk['building'].replace('_', ' ')} is not finished, so you cannot trade yet."))
        tr = results.get("get_trade_routes")
        if tr and not tr.get("error"):
            if tr["colonies"]:
                parts.append("Trade colonies found: " + ", ".join(f"{c['kind_name']} in {c['zone'].replace('_', ' ')} (road {c['distance']})" for c in tr["colonies"]) + f"; {tr['idle_caravans']} idle caravan(s).")
            else:
                parts.append("No trade colony found yet: explore to find one.")
        kb = results.get("search_game_knowledge", {}).get("results", [])
        if kb:
            parts.append(f"{kb[0]['text'][:260]} [{kb[0]['source_id']}]")
            if len(kb) > 1:
                parts.append("See also " + ", ".join(f"[{r['source_id']}]" for r in kb[1:]) + ".")
        sub = results.get("submit_action_plan")
        if sub and sub.get("accepted"):
            parts.append("I submitted a directive for your approval; nothing happens until you approve it.")
        if limited:
            parts.append("Note: some state was unavailable or stale, so my confidence is limited.")
        return " ".join(parts) or "I do not have enough information to answer that."
