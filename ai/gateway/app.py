"""Zvezda AI Gateway - the only door between the Unity clients and the agent runtime.

    cd ai && python -m gateway.app            # serves http://127.0.0.1:8377

Flow for one question:
    Unity --(bearer token, question, visibility-filtered snapshot)--> /commander/ask/stream  (or /commander/ask)
        -> snapshot is validated (strict model, whitelisted ids) and bound to the token's player
        -> stored under the session id
        -> agent loop (LLM + MCP tools reading that session's snapshot only; the session's tool server stays alive)
        -> schema-valid ActionPlan or none
    /commander/ask/stream answers with one JSON object per line while the question is being worked on:
        started, step, tool_start, tool_end, answer_delta, answer_reset, then done (the full result) or error.
        Closing the connection cancels the question.
    Unity shows the plan, the player approves/rejects, Unity reports the decision to /commander/decision.
    /session/start also starts the session's tool server in the background, so the first question does not wait for it.

The gateway never talks to Photon and has no way to change the game.
"""
from __future__ import annotations

import asyncio
import contextlib
import hmac
import json
import uuid
import os
from contextlib import asynccontextmanager
from typing import Literal

from fastapi import Depends, FastAPI, Header, HTTPException
from fastapi.responses import StreamingResponse
from pydantic import BaseModel, ConfigDict, Field, ValidationError

from agent.agent_runner import AgentResult, AgentRunner
from agent.llm import LLMError, make_provider
from common import config, plan as plan_schema
from common.env import load_env
from common.models import AiSafeSnapshot
from common.store import Store

load_env()

_store: Store | None = None
_runner: AgentRunner | None = None
_locks: dict[str, asyncio.Lock] = {}
_background: set[asyncio.Task] = set()


@asynccontextmanager
async def lifespan(_app: FastAPI):
    yield
    # Clean shutdown: end every tool server process that is still alive.
    for task in list(_background):
        task.cancel()
    if _runner is not None:
        await _runner.aclose()


app = FastAPI(title="Zvezda AI Gateway", version="1.1", lifespan=lifespan)


def store() -> Store:
    global _store
    if _store is None:
        _store = Store()
    return _store


def runner() -> AgentRunner:
    global _runner
    if _runner is None:
        _runner = AgentRunner(provider=make_provider(), store=store(), persistent=True)
    return _runner


def reset_for_tests(new_store: Store | None = None, new_runner: AgentRunner | None = None) -> None:
    global _store, _runner
    _store, _runner = new_store, new_runner
    _locks.clear()


class _Strict(BaseModel):
    model_config = ConfigDict(extra="forbid")


class SessionStart(_Strict):
    match_id: str = Field(min_length=1, max_length=64, pattern=r"^[A-Za-z0-9_\-]+$")
    player_index: int = Field(ge=0, le=7)
    player_name: str = Field(default="", max_length=40)


class AskRequest(_Strict):
    question: str = Field(min_length=1, max_length=config.MAX_QUESTION_CHARS)
    snapshot: dict


class ActionResult(_Strict):
    index: int = Field(ge=0, le=32)
    ok: bool
    reason: str = Field(default="", max_length=200)


class DecisionRequest(_Strict):
    request_id: str = Field(min_length=1, max_length=40)
    decision: Literal["APPROVED", "REJECTED"]
    results: list[ActionResult] = Field(default_factory=list, max_length=16)


class ValidatePlanRequest(BaseModel):
    plan: object


def current_session(authorization: str = Header(default="")) -> dict:
    """Identity comes from the bearer token issued at /session/start - never from the request body."""
    scheme, _, token = authorization.partition(" ")
    session = store().session_by_token(token.strip()) if scheme.lower() == "bearer" and token else None
    if session is None:
        raise HTTPException(status_code=401, detail="missing or invalid session token")
    return session


@app.get("/health")
def health() -> dict:
    try:
        r = runner()
        return {"status": "ok", "provider": r.provider.name, "model": r.provider.model, "tool_servers": r.pool.stats()}
    except LLMError as exc:
        return {"status": "degraded", "error": str(exc)}


async def _warm(r: AgentRunner, session_id: str) -> None:
    with contextlib.suppress(Exception):          # warming is an optimisation: a failure shows up at the first question
        await r.warm(session_id)


@app.post("/session/start")
async def session_start(body: SessionStart, x_zvezda_key: str = Header(default="")) -> dict:
    required = os.environ.get("ZVEZDA_GATEWAY_KEY", "")
    if required and not hmac.compare_digest(required, x_zvezda_key):
        raise HTTPException(status_code=401, detail="invalid gateway key")
    s = store().create_session(body.match_id, body.player_index, body.player_name)
    # Start this session's tool server (and prepare its tool list) now, while the player is still looking at the map.
    try:
        r = runner()
    except LLMError:
        r = None
    if r is not None and r.persistent:
        task = asyncio.get_running_loop().create_task(_warm(r, s["session_id"]))
        _background.add(task)
        task.add_done_callback(_background.discard)
    return {"token": s["token"], "session_id": s["session_id"]}


