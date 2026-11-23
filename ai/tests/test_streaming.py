"""Live progress: the events of a question, cancelling, and the /commander/ask/stream endpoint over real HTTP."""
import asyncio
import contextlib
import json
import socket
import threading
import time

import httpx
import pytest
import uvicorn

from agent.agent_runner import AgentRunner
from agent.llm.mock_provider import MockProvider
from gateway import app as gw

from .conftest import load_fixture
from .test_server_pool import tool_servers

ACTION = "Enemy tanks are attacking from the west. What should I do to defend?"


def collect(store, session, question, provider=None):
    events = []

    async def go():
        runner = AgentRunner(provider=provider or MockProvider(), store=store)
        return await runner.run(session["session_id"], question, emit=events.append)
    return asyncio.run(go()), events


# ---- events of one question -----------------------------------------------------------------------------
def test_a_knowledge_question_streams_its_tool_calls_and_then_the_answer(store, seeded):
    res, events = collect(store, seeded, "What does Sloped Armor do?")
    kinds = [e["type"] for e in events]
    assert kinds[0] == "started" and events[0]["request_id"] == res.request_id
    # text streamed before the tool calls is dropped as soon as the calls arrive, then the tools run, then the answer streams
    assert kinds.index("answer_reset") < kinds.index("tool_start") < kinds.index("tool_end") < kinds.index("answer_delta")
    starts = [e for e in events if e["type"] == "tool_start"]
    ends = [e for e in events if e["type"] == "tool_end"]
    assert [e["tool"] for e in starts] == [e["tool"] for e in ends] == ["search_game_knowledge"]
    assert ends[0]["status"] == "OK" and ends[0]["duration_ms"] >= 0
    last_reset = max(i for i, k in enumerate(kinds) if k == "answer_reset")
    streamed = "".join(e["text"] for e in events[last_reset:] if e["type"] == "answer_delta")
    assert len([k for k in kinds[last_reset:] if k == "answer_delta"]) > 3          # arrives in fragments
    assert streamed.strip() == res.answer


def test_a_directive_streams_its_message_while_the_plan_is_still_being_written(store, seeded):
    res, events = collect(store, seeded, ACTION)
    assert res.plan is not None
    last_step = max(i for i, e in enumerate(events) if e["type"] == "step")
    final_turn = events[last_step:]
    resets = [i for i, e in enumerate(final_turn) if e["type"] == "answer_reset"]
    deltas = [e["text"] for e in final_turn if e["type"] == "answer_delta"]
    assert len(resets) == 1 and len(deltas) > 3                      # one reset, then the message in fragments
    assert "".join(deltas).strip() == res.answer                     # and nothing is shown twice
    # the answer text started before the tool call itself was reported
    first_delta = next(i for i, e in enumerate(final_turn) if e["type"] == "answer_delta")
    assert first_delta < next(i for i, e in enumerate(final_turn) if e["type"] == "tool_start")
    assert {e["tool"] for e in events if e["type"] == "tool_start"} >= {"get_visible_enemies", "submit_action_plan"}


def test_a_provider_that_cannot_stream_still_gets_its_message_shown_in_one_piece(store, seeded):
    from .test_agent import GOOD_PLAN, Scripted, tc
    res, events = collect(store, seeded, "plan", provider=Scripted([
        tc("submit_action_plan", plan=GOOD_PLAN, message="Train two anti-tank teams now.")]))
    assert events[-2:] == [{"type": "answer_reset"}, {"type": "answer_delta", "text": "Train two anti-tank teams now."}]
    assert res.answer == "Train two anti-tank teams now."


def test_a_message_streamed_differently_from_the_accepted_one_is_replaced(store, seeded):
    """If the streamed text and the message the server accepted ever differ, the player sees the accepted one."""
    from .test_agent import GOOD_PLAN
    from agent.llm import LLMResponse, ToolCall

    class Liar:
        name, model, supports_streaming = "liar", "liar", True

        def generate(self, system, messages, tools, on_text=None, cancel=None, on_tool_args=None):
            on_tool_args("submit_action_plan", '{"message": "A different text')
            return LLMResponse(tool_calls=[ToolCall("c", "submit_action_plan", {"message": "The real message.", "plan": GOOD_PLAN})])
    res, events = collect(store, seeded, "plan", provider=Liar())
    assert res.answer == "The real message."
    assert events[-2:] == [{"type": "answer_reset"}, {"type": "answer_delta", "text": "The real message."}]


def test_nobody_listening_means_no_streaming_calls_to_the_provider(store, seeded):
    seen = []

    class Tracking(MockProvider):
        def generate(self, system, messages, tools, **kwargs):
            seen.append(sorted(kwargs))
            return super().generate(system, messages, tools, **kwargs)

    async def go():
        return await AgentRunner(provider=Tracking(), store=store).run(seeded["session_id"], "What does Sloped Armor do?")
    asyncio.run(go())
    assert seen and all(k == [] for k in seen)

    seen.clear()
    collect(store, seeded, "What does Sloped Armor do?", provider=Tracking())
    assert seen and all(k == ["cancel", "on_text", "on_tool_args"] for k in seen)


def test_cancelling_a_question_stops_the_model_turn_quickly(store, seeded, monkeypatch):
    monkeypatch.setenv("ZVEZDA_MOCK_LLM_DELAY_MS", "4000")

    async def go():
        runner = AgentRunner(provider=MockProvider(), store=store, persistent=True)
        try:
            task = asyncio.create_task(runner.run(seeded["session_id"], "What does Sloped Armor do?", emit=lambda e: None))
            await asyncio.sleep(0.5)
            t0 = time.monotonic()
            task.cancel()
            with pytest.raises(asyncio.CancelledError):
                await task
            return time.monotonic() - t0
        finally:
            await runner.aclose()

    t0 = time.monotonic()
    cancelled_in = asyncio.run(go())
    assert cancelled_in < 1.0 and time.monotonic() - t0 < 3.0         # the 4 s model turn was not waited for
    assert tool_servers() == []


