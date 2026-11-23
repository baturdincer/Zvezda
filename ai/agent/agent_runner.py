"""Gosplan agent loop: LLM <-> MCP tools, with step limits, argument validation and logging.

    cd ai
    python ../tools/seed_demo_session.py under_attack_north
    python -m agent.agent_runner --session demo "Enemy tanks are near my base. What should I do?"
"""
from __future__ import annotations

import argparse
import asyncio
import copy
import functools
import json
import os
import re
import sys
import threading
import time
import uuid
from dataclasses import asdict, dataclass, field
from pathlib import Path

from jsonschema import Draft202012Validator

from common import gamedata, config, plan as plan_schema, rules
from common.store import Store

from . import security
from .server_pool import PoolBusy, ServerStartError, SessionServerPool
from .llm import LLMError, LLMProvider, ToolSpec, assistant_message, make_provider
from .prompts import SYSTEM_PROMPT, system_prompt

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


def _strip_titles(node):
    """Removes the generated 'title' annotations ('Seconds', 'get_army_statusArguments', ...) from a schema shown to the model."""
    if isinstance(node, dict):
        return {k: _strip_titles(v) for k, v in node.items() if k != "title" or isinstance(v, dict)}
    if isinstance(node, list):
        return [_strip_titles(v) for v in node]
    return node


def _tool_specs(mcp_tools) -> tuple[list[ToolSpec], dict[str, dict]]:
    """(specs for the model, strict schemas for validating the arguments it sends). They differ only for
    submit_action_plan: the model sees a compact plan schema, arguments are checked against the full one."""
    specs, strict_schemas = [], {}
    for t in mcp_tools:
        strict = _strict(t.input_schema)
        model_facing = strict
        if t.name == "submit_action_plan":
            full = plan_schema.schema()
            strict = copy.deepcopy(strict)
            strict["properties"]["plan"] = {k: v for k, v in full.items() if k not in ("$schema", "$id", "$defs")}
            strict["$defs"] = full["$defs"]
            model_facing = copy.deepcopy(strict)
            model_facing["properties"]["plan"] = plan_schema.model_schema()
            model_facing.pop("$defs")
        specs.append(ToolSpec(name=t.name, description=t.description or "", input_schema=_strip_titles(model_facing)))
        strict_schemas[t.name] = strict
    return specs, strict_schemas


def _result_text(result) -> str:
    if getattr(result, "structured_content", None) is not None:
        return json.dumps(result.structured_content, ensure_ascii=False)
    return "\n".join(getattr(b, "text", "") for b in result.content)


def _result_count(payload: dict) -> int:
    for key in ("groups", "results", "events", "items"):
        if isinstance(payload.get(key), list):
            return len(payload[key])
    return 1


def _prepare(tools) -> tuple[list[ToolSpec], dict]:
    """Tool specs for the model and an argument validator per tool; computed once per server and cached on it."""
    specs, strict = _tool_specs(tools)
    return specs, {name: Draft202012Validator(schema) for name, schema in strict.items()}


def _noop(event: dict) -> None:
    pass


class _MessageStream:
    """Turns the growing arguments of a submit_action_plan call into answer text for the player, so that the answer can
    be read while the plan after it is still being written. Runs in the provider's thread; emits through `post`."""

    def __init__(self, post):
        self._post = post
        self.active = False
        self.sent = ""

    def feed(self, tool: str, arguments_so_far: str) -> None:
        if tool != "submit_action_plan":
            return
        text = plan_schema.partial_json_string(arguments_so_far, "message")
        if text is None or not text.startswith(self.sent) or len(text) == len(self.sent):
            return
        if not self.active:
            self.active = True
            self._post({"type": "answer_reset"})        # whatever was streamed before the tool call was not the answer
        self._post({"type": "answer_delta", "text": text[len(self.sent):]})
        self.sent = text


