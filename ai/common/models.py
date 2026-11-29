"""Typed model of the visibility-filtered snapshot Unity sends to the AI gateway.

Security notes
--------------
* `extra="forbid"` everywhere: a buggy or tampered client cannot smuggle additional fields such
  as hidden enemy positions into the store - the request is rejected with HTTP 422 instead.
* Every identifier is checked against the game-data whitelist.
* There is deliberately NO field for the opponent's resources, technology, population or for
  entities outside the player's current vision. Hidden state has no place to live in this model.
"""
from __future__ import annotations

from typing import Literal

from pydantic import BaseModel, ConfigDict, Field, field_validator, model_validator

from . import gamedata


class _Strict(BaseModel):
    model_config = ConfigDict(extra="forbid")


class ResourceAmount(_Strict):
    """One resource and how much of it: the id is checked against resources.json, so a new resource needs no code."""
    id: str = Field(min_length=1, max_length=32)
    amount: int = Field(ge=0, le=1_000_000)


class WorkerSummary(_Strict):
    total: int = Field(ge=0, le=200)
    idle: int = Field(ge=0, le=200)
    building: int = Field(ge=0, le=200)
    on_resource: list[ResourceAmount] = Field(default_factory=list, max_length=16)   # workers gathering each resource


class UnitGroup(_Strict):
    type: str
    count: int = Field(ge=1, le=500)
    zone: str
    avg_hp_pct: int = Field(ge=0, le=100)


class QueueItem(_Strict):
    unit_type: str
    count: int = Field(ge=1, le=100)


class OwnBuilding(_Strict):
    type: str
    zone: str
    hp_pct: int = Field(ge=0, le=100)
    under_construction: bool = False
    queue: list[QueueItem] = Field(default_factory=list, max_length=16)
    researching: str = ""


class VisibleEnemy(_Strict):
    kind: Literal["unit", "building"]
    type: str
    count: int = Field(ge=1, le=500)
    zone: str
    avg_hp_pct: int = Field(ge=0, le=100)


class VisibleResource(_Strict):
    type: str
    zone: str
    remaining: int = Field(ge=0)


class VisibleNeutral(_Strict):
    """A neutral village or trade colony the player has FOUND (never one in the fog): how many in a zone and in whose hands, as far as can be told.
    There is deliberately no position and no player index: a zone is all the AI ever learns, and an enemy owner is just 'enemy'."""
    kind: Literal["village", "trade_colony"]
    zone: str
    owner: Literal["neutral", "yours", "enemy", "unknown"]
    count: int = Field(ge=1, le=24)


class MarketRow(_Strict):
    """The price of one good at the player's own market. Prices are public information (the market is shared), so nothing here is fogged."""
    resource: str
    buy_price: float = Field(ge=0, le=1000)       # currency per unit a buyer pays now (spread and commission included)
    sell_price: float = Field(ge=0, le=1000)      # currency per unit a seller gets now
    trend: Literal["up", "down", "flat"]
    quota_left: int | None = Field(default=None, ge=0, le=1000)    # lots left today at a planned market; None = no quota (Unity sends -1: JsonUtility has no null)

    @field_validator("quota_left", mode="before")
    @classmethod
    def _minus_one_is_none(cls, v):
        return None if v == -1 else v


class MarketInfo(_Strict):
    mode: Literal["planned", "floating"]
    lot_size: int = Field(ge=1, le=1000)
    max_lots: int = Field(ge=1, le=100)
    commission_pct: int = Field(ge=0, le=100)
    building_ready: bool                           # the market building (Railway Depot / Stock Exchange) is finished
    rows: list[MarketRow] = Field(max_length=16)


class ColonyDemand(_Strict):
    resource: str
    price_per_unit: float = Field(ge=0, le=1000)   # what the colony pays for one unit now, before the distance bonus
    room_pct: int = Field(ge=0, le=100)            # how much more it will take at a good price (100 = hungry, 0 = full)


class KnownColony(_Strict):
    """A trade colony the player has FOUND (never one in the fog). `distance` is the road length from the player's nearest depot."""
    kind: str
    zone: str
    distance: int = Field(ge=0, le=1000)
    buys: list[ColonyDemand] = Field(max_length=8)


