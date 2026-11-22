"""SQLite-backed session store shared by the gateway, the agent and the MCP server.

The MCP server is a separate process, so the visibility-filtered snapshot is handed over through
this store instead of through model-controlled arguments. Rows are keyed by the session id that the
gateway issued; the model never sees or chooses that key.
"""
from __future__ import annotations

import json
import secrets
import sqlite3
import time
from contextlib import contextmanager
from pathlib import Path
from typing import Any, Iterator

from . import config

_SCHEMA = """
CREATE TABLE IF NOT EXISTS sessions (
    token TEXT PRIMARY KEY, session_id TEXT UNIQUE, match_id TEXT, player_index INTEGER,
    player_name TEXT, created_at REAL);
CREATE TABLE IF NOT EXISTS snapshots (
    session_id TEXT PRIMARY KEY, snapshot TEXT, updated_at REAL);
CREATE TABLE IF NOT EXISTS proposals (
    request_id TEXT PRIMARY KEY, session_id TEXT, plan TEXT, created_at REAL);
CREATE TABLE IF NOT EXISTS tool_log (
    id INTEGER PRIMARY KEY AUTOINCREMENT, session_id TEXT, request_id TEXT, tool TEXT, scope TEXT,
    arguments TEXT, started_at REAL, ended_at REAL, duration_ms REAL, status TEXT,
    result_count INTEGER, error TEXT);
CREATE TABLE IF NOT EXISTS security_log (
    id INTEGER PRIMARY KEY AUTOINCREMENT, session_id TEXT, request_id TEXT, event TEXT,
    detail TEXT, at REAL);
CREATE TABLE IF NOT EXISTS active_requests (
    session_id TEXT PRIMARY KEY, request_id TEXT, set_at REAL);
CREATE TABLE IF NOT EXISTS decisions (
    id INTEGER PRIMARY KEY AUTOINCREMENT, session_id TEXT, request_id TEXT, decision TEXT,
    detail TEXT, at REAL);
"""


