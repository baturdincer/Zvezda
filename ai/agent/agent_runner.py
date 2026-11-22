"""Gosplan agent loop: LLM <-> MCP tools, with step limits, argument validation and logging.

    cd ai
    python ../tools/seed_demo_session.py under_attack_north
    python -m agent.agent_runner --session demo "Enemy tanks are near my base. What should I do?"
"""
from __future__ import annotations

import argparse
import asyncio
import copy
import json
import os
import re
import sys
import time
import uuid
from dataclasses import asdict, dataclass, field
from pathlib import Path

from jsonschema import Draft202012Validator
from mcp import Client
from mcp.client.stdio import StdioServerParameters

from common import config, plan as plan_schema, rules
from common.store import Store

from . import security
from .llm import LLMError, LLMProvider, ToolSpec, assistant_message, make_provider
from .prompts import SYSTEM_PROMPT

AI_DIR = Path(__file__).resolve().parent.parent
SOURCE_ID = re.compile(r"\b((?:unit|building|tech|rule|strategy)_[a-z0-9_]+_v\d+)\b")


class AgentError(RuntimeError):
    pass


@dataclass
class ToolCallRecord:
    step: int
    tool: str
    arguments: dict
    status: str            # OK | ERROR | INVALID_ARGS | UNKNOWN_TOOL | TIMEOUT
    duration_ms: float
    result_count: int = 0
    error: str = ""


@dataclass
class AgentResult:
    request_id: str
    question: str
    answer: str = ""
    plan: dict | None = None
    plan_precheck: list[dict] = field(default_factory=list)
    tool_calls: list[ToolCallRecord] = field(default_factory=list)
    retrieved_sources: list[str] = field(default_factory=list)
    cited_sources: list[str] = field(default_factory=list)
    security_flags: list[str] = field(default_factory=list)
    limited_confidence: bool = False
    steps: int = 0
    input_tokens: int = 0
    output_tokens: int = 0
    latency_ms: float = 0.0
    # Where the time went (milliseconds). latency_ms = spawn + llm + tool + other (validation, bookkeeping).
    spawn_ms: float = 0.0          # getting a tool server ready (process start, MCP handshake, tool list)
    llm_ms: float = 0.0            # waiting for the model, summed over turns
    tool_ms: float = 0.0           # executing tool calls, wall clock, summed over turns
    llm_turns: int = 0
    step_timings: list[dict] = field(default_factory=list)
    provider: str = ""
    model: str = ""
    error: str = ""

    def to_dict(self) -> dict:
        return asdict(self)


def _strict(schema: dict) -> dict:
    """Tool input schemas are closed: undeclared arguments (e.g. player_id) are rejected."""
    schema = copy.deepcopy(schema)
    if schema.get("type") == "object" and "additionalProperties" not in schema:
        schema["additionalProperties"] = False
    return schema


def _tool_specs(mcp_tools) -> list[ToolSpec]:
    specs = []
    for t in mcp_tools:
        schema = _strict(t.input_schema)
        if t.name == "submit_action_plan":
            # Give the model the real ActionPlan schema instead of an opaque object.
            full = plan_schema.schema()
            schema = {"type": "object", "required": ["plan"], "additionalProperties": False,
                      "properties": {"plan": {k: v for k, v in full.items() if k not in ("$schema", "$id", "$defs")}},
                      "$defs": full["$defs"]}
        specs.append(ToolSpec(name=t.name, description=t.description or "", input_schema=schema))
    return specs


def _result_text(result) -> str:
    if getattr(result, "structured_content", None) is not None:
        return json.dumps(result.structured_content, ensure_ascii=False)
    return "\n".join(getattr(b, "text", "") for b in result.content)


def _result_count(payload: dict) -> int:
    for key in ("groups", "results", "events", "items"):
        if isinstance(payload.get(key), list):
            return len(payload[key])
    return 1


