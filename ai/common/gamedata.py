"""Loads the game's balance data.

The JSON files under UnityRTS/Assets/Resources/GameData are the single source of truth:
Unity loads them at runtime and the AI stack (cost estimation, whitelists, contract, RAG index) reads the
very same files, so the knowledge base can never drift from the real game rules.

Format notes (shared with the Unity loader):
  * resources.json lists the resources (their order is their index in the game). Nothing in the code names one.
  * a cost is a sparse list [{"id": "<resource>", "amount": 50}] - JsonUtility cannot read dictionaries, and unlike a
    positional array it does not change meaning when a resource is added.
  * here a cost is normalised to {resource_id: amount} for every resource (zero-filled).
"""
from __future__ import annotations

import json
from dataclasses import dataclass
from functools import lru_cache
from pathlib import Path

from . import config


@dataclass(frozen=True)
class GameData:
    resources: tuple[dict, ...]
    factions: tuple[dict, ...]
    units: dict[str, dict]
    buildings: dict[str, dict]
    technologies: dict[str, dict]
    map: dict
    trade: dict
    missions: dict

    @property
    def resource_ids(self) -> tuple[str, ...]:
        return tuple(r["id"] for r in self.resources)

    def collect_of(self, resource_id: str) -> str:
        return next(r["collect"] for r in self.resources if r["id"] == resource_id)

    @property
    def workable_resource_ids(self) -> tuple[str, ...]:
        """Resources workers can be put to work on: gathered from deposits or produced by a building (not trade-only)."""
        return tuple(r["id"] for r in self.resources if r["collect"] != "trade_only")

    @staticmethod
    def available(record: dict, faction: str | None) -> bool:
        """Content marked 'any' (the default) is for every bloc, otherwise for the one named; an unknown bloc (None) filters nothing.
        Mirrors Rules.IsAvailable in Sim/Rules.cs."""
        f = record.get("faction", "any")
        return f == "any" or faction is None or f == faction

    def producers_of(self, resource_id: str, faction: str | None = None) -> list[dict]:
        """Buildings that produce a resource (farms for grain, a tax office for currency), those of the bloc only when it is given."""
        return [b for b in self.buildings.values()
                if any(p["resource"] == resource_id for p in b.get("produces", [])) and self.available(b, faction)]

    # ---- trade (phase 10) -----------------------------------------------------------------
    @property
    def tradable_ids(self) -> list[str]:
        """The resources that can be bought and sold (trade.json); the currency is what they are priced in."""
        return [r["id"] for r in self.trade["resources"]]

    def market_of(self, faction: str | None) -> dict | None:
        return next((m for m in self.trade["markets"] if m["faction"] == faction), None)

    def colony_kind(self, kind_id: str) -> dict | None:
        return next((k for k in self.trade["colonyKinds"] if k["id"] == kind_id), None)

    @property
    def caravan_unit_ids(self) -> set[str]:
        return {c["unit"] for c in self.trade["caravans"]}

    def caravan_of(self, unit_id: str) -> dict | None:
        return next((c for c in self.trade["caravans"] if c["unit"] == unit_id), None)

    # ---- missions (phase 11) ----------------------------------------------------------------
    def mission_tree(self, faction: str | None) -> dict | None:
        """The mission tree file ({tree, missions}) of a bloc, or None."""
        return self.missions.get(faction) if faction else None

    @property
    def mission_ids(self) -> list[str]:
        return [m["id"] for t in self.missions.values() for m in t["missions"]]

    def mission(self, mission_id: str) -> tuple[dict, dict] | None:
        """(tree, mission) for an id of any bloc."""
        for t in self.missions.values():
            for m in t["missions"]:
                if m["id"] == mission_id:
                    return t, m
        return None

    def resource_name(self, resource_id: str) -> str:
        return next(r["name"] for r in self.resources if r["id"] == resource_id)

    @property
    def faction_ids(self) -> tuple[str, ...]:
        return tuple(f["id"] for f in self.factions)

    def faction(self, faction_id: str | None) -> dict | None:
        return next((f for f in self.factions if f["id"] == faction_id), None)

    @property
    def zone_ids(self) -> list[str]:
        return [z["id"] for z in self.map["zones"]]

    @property
    def max_population(self) -> int:
        return int(self.map["maxPopulation"])

    @property
    def starting_resources(self) -> dict[str, int]:
        return {r["id"]: int(r["startingAmount"]) for r in self.resources}

    def table(self, kind: str) -> dict[str, dict]:
        return {"unit": self.units, "building": self.buildings, "technology": self.technologies}[kind]

    def cost_of(self, kind: str, item_id: str) -> dict[str, int]:
        return dict(self.table(kind)[item_id]["cost"])

    def trained_at(self, unit_id: str) -> str:
        return self.units[unit_id]["trainedAt"]

    # ---- roles instead of names -------------------------------------------------------------
    def units_with_role(self, role: str, faction: str | None = None) -> list[dict]:
        return [u for u in self.units.values() if u.get("role") == role and self.available(u, faction)]

    def unit_ids_with_role(self, role: str, faction: str | None = None) -> list[str]:
        return [u["id"] for u in self.units_with_role(role, faction)]

    @property
    def worker_ids(self) -> set[str]:
        return {u["id"] for u in self.units.values() if u.get("role") == "worker"}

    def buildings_in_category(self, category: str, faction: str | None = None) -> list[dict]:
        return [b for b in self.buildings.values() if b.get("category") == category and self.available(b, faction)]

    def best_counter(self, armor_class: str, available: set[str] | None = None, faction: str | None = None) -> str | None:
        """The (non-worker) unit that deals the most bonus damage to an armour class, ties by lower total cost.
        Derived from the data, so a new unit with a matching bonus is picked without touching any code."""
        best: tuple[float, int, str] | None = None
        for u in self.units.values():
            if u.get("role") == "worker" or (available is not None and u["id"] not in available) or not self.available(u, faction):
                continue
            mult = max((b["multiplier"] for b in u.get("bonuses", []) if b["vs"] == armor_class), default=0.0)
            if mult <= 1.0:
                continue
            key = (-mult, sum(u["cost"].values()), u["id"])
            if best is None or key < best:
                best = key
        return best[2] if best else None


