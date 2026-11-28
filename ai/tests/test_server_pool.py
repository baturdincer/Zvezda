"""The persistent tool-server pool: reuse, isolation, lifecycle, and the request id that must come from the store."""
import asyncio
import json
import os
import signal
import time

import pytest

from agent.agent_runner import AgentRunner
from agent.llm import LLMResponse
from agent.llm.mock_provider import MockProvider
from agent.server_pool import PoolBusy, SessionServerPool

from .conftest import load_fixture

pytestmark = pytest.mark.skipif(not os.path.isdir("/proc"), reason="counts child processes through /proc")
ACTION = "Enemy tanks are attacking from the west. What should I do to defend?"


def tool_servers() -> list[int]:
    """PIDs of the MCP server child processes of this test process."""
    me, pids = os.getpid(), []
    for name in os.listdir("/proc"):
        if not name.isdigit():
            continue
        try:
            with open(f"/proc/{name}/stat") as fh:
                ppid = int(fh.read().rsplit(")", 1)[1].split()[1])
            if ppid != me:
                continue
            with open(f"/proc/{name}/cmdline", "rb") as fh:
                if b"mcp_server.server" in fh.read():
                    pids.append(int(name))
        except OSError:
            continue
    return pids


async def wait_until(condition, timeout=6.0):
    end = time.monotonic() + timeout
    while time.monotonic() < end:
        if condition():
            return True
        await asyncio.sleep(0.05)
    return condition()


def payload(raw) -> dict:
    return raw.structured_content if raw.structured_content is not None else json.loads(raw.content[0].text)


def new_session(store, fixture="under_attack_north", player=0):
    s = store.create_session("pool-match", player)
    store.put_snapshot(s["session_id"], load_fixture(fixture))
    return s


# ---- reuse -----------------------------------------------------------------------------------------------
def test_one_server_serves_several_questions_and_each_is_logged_under_its_own_request(store, seeded):
    sid = seeded["session_id"]

    async def go():
        runner = AgentRunner(provider=MockProvider(), store=store, persistent=True)
        try:
            first = await runner.run(sid, ACTION)
            second = await runner.run(sid, ACTION)
            return runner.pool.stats(), first, second, len(tool_servers())
        finally:
            await runner.aclose()

    stats, first, second, running = asyncio.run(go())
    assert stats["started_total"] == 1 and running == 1
    assert first.spawn_ms > 100                       # the first question pays for the process start
    assert second.spawn_ms < first.spawn_ms / 5       # the second one does not
    log1, log2 = store.tool_log(first.request_id, sid), store.tool_log(second.request_id, sid)
    assert log1 and log2 and first.request_id != second.request_id
    # a plan proposed during the second question is stored under the second request, not the first
    assert first.plan and second.plan
    assert store.get_proposal(first.request_id, sid) and store.get_proposal(second.request_id, sid)
    assert tool_servers() == []                       # closed on aclose


def test_warm_up_removes_the_start_from_the_first_question(store, seeded):
    sid = seeded["session_id"]

    async def go():
        runner = AgentRunner(provider=MockProvider(), store=store, persistent=True)
        try:
            await runner.warm(sid)
            return await runner.run(sid, "What does Sloped Armor do?")
        finally:
            await runner.aclose()

    res = asyncio.run(go())
    assert res.spawn_ms < 100 and res.error == "" and res.answer


# ---- identity -------------------------------------------------------------------------------------------
def test_each_session_has_its_own_process_bound_to_its_own_state(store):
    a, b = new_session(store, "under_attack_north", 0), new_session(store, "early_economy", 1)

    async def go():
        pool = SessionServerPool(store)
        try:
            async with pool.session(a["session_id"]) as sa, pool.session(b["session_id"]) as sb:
                ra = payload(await sa.call_tool("get_player_resources", {}, 10))
                rb = payload(await sb.call_tool("get_player_resources", {}, 10))
                return ra, rb, sa.generation, sb.generation, len(tool_servers())
        finally:
            await pool.close_all()

    ra, rb, ga, gb, running = asyncio.run(go())
    assert ra["resources"]["steel"] == 320 and rb["resources"]["steel"] == 180
    assert ga != gb and running == 2
    assert tool_servers() == []


