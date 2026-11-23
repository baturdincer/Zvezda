"""Helpers for reading the wire format of the safe snapshot (resource lists) as plain dictionaries."""
from __future__ import annotations


def stock(snapshot: dict) -> dict[str, int]:
    """{resource_id: amount} from snapshot["resources"] = [{"id", "amount"}]."""
    return {e["id"]: int(e["amount"]) for e in snapshot["resources"]}


def assigned(snapshot: dict) -> dict[str, int]:
    """{resource_id: workers gathering it} from snapshot["workers"]["on_resource"]."""
    return {e["id"]: int(e["amount"]) for e in snapshot["workers"].get("on_resource", [])}