class Store:
    def __init__(self, path: str | Path | None = None):
        self.path = Path(path) if path else config.db_path()
        self.path.parent.mkdir(parents=True, exist_ok=True)
        with self._conn() as c:
            c.execute("PRAGMA journal_mode=WAL")       # persistent in the file: set once, not on every connection
            c.executescript(_SCHEMA)

    @contextmanager
    def _conn(self) -> Iterator[sqlite3.Connection]:
        conn = sqlite3.connect(self.path, timeout=10)
        conn.row_factory = sqlite3.Row
        try:
            conn.execute("PRAGMA synchronous=NORMAL")      # safe with WAL; avoids a disk flush on every commit (slow on Windows)
            yield conn
            conn.commit()
        finally:
            conn.close()

    # ---- sessions -------------------------------------------------------------------------
    def create_session(self, match_id: str, player_index: int, player_name: str = "") -> dict:
        token = secrets.token_urlsafe(32)          # bearer secret, held only by that Unity client
        session_id = "s_" + secrets.token_hex(8)   # non-secret id used in logs and by the MCP server
        with self._conn() as c:
            c.execute("INSERT INTO sessions VALUES (?,?,?,?,?,?)",
                      (token, session_id, match_id, player_index, player_name, time.time()))
        return {"token": token, "session_id": session_id, "match_id": match_id, "player_index": player_index}

    def session_by_token(self, token: str) -> dict | None:
        with self._conn() as c:
            row = c.execute("SELECT * FROM sessions WHERE token=?", (token,)).fetchone()
        return dict(row) if row else None

    def session_by_id(self, session_id: str) -> dict | None:
        with self._conn() as c:
            row = c.execute("SELECT session_id, match_id, player_index, player_name FROM sessions "
                            "WHERE session_id=?", (session_id,)).fetchone()
        return dict(row) if row else None

    # ---- snapshots ------------------------------------------------------------------------
    def put_snapshot(self, session_id: str, snapshot: dict, at: float | None = None) -> None:
        with self._conn() as c:
            c.execute("INSERT INTO snapshots VALUES (?,?,?) ON CONFLICT(session_id) DO UPDATE SET "
                      "snapshot=excluded.snapshot, updated_at=excluded.updated_at",
                      (session_id, json.dumps(snapshot), at if at is not None else time.time()))

    def get_snapshot(self, session_id: str) -> tuple[dict, float] | None:
        """Returns (snapshot, age_seconds) or None."""
        with self._conn() as c:
            row = c.execute("SELECT snapshot, updated_at FROM snapshots WHERE session_id=?",
                            (session_id,)).fetchone()
        if not row:
            return None
        return json.loads(row["snapshot"]), max(0.0, time.time() - row["updated_at"])

    # ---- plan proposals -------------------------------------------------------------------
    def put_proposal(self, request_id: str, session_id: str, plan: dict) -> None:
        with self._conn() as c:
            c.execute("INSERT OR REPLACE INTO proposals VALUES (?,?,?,?)",
                      (request_id, session_id, json.dumps(plan), time.time()))

    def get_proposal(self, request_id: str, session_id: str) -> dict | None:
        with self._conn() as c:
            row = c.execute("SELECT plan FROM proposals WHERE request_id=? AND session_id=?",
                            (request_id, session_id)).fetchone()
        return json.loads(row["plan"]) if row else None

    # ---- the request being answered --------------------------------------------------------
    def set_active_request(self, session_id: str, request_id: str) -> None:
        """Written by the agent before it starts working on a question. The tool server of that session reads
        it on every call, so a server process that lives across questions still logs and stores under the right
        request. It is deliberately not a tool argument: the model cannot choose it."""
        with self._conn() as c:
            c.execute("INSERT INTO active_requests VALUES (?,?,?) ON CONFLICT(session_id) DO UPDATE SET "
                      "request_id=excluded.request_id, set_at=excluded.set_at", (session_id, request_id, time.time()))

    def active_request(self, session_id: str) -> str | None:
        with self._conn() as c:
            row = c.execute("SELECT request_id FROM active_requests WHERE session_id=?", (session_id,)).fetchone()
        return row["request_id"] if row else None

    def clear_active_request(self, session_id: str, request_id: str) -> None:
        """Only clears the request if it is still the current one (a newer question may already have replaced it)."""
        with self._conn() as c:
            c.execute("DELETE FROM active_requests WHERE session_id=? AND request_id=?", (session_id, request_id))

    # ---- logs -----------------------------------------------------------------------------
    def log_tool_call(self, *, session_id: str, request_id: str, tool: str, scope: str, arguments: dict,
                      started_at: float, ended_at: float, status: str, result_count: int = 0,
                      error: str = "") -> None:
        with self._conn() as c:
            c.execute(
                "INSERT INTO tool_log (session_id, request_id, tool, scope, arguments, started_at, ended_at,"
                " duration_ms, status, result_count, error) VALUES (?,?,?,?,?,?,?,?,?,?,?)",
                (session_id, request_id, tool, scope, json.dumps(arguments)[:2000], started_at, ended_at,
                 round((ended_at - started_at) * 1000, 2), status, result_count, error[:500]))

    def tool_log(self, request_id: str, session_id: str) -> list[dict]:
        with self._conn() as c:
            rows = c.execute("SELECT tool, scope, arguments, started_at, ended_at, duration_ms, status,"
                             " result_count, error FROM tool_log WHERE request_id=? AND session_id=? ORDER BY id",
                             (request_id, session_id)).fetchall()
        return [dict(r) for r in rows]

    def log_security(self, session_id: str, request_id: str, event: str, detail: str) -> None:
        with self._conn() as c:
            c.execute("INSERT INTO security_log (session_id, request_id, event, detail, at) VALUES (?,?,?,?,?)",
                      (session_id, request_id, event, detail[:500], time.time()))

    def security_log(self, session_id: str | None = None, request_id: str | None = None) -> list[dict]:
        q, args = "SELECT session_id, request_id, event, detail, at FROM security_log WHERE 1=1", []
        if session_id:
            q += " AND session_id=?"; args.append(session_id)
        if request_id:
            q += " AND request_id=?"; args.append(request_id)
        with self._conn() as c:
            return [dict(r) for r in c.execute(q + " ORDER BY id", args).fetchall()]

    def log_decision(self, session_id: str, request_id: str, decision: str, detail: Any) -> None:
        with self._conn() as c:
            c.execute("INSERT INTO decisions (session_id, request_id, decision, detail, at) VALUES (?,?,?,?,?)",
                      (session_id, request_id, decision, json.dumps(detail)[:4000], time.time()))

    def decisions(self, request_id: str, session_id: str) -> list[dict]:
        with self._conn() as c:
            return [dict(r) for r in c.execute(
                "SELECT decision, detail, at FROM decisions WHERE request_id=? AND session_id=? ORDER BY id",
                (request_id, session_id))]
