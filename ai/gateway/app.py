"""Zvezda AI Gateway - the only door between the Unity clients and the agent runtime.

    cd ai && python -m gateway.app            # serves http://127.0.0.1:8377

Flow for one question:
    Unity --(bearer token, question, visibility-filtered snapshot)--> /commander/ask
        -> snapshot is validated (strict model, whitelisted ids) and bound to the token's player
        -> stored under the session id
        -> agent loop (LLM + MCP tools reading that session's snapshot only)
        -> schema-valid ActionPlan or none
    Unity shows the plan, the player approves/rejects, Unity reports the decision to /commander/decision.

The gateway never talks to Photon and has no way to change the game.
"""
from __future__ import annotations

import asyncio
import hmac
import json
import os
from typing import Literal

from fastapi import Depends, FastAPI, Header, HTTPException
from pydantic import BaseModel, ConfigDict, Field, ValidationError

from agent.agent_runner import AgentResult, AgentRunner
from agent.llm import LLMError, make_provider
from common import config, plan as plan_schema
from common.env import load_env
from common.models import AiSafeSnapshot
from common.store import Store

load_env()

app = FastAPI(title="Zvezda AI Gateway", version="1.0")
_store: Store | None = None
_runner: AgentRunner | None = None
_locks: dict[str, asyncio.Lock] = {}


def store() -> Store:
    global _store
    if _store is None:
        _store = Store()
    return _store


def runner() -> AgentRunner:
    global _runner
    if _runner is None:
        _runner = AgentRunner(provider=make_provider(), store=store())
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
        return {"status": "ok", "provider": r.provider.name, "model": r.provider.model}
    except LLMError as exc:
        return {"status": "degraded", "error": str(exc)}


@app.post("/session/start")
def session_start(body: SessionStart, x_zvezda_key: str = Header(default="")) -> dict:
    required = os.environ.get("ZVEZDA_GATEWAY_KEY", "")
    if required and not hmac.compare_digest(required, x_zvezda_key):
        raise HTTPException(status_code=401, detail="invalid gateway key")
    s = store().create_session(body.match_id, body.player_index, body.player_name)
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
        "latency_ms": res.latency_ms, "provider": res.provider, "model": res.model,
        "error": res.error,
    }


@app.post("/commander/ask")
async def commander_ask(body: AskRequest, session: dict = Depends(current_session)) -> dict:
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

    lock = _locks.setdefault(sid, asyncio.Lock())
    if lock.locked():
        raise HTTPException(status_code=429, detail="the commander is still answering the previous question")
    async with lock:
        store().put_snapshot(sid, snapshot.model_dump())
        result = await runner().run(sid, body.question)
    return _unity_payload(result)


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