class OwnCaravan(_Strict):
    """One of the player's own trade caravans (own units are always known to their owner)."""
    unit_type: str
    state: Literal["idle", "outbound", "selling", "returning"]
    resource: str = ""
    amount: int = Field(default=0, ge=0, le=10_000)
    colony_zone: str = ""
    proceeds: int = Field(default=0, ge=0, le=100_000)
    hp_pct: int = Field(ge=0, le=100)


class MissionEntry(_Strict):
    """The player's OWN state of one mission of their own bloc's tree. There is deliberately no entry for anybody else's tree."""
    id: str = Field(min_length=1, max_length=32)
    status: Literal["locked", "available", "active", "completed", "claimed", "failed", "excluded"]
    progress: int = Field(ge=0, le=100_000)
    time_left: int = Field(default=-1, ge=-1, le=7200)        # seconds left of a time limit; -1 = none


class ResearchInProgress(_Strict):
    tech: str
    progress_pct: int = Field(ge=0, le=100)


class RecentEvent(_Strict):
    type: Literal[
        "UNDER_ATTACK", "UNIT_LOST", "BUILDING_LOST", "ENEMY_SPOTTED", "UNIT_TRAINED",
        "BUILDING_COMPLETED", "RESEARCH_COMPLETED", "RESOURCE_DEPLETED", "COMMAND_REJECTED",
        "TRADE_MARKET", "TRADE_ROUTE", "CARAVAN_LOST", "MISSION_COMPLETED", "MISSION_FAILED", "MISSION_CLAIMED",
    ]
    zone: str = ""
    seconds_ago: float = Field(ge=0, le=36_000)
    detail: str = Field(default="", max_length=120)