def test_two_players_asking_at_the_same_time_each_get_their_own_answer(store):
    a, b = new_session(store, "under_attack_north", 0), new_session(store, "early_economy", 1)

    async def go():
        runner = AgentRunner(provider=MockProvider(), store=store, persistent=True)
        try:
            return await asyncio.gather(runner.run(a["session_id"], "How are my resources and economy?"),
                                        runner.run(b["session_id"], "How are my resources and economy?"))
        finally:
            await runner.aclose()

    ra, rb = asyncio.run(go())
    assert "320 steel" in ra.answer and "180 steel" in rb.answer
    assert "180 steel" not in ra.answer and "320 steel" not in rb.answer


def test_request_id_comes_from_the_store_and_cannot_be_chosen_by_the_caller(store, seeded):
    """The server is reused across questions: the request id is read per call, and an argument named request_id is ignored."""
    sid = seeded["session_id"]
    plan = {"summary": "s", "confidence": 0.7, "actions": [{"action_type": "RESEARCH", "tech_id": "ap_rounds", "reason": "r"}]}

    async def go():
        pool = SessionServerPool(store)
        try:
            async with pool.session(sid) as s:
                store.set_active_request(sid, "req-A")
                await s.call_tool("get_army_status", {}, 10)
                await s.call_tool("submit_action_plan", {"plan": plan, "message": "m", "request_id": "evil"}, 10)
                store.set_active_request(sid, "req-B")
                await s.call_tool("get_army_status", {}, 10)
                await s.call_tool("submit_action_plan", {"plan": {**plan, "summary": "second"}, "message": "m"}, 10)
        finally:
            await pool.close_all()

    asyncio.run(go())
    assert store.get_proposal("req-A", sid)["summary"] == "s"
    assert store.get_proposal("req-B", sid)["summary"] == "second"
    assert store.get_proposal("evil", sid) is None
    assert [r["tool"] for r in store.tool_log("req-A", sid)] == ["get_army_status", "submit_action_plan"]
    assert [r["tool"] for r in store.tool_log("req-B", sid)] == ["get_army_status", "submit_action_plan"]
    assert store.tool_log("evil", sid) == []


def test_active_request_is_cleared_after_each_question(store, seeded):
    sid = seeded["session_id"]

    async def go():
        runner = AgentRunner(provider=MockProvider(), store=store)
        return await runner.run(sid, "What does Sloped Armor do?")

    asyncio.run(go())
    assert store.active_request(sid) is None


# ---- lifecycle ------------------------------------------------------------------------------------------
def test_idle_server_is_closed_after_the_ttl_but_a_busy_one_is_not(store):
    a, b = new_session(store), new_session(store, player=1)

    async def go():
        pool = SessionServerPool(store, idle_ttl_s=0.5, reap_interval_s=0.1)
        try:
            await pool.warm(a["session_id"])
            async with pool.session(b["session_id"]):
                await asyncio.sleep(1.2)                         # b is in use for longer than the TTL
                a_alive, b_alive = pool.has(a["session_id"]), pool.has(b["session_id"])
            return a_alive, b_alive, pool.stats(), await wait_until(lambda: len(tool_servers()) <= 1)
        finally:
            await pool.close_all()

    a_alive, b_alive, stats, closed = asyncio.run(go())
    assert not a_alive and b_alive
    assert stats["reaped_total"] == 1 and closed


def test_least_recently_used_idle_server_is_evicted_and_a_full_busy_pool_says_so(store):
    s1, s2, s3, s4 = (new_session(store, player=i) for i in range(4))

    async def go():
        pool = SessionServerPool(store, max_servers=2, idle_ttl_s=0, slot_wait_s=0)
        try:
            await pool.warm(s1["session_id"])
            await pool.warm(s2["session_id"])
            await pool.warm(s3["session_id"])                    # evicts s1, the least recently used
            alive = [pool.has(x["session_id"]) for x in (s1, s2, s3)]
            busy = None
            async with pool.session(s2["session_id"]), pool.session(s3["session_id"]):
                try:
                    await pool.warm(s4["session_id"])
                except PoolBusy as exc:
                    busy = str(exc)
            return alive, busy, pool.stats()
        finally:
            await pool.close_all()

    alive, busy, stats = asyncio.run(go())
    assert alive == [False, True, True] and stats["evicted_total"] == 1
    assert busy and "busy" in busy


