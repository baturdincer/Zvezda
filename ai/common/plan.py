"""ActionPlan schema validation (structure only - gameplay legality lives in rules.py / Unity)."""
from __future__ import annotations

import json
from functools import lru_cache

from jsonschema import Draft202012Validator

from . import config

ACTION_TYPES = ("TRAIN_UNIT", "BUILD", "MOVE_GROUP", "RESEARCH", "ASSIGN_WORKERS")


@lru_cache(maxsize=1)
def schema() -> dict:
    with open(config.SCHEMA_PATH, encoding="utf-8") as fh:
        return json.load(fh)


@lru_cache(maxsize=1)
def _validator() -> Draft202012Validator:
    return Draft202012Validator(schema())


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