def normalise_cost(raw, resource_ids: tuple[str, ...], where: str) -> dict[str, int]:
    out = {r: 0 for r in resource_ids}
    for entry in raw or []:
        rid = entry["id"]
        if rid not in out:
            raise ValueError(f"{where}: cost names unknown resource '{rid}'")
        out[rid] += int(entry["amount"])
    return out


def _load(path: Path, key: str, resource_ids: tuple[str, ...]) -> dict[str, dict]:
    with open(path, encoding="utf-8") as fh:
        records = json.load(fh)[key]
    out = {}
    for rec in records:
        rec = dict(rec)
        rec["cost"] = normalise_cost(rec.get("cost"), resource_ids, f"{path.name}:{rec['id']}")
        out[rec["id"]] = rec
    return out


def _zones(game_map: dict, named: list[dict]) -> list[dict]:
    """The 5 x 5 zone grid (zones.json) laid over the default preset: what the generated map's zones are, whatever the seed."""
    preset = next(p for p in game_map["presets"] if p["id"] == game_map["defaultPreset"])
    cell, half = preset["size"] / 5.0, preset["size"] / 2.0
    return [{"id": z["id"], "name": z["name"], "col": z["col"], "row": z["row"], "centerX": round(-half + cell * (z["col"] + 0.5), 1),
             "centerZ": round(-half + cell * (z["row"] + 0.5), 1), "halfSize": round(cell / 2, 1)}
            for z in sorted(named, key=lambda z: (z["row"], z["col"]))]


@lru_cache(maxsize=8)
def load(data_dir: str | None = None) -> GameData:
    d = Path(data_dir) if data_dir else config.GAME_DATA_DIR
    with open(d / "resources.json", encoding="utf-8") as fh:
        resources = tuple(json.load(fh)["resources"])
    ids = tuple(r["id"] for r in resources)
    with open(d / "factions.json", encoding="utf-8") as fh:
        factions = tuple(json.load(fh)["factions"])
    with open(d / "map.json", encoding="utf-8") as fh:
        game_map = json.load(fh)
    with open(d / "zones.json", encoding="utf-8") as fh:
        game_map["zones"] = _zones(game_map, json.load(fh)["zones"])
    with open(d / "trade.json", encoding="utf-8") as fh:
        trade = json.load(fh)
    missions = {}
    for path in sorted((d / "missions").glob("*.json")):
        with open(path, encoding="utf-8") as fh:
            doc = json.load(fh)
        missions[doc["tree"]["faction"]] = doc
    return GameData(
        resources=resources,
        factions=factions,
        units=_load(d / "units.json", "units", ids),
        buildings=_load(d / "buildings.json", "buildings", ids),
        technologies=_load(d / "technologies.json", "technologies", ids),
        map=game_map,
        trade=trade,
        missions=missions,
    )