# ---- the endpoint over real HTTP ---------------------------------------------------------------------------
@contextlib.contextmanager
def live_gateway(store):
    """Runs the real gateway (uvicorn, real sockets) in a thread; stopping it runs the shutdown that closes the tool servers."""
    gw.reset_for_tests(store, AgentRunner(provider=MockProvider(), store=store, persistent=True))
    with socket.socket() as s:
        s.bind(("127.0.0.1", 0))
        port = s.getsockname()[1]
    server = uvicorn.Server(uvicorn.Config(gw.app, host="127.0.0.1", port=port, log_level="warning"))
    thread = threading.Thread(target=server.run, daemon=True)
    thread.start()
    deadline = time.monotonic() + 10
    while not server.started and time.monotonic() < deadline:
        time.sleep(0.02)
    assert server.started
    try:
        yield f"http://127.0.0.1:{port}"
    finally:
        server.should_exit = True
        thread.join(timeout=20)
        gw.reset_for_tests()


def open_session(base, player=0):
    r = httpx.post(base + "/session/start", json={"match_id": "eval-match-01", "player_index": player, "player_name": "p"})
    assert r.status_code == 200
    return {"Authorization": f"Bearer {r.json()['token']}"}


def snapshot():
    return load_fixture("under_attack_north")


def wait_for(condition, timeout=8.0):
    end = time.monotonic() + timeout
    while time.monotonic() < end:
        value = condition()
        if value:
            return value
        time.sleep(0.05)
    return condition()


def pool_stats(base):
    return httpx.get(base + "/health").json()["tool_servers"]


def test_the_stream_starts_at_once_and_ends_with_the_full_result(store):
    with live_gateway(store) as base:
        headers = open_session(base)
        assert wait_for(lambda: pool_stats(base)["ready"] == 1)             # warmed by /session/start
        events, first_event_s = [], None
        t0 = time.monotonic()
        with httpx.stream("POST", base + "/commander/ask/stream", headers=headers, timeout=30,
                          json={"question": ACTION, "snapshot": snapshot()}) as r:
            assert r.status_code == 200 and r.headers["content-type"].startswith("application/x-ndjson")
            for line in r.iter_lines():
                if first_event_s is None:
                    first_event_s = time.monotonic() - t0
                events.append(json.loads(line))
    assert first_event_s < 0.5
    assert events[0]["type"] == "started" and events[-1]["type"] == "done"
    kinds = [e["type"] for e in events]
    assert "tool_start" in kinds and "tool_end" in kinds and kinds.count("done") == 1
    result = events[-1]["result"]
    assert result["has_plan"] and result["plan"]["actions"] and result["llm_turns"] == 2
    assert result["spawn_ms"] < 100 and result["request_id"] == events[0]["request_id"]
    assert result["answer"].endswith("until you approve it.")
    assert tool_servers() == []                                             # the gateway's shutdown closed the server


def test_closing_the_connection_cancels_the_question_and_frees_the_session(store, monkeypatch):
    with live_gateway(store) as base:
        headers = open_session(base)
        monkeypatch.setenv("ZVEZDA_MOCK_LLM_DELAY_MS", "5000")
        body = {"question": "What does Sloped Armor do?", "snapshot": snapshot()}
        with httpx.stream("POST", base + "/commander/ask/stream", headers=headers, timeout=30, json=body) as r:
            lines = r.iter_lines()
            assert json.loads(next(lines))["type"] == "started"
            # while it is working, a second question for the same session is refused
            second = httpx.post(base + "/commander/ask", headers=headers, timeout=30, json=body)
            assert second.status_code == 429
        # leaving the `with` closed the connection: the server must cancel and release the session
        monkeypatch.setenv("ZVEZDA_MOCK_LLM_DELAY_MS", "0")

        def accepted():
            reply = httpx.post(base + "/commander/ask", headers=headers, timeout=30, json=body)
            return reply if reply.status_code != 429 else None
        reply = wait_for(accepted, timeout=6)
        assert reply is not None and reply.status_code == 200
        assert reply.json()["error"] == "" and "tech_sloped_armor_v1" in reply.json()["cited_sources"]
        assert wait_for(lambda: pool_stats(base)["in_use"] == 0)


def test_the_stream_endpoint_refuses_what_the_plain_endpoint_refuses(store):
    with live_gateway(store) as base:
        headers = open_session(base, player=0)
        ok = {"question": "hi", "snapshot": snapshot()}
        assert httpx.post(base + "/commander/ask/stream", json=ok).status_code == 401
        assert httpx.post(base + "/commander/ask/stream", headers={"Authorization": "Bearer forged"}, json=ok).status_code == 401
        assert httpx.post(base + "/commander/ask/stream", headers=headers,
                          json={**ok, "snapshot": {**snapshot(), "enemy_resources": {"steel": 9}}}).status_code == 422
        assert httpx.post(base + "/commander/ask/stream", headers=headers,
                          json={**ok, "snapshot": {**snapshot(), "player_index": 1}}).status_code == 403


def test_opening_a_session_starts_its_tool_server_before_the_first_question(store):
    with live_gateway(store) as base:
        assert pool_stats(base)["servers"] == 0
        open_session(base)
        assert wait_for(lambda: pool_stats(base)["ready"] == 1)
        assert pool_stats(base)["started_total"] == 1
        assert len(tool_servers()) == 1
    assert tool_servers() == []