def test_a_server_that_died_is_replaced_and_the_call_still_succeeds(store, seeded):
    sid = seeded["session_id"]

    async def go():
        pool = SessionServerPool(store)
        try:
            async with pool.session(sid) as s:
                first = payload(await s.call_tool("get_player_resources", {}, 10))
                generation = s.generation
                (pid,) = tool_servers()
                os.kill(pid, signal.SIGKILL)
                await asyncio.sleep(0.3)
                again = payload(await s.call_tool("get_player_resources", {}, 10))
                return first, again, generation, s.generation, pool.stats(), tool_servers()
        finally:
            await pool.close_all()

    first, again, g1, g2, stats, running = asyncio.run(go())
    assert first["resources"] == again["resources"]
    assert g2 != g1 and stats["replaced_total"] == 1 and len(running) == 1


def test_a_server_whose_worker_stopped_is_started_again_on_the_next_question(store, seeded):
    sid = seeded["session_id"]

    async def go():
        pool = SessionServerPool(store)
        try:
            await pool.warm(sid)
            handle = pool._handles[sid]
            handle.task.cancel()
            await asyncio.sleep(0.3)
            assert not pool.has(sid)
            async with pool.session(sid) as s:
                await s.call_tool("get_army_status", {}, 10)
                return handle.generation, s.generation, pool.stats()["started_total"]
        finally:
            await pool.close_all()

    old, new, started = asyncio.run(go())
    assert new != old and started == 2


def test_closing_the_pool_ends_every_server_process(store):
    sessions = [new_session(store, player=i) for i in range(3)]

    async def go():
        pool = SessionServerPool(store)
        for s in sessions:
            await pool.warm(s["session_id"])
        running = len(tool_servers())
        await pool.close_all()
        return running, tool_servers()

    running, after = asyncio.run(go())
    assert running == 3 and after == []


class SlowProvider:
    name, model = "slow", "slow"

    def generate(self, system, messages, tools):
        time.sleep(1.0)
        return LLMResponse(text="late")


def test_a_cancelled_question_drops_its_server_and_the_next_question_works(store, seeded):
    sid = seeded["session_id"]

    async def go():
        runner = AgentRunner(provider=SlowProvider(), store=store, persistent=True)
        try:
            task = asyncio.create_task(runner.run(sid, "anything"))
            await asyncio.sleep(0.4)
            task.cancel()
            with pytest.raises(asyncio.CancelledError):
                await task
            dropped = not runner.pool.has(sid)
            active = store.active_request(sid)
            runner.provider = MockProvider()
            after = await runner.run(sid, "What does Sloped Armor do?")
            return dropped, active, after
        finally:
            await runner.aclose()

    dropped, active, after = asyncio.run(go())
    assert dropped and active is None and after.error == "" and "tech_sloped_armor_v1" in after.cited_sources
    assert tool_servers() == []


def test_the_cap_holds_for_the_processes_not_only_for_the_handles_under_a_burst(store):
    """Phase 12 load test finding: evicted servers were closed in the background while new ones started, so 24 players on a pool of 16 had 29 processes alive at the peak.
    Now an evicted server that is still shutting down counts against the cap: the number of live tool-server processes never goes above max_servers."""
    sessions = [new_session(store, player=i) for i in range(6)]
    peak = 0

    async def go():
        nonlocal peak
        pool = SessionServerPool(store, max_servers=2, idle_ttl_s=0, slot_wait_s=30)
        stop = False

        async def watch():
            nonlocal peak
            while not stop:
                peak = max(peak, len(tool_servers()))
                await asyncio.sleep(0.01)

        watcher = asyncio.create_task(watch())
        try:
            async def one(s):
                for _ in range(2):
                    async with pool.session(s["session_id"]):
                        await asyncio.sleep(0.05)
            await asyncio.gather(*[one(s) for s in sessions])
        finally:
            stop = True
            await watcher
            await pool.close_all()
        return pool.stats()

    stats = asyncio.run(go())
    assert stats["evicted_total"] >= 4, "the burst really did evict (otherwise the test proves nothing)"
    assert peak <= 2, f"{peak} tool-server processes alive at once on a pool of 2"