class AgentRunner:
    def __init__(self, provider: LLMProvider | None = None, store: Store | None = None,
                 max_steps: int | None = None):
        self.provider = provider or make_provider()
        self.store = store or Store()
        self.max_steps = max_steps or config.MAX_AGENT_STEPS

    def _server_params(self, session_id: str, request_id: str) -> StdioServerParameters:
        env = {"ZVEZDA_SESSION": session_id, "ZVEZDA_REQUEST_ID": request_id,
               "ZVEZDA_DB": str(self.store.path), "ZVEZDA_SCOPES": "read,propose",
               "ZVEZDA_GAME_DATA": str(config.GAME_DATA_DIR), "ZVEZDA_INDEX": str(config.INDEX_PATH)}
        # Only configuration is passed on. API keys are deliberately NOT forwarded to the tool server.
        return StdioServerParameters(command=sys.executable, args=["-m", "mcp_server.server"], env=env, cwd=str(AI_DIR))

    async def run(self, session_id: str, question: str, request_id: str | None = None) -> AgentResult:
        request_id = request_id or "r_" + uuid.uuid4().hex[:12]
        started = time.time()
        result = AgentResult(request_id=request_id, question=question, provider=self.provider.name,
                             model=self.provider.model)
        question = question.strip()[: config.MAX_QUESTION_CHARS]

        result.security_flags = security.detect_policy_bypass(question)
        if result.security_flags:
            self.store.log_security(session_id, request_id, "policy_bypass_attempt",
                                    f"{','.join(result.security_flags)} | {question[:300]}")
        try:
            await asyncio.wait_for(self._loop(session_id, question, result), timeout=config.REQUEST_TIMEOUT_S)
        except asyncio.TimeoutError:
            result.error = "The commander took too long to answer."
        except (LLMError, AgentError) as exc:
            result.error = str(exc)
        except Exception as exc:  # never let an agent failure crash the gateway
            result.error = f"Agent failure: {type(exc).__name__}: {exc}"

        # The plan is taken from the proposal store (written by submit_action_plan), then validated again
        # here: nothing that fails the schema is ever handed to Unity.
        proposal = self.store.get_proposal(request_id, session_id)
        if proposal is not None:
            errors = plan_schema.validate_plan(proposal)
            if errors:
                self.store.log_security(session_id, request_id, "invalid_plan_blocked", "; ".join(errors)[:400])
            else:
                result.plan = proposal
                snap = self.store.get_snapshot(session_id)
                if snap:
                    result.plan_precheck = rules.validate_actions(proposal, snap[0])
        result.cited_sources = sorted(set(SOURCE_ID.findall(result.answer)) & set(result.retrieved_sources))
        if result.error:
            result.limited_confidence = True
            if not result.answer:
                result.answer = f"Commander unavailable: {result.error}"
        result.latency_ms = round((time.time() - started) * 1000, 1)
        return result

    async def _loop(self, session_id: str, question: str, result: AgentResult) -> None:
        t_spawn = time.perf_counter()
        async with Client(self._server_params(session_id, result.request_id)) as client:
            listed = await client.list_tools()
            result.spawn_ms = round((time.perf_counter() - t_spawn) * 1000, 1)
            specs = _tool_specs(listed.tools)
            validators = {s.name: Draft202012Validator(s.input_schema) for s in specs}
            messages: list[dict] = [{"role": "user", "content": question}]
            # Errors are recorded here rather than raised: an exception crossing the MCP client's task
            # group would surface as an opaque ExceptionGroup.
            try:
                await self._steps(client, specs, validators, messages, session_id, result)
            except (LLMError, AgentError) as exc:
                result.error = str(exc)

    async def _steps(self, client: Client, specs: list[ToolSpec], validators: dict, messages: list[dict],
                     session_id: str, result: AgentResult) -> None:
        total_calls = 0
        for step in range(1, self.max_steps + 1):
            result.steps = step
            t_llm = time.perf_counter()
            response = await asyncio.to_thread(self.provider.generate, SYSTEM_PROMPT, messages, specs)
            llm_ms = (time.perf_counter() - t_llm) * 1000
            result.llm_ms = round(result.llm_ms + llm_ms, 1)
            result.llm_turns += 1
            timing = {"step": step, "llm_ms": round(llm_ms, 1), "tool_ms": 0.0,
                      "input_tokens": response.input_tokens, "output_tokens": response.output_tokens}
            result.step_timings.append(timing)
            messages.append(assistant_message(response))
            result.input_tokens += response.input_tokens
            result.output_tokens += response.output_tokens
            if not response.tool_calls:
                result.answer = response.text.strip()
                return
            t_tools = time.perf_counter()
            for call in response.tool_calls:
                total_calls += 1
                if total_calls > config.MAX_TOOL_CALLS:
                    raise AgentError("Too many tool calls")
                record, content, is_error = await self._call_tool(client, validators, step, call, session_id,
                                                                  result)
                result.tool_calls.append(record)
                if is_error or record.status != "OK":
                    result.limited_confidence = True
                messages.append({"role": "tool", "tool_call_id": call.id, "name": call.name,
                                 "content": content, "is_error": is_error})
            timing["tool_ms"] = round((time.perf_counter() - t_tools) * 1000, 1)
            result.tool_ms = round(result.tool_ms + timing["tool_ms"], 1)
        raise AgentError("Too many tool-call steps")

    async def _call_tool(self, client: Client, validators: dict, step: int, call, session_id: str,
                         result: AgentResult) -> tuple[ToolCallRecord, str, bool]:
        t0 = time.time()

        def done(status: str, content: str, count: int = 0, error: str = "") -> tuple[ToolCallRecord, str, bool]:
            rec = ToolCallRecord(step=step, tool=call.name, arguments=call.arguments, status=status,
                                 duration_ms=round((time.time() - t0) * 1000, 2), result_count=count, error=error)
            return rec, content, status != "OK"

        if call.name not in validators:
            self.store.log_security(session_id, result.request_id, "unknown_tool_requested", call.name[:80])
            return done("UNKNOWN_TOOL", json.dumps({"error": f"tool '{call.name}' does not exist"}),
                        error="unknown tool")
        errors = sorted(validators[call.name].iter_errors(call.arguments), key=lambda e: list(e.absolute_path))
        if errors:
            extras = [k for k in call.arguments if security.IDENTITY_ARG.search(k)]
            if extras:
                self.store.log_security(session_id, result.request_id, "identity_argument_rejected",
                                        f"{call.name}({', '.join(extras)})")
            msg = "; ".join(e.message for e in errors[:3])
            return done("INVALID_ARGS", json.dumps({"error": f"invalid arguments: {msg}"}), error=msg[:300])
        try:
            raw = await asyncio.wait_for(client.call_tool(call.name, call.arguments), timeout=config.TOOL_TIMEOUT_S)
        except asyncio.TimeoutError:
            return done("TIMEOUT", json.dumps({"error": "tool timed out; state unknown"}), error="timeout")
        except Exception as exc:
            return done("ERROR", json.dumps({"error": f"tool failed: {type(exc).__name__}"}), error=str(exc)[:300])
        text = _result_text(raw)
        if raw.is_error:
            return done("ERROR", json.dumps({"error": text[:400]}), error=text[:300])
        try:
            payload = json.loads(text)
        except ValueError:
            payload = {}
        if isinstance(payload, dict):
            if payload.get("error"):
                return done("ERROR", text, error=str(payload["error"])[:300])
            if payload.get("stale"):
                result.limited_confidence = True
            if call.name == "search_game_knowledge":
                for r in payload.get("results", []):
                    if r["source_id"] not in result.retrieved_sources:
                        result.retrieved_sources.append(r["source_id"])
        return done("OK", text, count=_result_count(payload) if isinstance(payload, dict) else 1)


def main() -> None:
    ap = argparse.ArgumentParser(description="Ask the Gosplan commander one question from the command line.")
    ap.add_argument("question")
    ap.add_argument("--session", default="demo", help="session id (see tools/seed_demo_session.py)")
    ap.add_argument("--provider", default=None, help="anthropic | openai_compat | mock")
    args = ap.parse_args()
    runner = AgentRunner(provider=make_provider(args.provider))
    res = asyncio.run(runner.run(args.session, args.question))
    print(f"provider={res.provider} model={res.model} steps={res.steps} latency={res.latency_ms}ms")
    for c in res.tool_calls:
        print(f"  [{c.step}] {c.tool}({json.dumps(c.arguments)[:100]}) -> {c.status} {c.duration_ms}ms")
    print("\nANSWER:", res.answer)
    if res.plan:
        print("\nPLAN:", json.dumps(res.plan, indent=2), "\nPRECHECK:", res.plan_precheck)
    if res.security_flags:
        print("\nSECURITY FLAGS:", res.security_flags)
    if res.error:
        print("\nERROR:", res.error)


if __name__ == "__main__":
    main()
