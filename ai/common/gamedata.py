"""Loads the game's balance data.

The JSON files under UnityRTS/Assets/Resources/GameData are the single source of truth:
Unity loads them at runtime and the AI stack (cost estimation, whitelists, RAG index) reads the
very same files, so the knowledge base can never drift from the real game rules.
"""
from __future__ import annotations

import json
from dataclasses import dataclass
from functools import lru_cache
from pathlib import Path

from . import config

RESOURCES = ("steel", "coal", "oil")


@dataclass(frozen=True)
class GameData:
    units: dict[str, dict]
    buildings: dict[str, dict]
    technologies: dict[str, dict]
    map: dict

    @property
    def zone_ids(self) -> list[str]:
        return [z["id"] for z in self.map["zones"]]

    @property
    def max_population(self) -> int:
        return int(self.map["maxPopulation"])

    def cost_of(self, kind: str, item_id: str) -> dict[str, int]:
        table = {"unit": self.units, "building": self.buildings, "technology": self.technologies}[kind]
        return {r: int(table[item_id]["cost"][r]) for r in RESOURCES}

    def trained_at(self, unit_id: str) -> str:
        return self.units[unit_id]["trainedAt"]


def _load(path: Path, key: str) -> dict[str, dict]:
    with open(path, encoding="utf-8") as fh:
        return {rec["id"]: rec for rec in json.load(fh)[key]}


@lru_cache(maxsize=4)
def load(data_dir: str | None = None) -> GameData:
    d = Path(data_dir) if data_dir else config.GAME_DATA_DIR
    with open(d / "map.json", encoding="utf-8") as fh:
        game_map = json.load(fh)
    return GameData(
        units=_load(d / "units.json", "units"),
        buildings=_load(d / "buildings.json", "buildings"),
        technologies=_load(d / "technologies.json", "technologies"),
        map=game_map,
    )
