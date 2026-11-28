"""ActionPlan schema validation (structure only - gameplay legality lives in rules.py / Unity)."""
from __future__ import annotations

import json
from functools import lru_cache

from jsonschema import Draft202012Validator

from . import config

ACTION_TYPES = ("TRAIN_UNIT", "BUILD", "MOVE_GROUP", "RESEARCH", "ASSIGN_WORKERS", "TRADE", "START_ROUTE", "ACTIVATE_MISSION", "CLAIM_MISSION")


@lru_cache(maxsize=1)
def schema() -> dict:
    with open(config.SCHEMA_PATH, encoding="utf-8") as fh:
        return json.load(fh)


@lru_cache(maxsize=1)
def _validator() -> Draft202012Validator:
    return Draft202012Validator(schema())


_ESCAPES = {"n": "\n", "t": "\t", "r": "\r", "b": "\b", "f": "\f", '"': '"', "\\": "\\", "/": "/"}


def partial_json_string(buffer: str, key: str) -> str | None:
    """The text of the string value of `key` in a JSON object that is still being written (the arguments of a tool
    call that is streaming in), or None if that value has not started yet. Escapes are decoded; an escape that is cut
    in half at the end of the buffer is left for the next call. Used to show the `message` of submit_action_plan to
    the player while the plan after it is still being generated."""
    import re
    m = re.search(r'"' + re.escape(key) + r'"\s*:\s*"', buffer)
    if not m:
        return None
    out: list[str] = []
    i = m.end()
    while i < len(buffer):
        c = buffer[i]
        if c == '"':
            break
        if c == "\\":
            if i + 1 >= len(buffer):
                break
            n = buffer[i + 1]
            if n == "u":
                if i + 6 > len(buffer):
                    break
                try:
                    out.append(chr(int(buffer[i + 2:i + 6], 16)))
                except ValueError:
                    break
                i += 6
                continue
            out.append(_ESCAPES.get(n, n))
            i += 2
            continue
        out.append(c)
        i += 1
    return "".join(out)


def model_schema() -> dict:
    """The ActionPlan schema as shown to the model: the same enums and limits, but flat (one action object with the
    optional fields instead of a five-way oneOf) and without titles and descriptions - about a quarter of the size.
    Only schema() validates; this one just tells the model what a plan looks like, and a plan that is valid here
    but not there is rejected with a readable error that the model can fix."""
    d = schema()["$defs"]
    return {
        "type": "object", "required": ["summary", "confidence", "actions"], "additionalProperties": False,
        "properties": {
            "summary": {"type": "string", "maxLength": 400},
            "confidence": {"type": "number", "minimum": 0, "maximum": 1},
            "evidence": {"type": "array", "maxItems": 8, "items": {"type": "string"}},
            "actions": {"type": "array", "minItems": 1, "maxItems": 8, "items": {
                "type": "object", "required": ["action_type", "reason"], "additionalProperties": False,
                "properties": {
                    "action_type": {"enum": list(ACTION_TYPES)}, "reason": {"type": "string", "maxLength": 250},
                    "unit_type": d["unit_type"], "building_type": d["building_type"], "tech_id": d["tech_id"],
                    "resource": {"enum": sorted(set(d["ASSIGN_WORKERS"]["properties"]["resource"]["enum"]) | set(d["tradable"]["enum"]))},
                    "direction": d["direction"], "target_zone": d["zone"], "mission_id": d["mission_id"],
                    "count": {"type": "integer", "minimum": 1, "maximum": 20}}}},
        },
    }


def reset() -> None:
    """Forget the loaded schema (tests and tools that switch to another game-data directory)."""
    schema.cache_clear()
    _validator.cache_clear()


def _path(err) -> str:
    return "/".join(str(p) for p in err.absolute_path) or "(root)"


def validate_plan(plan: object) -> list[str]:
    """Returns a list of human-readable schema errors; an empty list means the plan is valid."""
    if not isinstance(plan, dict):
        return ["plan must be a JSON object"]
    errors: list[str] = []
    sch = schema()
    # Top level first (everything except the per-action oneOf, which gives unreadable messages).
    top = {**sch, "properties": {**sch["properties"], "actions": {"type": "array", "minItems": 1, "maxItems": 8}}}
    for err in Draft202012Validator(top).iter_errors(plan):
        errors.append(f"{_path(err)}: {err.message}")
    actions = plan.get("actions")
    if isinstance(actions, list):
        for i, action in enumerate(actions):
            if not isinstance(action, dict):
                errors.append(f"actions/{i}: must be an object")
                continue
            kind = action.get("action_type")
            if kind not in ACTION_TYPES:
                errors.append(f"actions/{i}/action_type: unknown action type {kind!r}; allowed: {list(ACTION_TYPES)}")
                continue
            sub = {"$ref": f"#/$defs/{kind}", "$defs": sch["$defs"]}
            for err in Draft202012Validator(sub).iter_errors(action):
                where = "/".join(["actions", str(i), *[str(p) for p in err.absolute_path]])
                errors.append(f"{where}: {err.message}")
    # Defence in depth: the full schema must agree.
    if not errors and not _validator().is_valid(plan):
        errors.append("(root): plan does not match action_plan.schema.json")
    return errors