class AiSafeSnapshot(_Strict):
    match_id: str = Field(min_length=1, max_length=64)
    player_index: int = Field(ge=0, le=7)
    # The player's OWN bloc. There is deliberately no field for the opponent's bloc: it is hidden information until
    # the opponent is seen, and nothing in the game reveals it yet.
    faction: str = Field(min_length=1, max_length=32)
    game_time: float = Field(ge=0)
    resources: list[ResourceAmount] = Field(max_length=16)
    population: int = Field(ge=0, le=500)
    population_cap: int = Field(ge=0, le=500)
    workers: WorkerSummary
    own_units: list[UnitGroup] = Field(default_factory=list, max_length=200)
    own_buildings: list[OwnBuilding] = Field(default_factory=list, max_length=100)
    visible_enemies: list[VisibleEnemy] = Field(default_factory=list, max_length=200)
    visible_resources: list[VisibleResource] = Field(default_factory=list, max_length=100)
    visible_neutrals: list[VisibleNeutral] = Field(default_factory=list, max_length=64)
    # trade (phase 10): the market of the player's own bloc, the trade colonies found so far, and the player's own caravans
    market: MarketInfo | None = None
    trade_colonies: list[KnownColony] = Field(default_factory=list, max_length=16)
    caravans: list[OwnCaravan] = Field(default_factory=list, max_length=60)
    # two fog-safe facts the game keeps for the player (phase 13): enemy units or buildings THIS player destroyed in the last two minutes, and seconds since an enemy soldier was last in
    # sight (-1: never). They let the gateway work out the phase of the game (common/phase.py) without being told anything hidden.
    enemy_kills_recent: int = Field(default=0, ge=0, le=500)
    seconds_since_enemy_seen: int = Field(default=-1, ge=-1, le=36_000)
    # the player's own mission tree state (phase 11)
    missions: list[MissionEntry] = Field(default_factory=list, max_length=24)
    researched_tech: list[str] = Field(default_factory=list, max_length=256)
    researching: list[ResearchInProgress] = Field(default_factory=list, max_length=8)
    recent_events: list[RecentEvent] = Field(default_factory=list, max_length=60)
    explored_zones: list[str] = Field(default_factory=list, max_length=64)
    # Estimated income per minute for each resource (the game computes it from the player's own workers, farms and routes).
    income_per_min: list[ResourceAmount] = Field(default_factory=list, max_length=16)

    @model_validator(mode="after")
    def _whitelist_ids(self) -> "AiSafeSnapshot":
        gd = gamedata.load()
        zones = set(gd.zone_ids)

        def zone_ok(z: str, allow_empty: bool = False) -> None:
            if not (z in zones or (allow_empty and z == "")):
                raise ValueError(f"unknown zone '{z}'")

        if self.faction not in gd.faction_ids:
            raise ValueError(f"unknown faction '{self.faction}'")
        resource_ids = list(gd.resource_ids)
        if sorted(e.id for e in self.resources) != sorted(resource_ids):
            raise ValueError(f"resources must list each of {resource_ids} exactly once")
        for e in self.workers.on_resource:
            if e.id not in resource_ids:
                raise ValueError(f"unknown resource '{e.id}'")
        if len({e.id for e in self.income_per_min}) != len(self.income_per_min) or any(e.id not in resource_ids for e in self.income_per_min):
            raise ValueError("income_per_min must name each known resource at most once")
        if len({e.id for e in self.workers.on_resource}) != len(self.workers.on_resource):
            raise ValueError("duplicate resource in workers.on_resource")
        for r in self.visible_resources:
            if r.type not in resource_ids:
                raise ValueError(f"unknown resource '{r.type}'")
        for g in self.own_units:
            if g.type not in gd.units:
                raise ValueError(f"unknown unit type '{g.type}'")
            zone_ok(g.zone)
        for b in self.own_buildings:
            if b.type not in gd.buildings:
                raise ValueError(f"unknown building type '{b.type}'")
            zone_ok(b.zone)
            for q in b.queue:
                if q.unit_type not in gd.units:
                    raise ValueError(f"unknown unit type '{q.unit_type}'")
            if b.researching and b.researching not in gd.technologies:
                raise ValueError(f"unknown technology '{b.researching}'")
        for e in self.visible_enemies:
            table = gd.units if e.kind == "unit" else gd.buildings
            if e.type not in table:
                raise ValueError(f"unknown enemy type '{e.type}'")
            zone_ok(e.zone)
        for r in self.visible_resources:
            zone_ok(r.zone)
        for n in self.visible_neutrals:
            zone_ok(n.zone)
            if n.zone not in self.explored_zones:      # defence in depth: Unity only reports places it has seen, which makes their zone explored
                raise ValueError(f"neutral settlement reported in zone '{n.zone}', which the player has not explored")
        tradable = set(gd.tradable_ids)
        if self.market is not None:
            for row in self.market.rows:
                if row.resource not in tradable:
                    raise ValueError(f"market row for '{row.resource}', which cannot be traded")
        for col in self.trade_colonies:
            zone_ok(col.zone)
            if col.zone not in self.explored_zones:      # defence in depth: a colony is only reported once its ground has been seen
                raise ValueError(f"trade colony reported in zone '{col.zone}', which the player has not explored")
            if gd.colony_kind(col.kind) is None:
                raise ValueError(f"unknown colony kind '{col.kind}'")
            for d in col.buys:
                if d.resource not in tradable:
                    raise ValueError(f"colony buys '{d.resource}', which cannot be traded")
        for c in self.caravans:
            if c.unit_type not in gd.caravan_unit_ids:
                raise ValueError(f"unknown caravan unit '{c.unit_type}'")
            if c.resource and c.resource not in tradable:
                raise ValueError(f"unknown cargo '{c.resource}'")
            zone_ok(c.colony_zone, allow_empty=True)
        tree = gd.mission_tree(self.faction)
        own_ids = {x["id"] for x in tree["missions"]} if tree else set()
        if len({e.id for e in self.missions}) != len(self.missions):
            raise ValueError("duplicate mission in the snapshot")
        for e in self.missions:
            if e.id not in own_ids:          # another bloc's mission (or an invented one) has no place here
                raise ValueError(f"mission '{e.id}' is not in the tree of the player's own bloc")
        for t in self.researched_tech:
            if t not in gd.technologies:
                raise ValueError(f"unknown technology '{t}'")
        for t in self.researching:
            if t.tech not in gd.technologies:
                raise ValueError(f"unknown technology '{t.tech}'")
        for ev in self.recent_events:
            zone_ok(ev.zone, allow_empty=True)
        for z in self.explored_zones:
            zone_ok(z)
        return self
