"""Central configuration for the Zvezda AI stack. Everything is overridable via environment."""
from __future__ import annotations

import os
from pathlib import Path

AI_DIR = Path(__file__).resolve().parent.parent
REPO_DIR = AI_DIR.parent
_REPO_DATA = REPO_DIR / "UnityRTS" / "Assets" / "Resources" / "GameData"
# In a repository checkout the data lives in the Unity project; next to a built game there is no Unity project, so a copy of that
# folder placed at ai/GameData is used instead (docs/setup.md, "Running a build on another computer").
GAME_DATA_DIR = Path(os.environ.get("ZVEZDA_GAME_DATA", _REPO_DATA if _REPO_DATA.is_dir() else AI_DIR / "GameData"))
KNOWLEDGE_DIR = AI_DIR / "rag" / "knowledge"
INDEX_PATH = Path(os.environ.get("ZVEZDA_INDEX", AI_DIR / "rag" / "index" / "index.json"))
SCHEMA_PATH = Path(os.environ.get("ZVEZDA_SCHEMA", AI_DIR / "agent" / "schemas" / "action_plan.schema.json"))


def db_path() -> Path:
    return Path(os.environ.get("ZVEZDA_DB", AI_DIR / "data" / "zvezda.sqlite3"))


# Agent limits (PDF 7.3: "Use a maximum tool-call/agent-step limit to prevent loops").
MAX_AGENT_STEPS = int(os.environ.get("ZVEZDA_MAX_AGENT_STEPS", "8"))
MAX_TOOL_CALLS = int(os.environ.get("ZVEZDA_MAX_TOOL_CALLS", "14"))
REQUEST_TIMEOUT_S = float(os.environ.get("ZVEZDA_REQUEST_TIMEOUT_S", "90"))
TOOL_TIMEOUT_S = float(os.environ.get("ZVEZDA_TOOL_TIMEOUT_S", "10"))
# A snapshot older than this is reported to the model as stale.
STALE_AFTER_S = float(os.environ.get("ZVEZDA_STALE_AFTER_S", "20"))
MAX_QUESTION_CHARS = 600
# Persistent tool servers (one per player session): upper bound, idle lifetime, start-up limit.
SERVER_POOL_MAX = int(os.environ.get("ZVEZDA_POOL_MAX", "16"))
SERVER_IDLE_TTL_S = float(os.environ.get("ZVEZDA_POOL_IDLE_TTL_S", "300"))
SERVER_START_TIMEOUT_S = float(os.environ.get("ZVEZDA_POOL_START_TIMEOUT_S", "30"))
# When every tool server is busy, a new session waits this long for one to free up before it is told the commander is busy.
SERVER_SLOT_WAIT_S = float(os.environ.get("ZVEZDA_POOL_WAIT_S", "20"))