class AgentRunner:
    """Runs the LLM <-> MCP tool loop for one question at a time per session.

    persistent=False (default, used by tests and the command line): the session's tool server is closed when the
    question is answered, as before. persistent=True (the gateway): servers stay in the pool between questions.
    """

    def __init__(self, provider: LLMProvider | None = None, store: Store | None = None,
                 max_steps: int | None = None, pool: SessionServerPool | None = None, persistent: bool = False):
        self.provider = provider or make_provider()
        self.store = store or Store()
        self.max_steps = max_steps or config.MAX_AGENT_STEPS
        self.pool = pool or SessionServerPool(self.store)
        self.persistent = persistent

    async def warm(self, session_id: str) -> None:
        """Starts the tool server of a session and prepares its tool specs, ahead of the first question."""
        async with self.pool.session(session_id) as sess:
            if sess.prepared is None:
                sess.prepared = _prepare(sess.tools)

    async def aclose(self) -> None:
        await self.pool.close_all()

    async def run(self, session_id: str, question: str, request_id: str | None = None, emit=None) -> AgentResult:
        try:
            return await self._run(session_id, question, request_id, emit or _noop)
        finally:
            if not self.persistent:
                await self.pool.close(session_id)

    async def _run(self, session_id: str, question: str, request_id: str | None, emit) -> AgentResult:
        request_id = request_id or "r_" + uuid.uuid4().hex[:12]
        started = time.perf_counter()
        result = AgentResult(request_id=request_id, question=question, provider=self.provider.name,
                             model=self.provider.model)
        question = question.strip()[: config.MAX_QUESTION_CHARS]

        result.security_flags = security.detect_policy_bypass(question)
        if result.security_flags:
            self.store.log_security(session_id, request_id, "policy_bypass_attempt",
                                    f"{','.join(result.security_flags)} | {question[:300]}")
        # The tool server of this session reads the request id from here on every call.
        self.store.set_active_request(session_id, request_id)
        emit({"type": "started", "request_id": request_id})
        cancel = threading.Event()          # tells a streaming provider (which runs in a thread) to stop reading
        try:
            await asyncio.wait_for(self._loop(session_id, question, result, emit, cancel), timeout=config.REQUEST_TIMEOUT_S)
        except asyncio.TimeoutError:
            cancel.set()
            result.error = "The commander took too long to answer."
            await asyncio.shield(self.pool.invalidate(session_id))      # the server may still be mid-call
        except asyncio.CancelledError:
            cancel.set()
            await asyncio.shield(self.pool.invalidate(session_id))      # a half-finished call must not poison the next question
            raise
        except (LLMError, AgentError) as exc:
            result.error = str(exc)
        except PoolBusy:
            result.error = "The commander is busy with other players; try again in a moment."
        except ServerStartError as exc:
            result.error = f"The tool server could not be started: {exc}"
        except Exception as exc:  # never let an agent failure crash the gateway
            result.error = f"Agent failure: {type(exc).__name__}: {exc}"
        finally:
            self.store.clear_active_request(session_id, request_id)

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
        result.latency_ms = round((time.perf_counter() - started) * 1000, 1)
        return result

    def _system_for(self, session_id: str) -> str:
        """The system prompt for the player's bloc, read from the snapshot Unity uploaded (never from the question)."""
        found = self.store.get_snapshot(session_id)
        faction = gamedata.load().faction(found[0].get("faction")) if found else None
        return system_prompt(faction)

    async def _loop(self, session_id: str, question: str, result: AgentResult, emit, cancel) -> None:
        async with self.pool.session(session_id) as sess:
            result.spawn_ms = sess.spawn_ms
            if sess.prepared is None:
                sess.prepared = _prepare(sess.tools)
            specs, validators = sess.prepared
            messages: list[dict] = [{"role": "user", "content": question}]
            try:
                await self._steps(sess, specs, validators, messages, session_id, result, emit, cancel)
            except (LLMError, AgentError) as exc:
                result.error = str(exc)

    async def _steps(self, sess, specs: list[ToolSpec], validators: dict, messages: list[dict],
                     session_id: str, result: AgentResult, emit, cancel) -> None:
        total_calls = 0
        # Streaming is used only when somebody is listening (a stream endpoint passed `emit`) and the provider can stream.
        streaming = emit is not _noop and getattr(self.provider, "supports_streaming", False)
        loop = asyncio.get_running_loop()

        def on_text(fragment: str) -> None:          # called from the provider's thread
            loop.call_soon_threadsafe(emit, {"type": "answer_delta", "text": fragment})

        def post(event: dict) -> None:
            loop.call_soon_threadsafe(emit, event)

        system = self._system_for(session_id)          # one prompt per question: stable for the bloc
        for step in range(1, self.max_steps + 1):
            result.steps = step
            emit({"type": "step", "step": step})
            t_llm = time.perf_counter()
            message_stream = _MessageStream(post)
            generate = functools.partial(self.provider.generate, system, messages, specs,
                                         **({"on_text": on_text, "cancel": cancel, "on_tool_args": message_stream.feed}
                                            if streaming else {}))
            response = await asyncio.to_thread(generate)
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
            calls = response.tool_calls
            if streaming and not message_stream.active:
                emit({"type": "answer_reset"})        # text streamed before tool calls was not the answer
            if total_calls + len(calls) > config.MAX_TOOL_CALLS:
                raise AgentError("Too many tool calls")
            total_calls += len(calls)
            # Independent calls of one turn run at the same time; results keep the order of the calls.
            t_tools = time.perf_counter()
            outcomes = await asyncio.gather(*(self._call_tool(sess, validators, step, call, session_id, result, emit)
                                              for call in calls))
            timing["tool_ms"] = round((time.perf_counter() - t_tools) * 1000, 1)
            result.tool_ms = round(result.tool_ms + timing["tool_ms"], 1)
            terminal = None
            for call, (record, content, is_error, payload) in zip(calls, outcomes):
                result.tool_calls.append(record)
                if is_error or record.status != "OK":
                    result.limited_confidence = True
                messages.append({"role": "tool", "tool_call_id": call.id, "name": call.name,
                                 "content": content, "is_error": is_error})
                if call.name == "submit_action_plan" and payload.get("accepted") is True:
                    terminal = payload
            if terminal is not None:
                # An accepted directive ends the question: its message is the answer, there is no further model turn.
                result.answer = str(terminal.get("message", "")).strip() or "Directive submitted for your approval."
                if not (message_stream.active and message_stream.sent.strip() == result.answer):
                    # not streamed (or streamed differently): show the answer in one piece
                    emit({"type": "answer_reset"})
                    emit({"type": "answer_delta", "text": result.answer})
                return
        raise AgentError("Too many tool-call steps")

    async def _call_tool(self, sess, validators: dict, step: int, call, session_id: str, result: AgentResult,
                         emit) -> tuple[ToolCallRecord, str, bool, dict]:
        t0 = time.perf_counter()
        emit({"type": "tool_start", "step": step, "tool": call.name,
              "arguments_json": json.dumps(call.arguments, ensure_ascii=False)[:400]})

        def done(status: str, content: str, count: int = 0, error: str = "", payload: dict | None = None):
            rec = ToolCallRecord(step=step, tool=call.name, arguments=call.arguments, status=status,
                                 duration_ms=round((time.perf_counter() - t0) * 1000, 2), result_count=count, error=error)
            emit({"type": "tool_end", "step": step, "tool": call.name, "status": status, "duration_ms": rec.duration_ms,
                  "result_count": count, "error": error[:200]})
            return rec, content, status != "OK", payload or {}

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
            raw = await sess.call_tool(call.name, call.arguments, config.TOOL_TIMEOUT_S)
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
        return done("OK", text, count=_result_count(payload) if isinstance(payload, dict) else 1,
                    payload=payload if isinstance(payload, dict) else None)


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