def _unity_payload(res: AgentResult) -> dict:
    """Flattened so Unity's JsonUtility can parse it (no dictionaries, no nulls)."""
    plan = res.plan or {"summary": "", "confidence": 0.0, "evidence": [], "actions": []}
    return {
        "request_id": res.request_id, "answer": res.answer, "has_plan": res.plan is not None,
        "plan": {"summary": plan["summary"], "confidence": plan["confidence"],
                 "evidence": plan.get("evidence", []), "actions": plan["actions"]},
        "plan_precheck": res.plan_precheck,
        "tool_log": [{"step": c.step, "tool": c.tool, "arguments_json": json.dumps(c.arguments, ensure_ascii=False),
                      "status": c.status, "duration_ms": c.duration_ms, "result_count": c.result_count,
                      "error": c.error} for c in res.tool_calls],
        "retrieved_sources": res.retrieved_sources, "cited_sources": res.cited_sources,
        "security_flags": res.security_flags, "limited_confidence": res.limited_confidence,
        "steps": res.steps, "input_tokens": res.input_tokens, "output_tokens": res.output_tokens,
        "latency_ms": res.latency_ms, "spawn_ms": res.spawn_ms, "llm_ms": res.llm_ms, "tool_ms": res.tool_ms,
        "llm_turns": res.llm_turns, "provider": res.provider, "model": res.model,
        "error": res.error,
    }


def _accept(body: AskRequest, session: dict) -> AiSafeSnapshot:
    """Validates the uploaded snapshot and binds it to the token's player. Raises HTTP errors before anything runs."""
    sid = session["session_id"]
    try:
        snapshot = AiSafeSnapshot.model_validate(body.snapshot)
    except ValidationError as exc:
        store().log_security(sid, "", "snapshot_rejected", str(exc.errors()[:3])[:400])
        raise HTTPException(status_code=422, detail=[{"loc": list(e["loc"]), "msg": e["msg"]}
                                                     for e in exc.errors()[:5]])
    if snapshot.match_id != session["match_id"] or snapshot.player_index != session["player_index"]:
        store().log_security(sid, "", "snapshot_identity_mismatch",
                             f"token is player {session['player_index']} of {session['match_id']}")
        raise HTTPException(status_code=403, detail="snapshot does not belong to this session")
    return snapshot


def _session_lock(sid: str) -> asyncio.Lock:
    lock = _locks.setdefault(sid, asyncio.Lock())
    if lock.locked():
        raise HTTPException(status_code=429, detail="the commander is still answering the previous question")
    return lock


@app.post("/commander/ask")
async def commander_ask(body: AskRequest, session: dict = Depends(current_session)) -> dict:
    sid = session["session_id"]
    snapshot = _accept(body, session)
    async with _session_lock(sid):
        store().put_snapshot(sid, snapshot.model_dump())
        result = await runner().run(sid, body.question)
    return _unity_payload(result)


@app.post("/commander/ask/stream")
async def commander_ask_stream(body: AskRequest, session: dict = Depends(current_session)) -> StreamingResponse:
    """Same as /commander/ask, but answers with newline-delimited JSON events while the question is being worked on."""
    sid = session["session_id"]
    snapshot = _accept(body, session)
    lock = _session_lock(sid)
    events: asyncio.Queue = asyncio.Queue()
    request_id = "r_" + uuid.uuid4().hex[:12]

    async def work() -> None:
        try:
            async with lock:                      # held until the question has finished or been cancelled
                store().put_snapshot(sid, snapshot.model_dump())
                result = await runner().run(sid, body.question, request_id=request_id, emit=events.put_nowait)
            events.put_nowait({"type": "done", "result": _unity_payload(result)})
        except asyncio.CancelledError:
            raise
        except Exception as exc:                  # the stream must end with an event, never just stop
            events.put_nowait({"type": "error", "message": f"{type(exc).__name__}: {exc}"[:300]})

    task = asyncio.get_running_loop().create_task(work())

    async def stream():
        try:
            # Something goes out before any database write or model call, so the player sees life at once.
            yield json.dumps({"type": "started", "request_id": request_id}) + "\n"
            while True:
                event = await events.get()
                yield json.dumps(event, ensure_ascii=False) + "\n"
                if event["type"] in ("done", "error"):
                    return
        finally:
            # The client went away (or the stream ended): a question that is still running is cancelled, which
            # also releases the session lock and drops a half-finished tool server.
            if not task.done():
                task.cancel()
            with contextlib.suppress(BaseException):
                await task

    return StreamingResponse(stream(), media_type="application/x-ndjson", headers={"Cache-Control": "no-cache"})


@app.post("/commander/decision")
def commander_decision(body: DecisionRequest, session: dict = Depends(current_session)) -> dict:
    store().log_decision(session["session_id"], body.request_id, body.decision,
                         [r.model_dump() for r in body.results])
    return {"logged": True}


@app.get("/commander/log/{request_id}")
def commander_log(request_id: str, session: dict = Depends(current_session)) -> dict:
    sid = session["session_id"]
    return {"tool_log": [t for t in store().tool_log(request_id, sid)],
            "security_log": store().security_log(session_id=sid, request_id=request_id),
            "decisions": store().decisions(request_id, sid)}


@app.post("/debug/validate_plan")
def debug_validate_plan(body: ValidatePlanRequest) -> dict:
    """Schema check only - used by the demo's 'invalid plan' buttons and by tests."""
    errors = plan_schema.validate_plan(body.plan)
    return {"valid": not errors, "errors": errors}


def main() -> None:
    import uvicorn
    uvicorn.run(app, host=os.environ.get("ZVEZDA_HOST", "127.0.0.1"), port=int(os.environ.get("ZVEZDA_PORT", "8377")))


if __name__ == "__main__":
    main()
