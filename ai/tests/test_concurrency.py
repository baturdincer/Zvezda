"""Many matches at once through one gateway: twenty players in ten rooms ask questions at the same time.
No question times out, the tool-server pool never exceeds its limit, a full pool makes sessions wait instead of fail, and
nobody ever sees another player's state (the isolation tests of the single-session case, multiplied)."""
import asyncio
import contextlib
import socket
import threading
import time

import httpx
import pytest
import uvicorn

from agent.agent_runner import AgentRunner
from agent.llm.mock_provider import MockProvider
from agent.server_pool import SessionServerPool
from gateway import app as gw

from .conftest import load_fixture

ROOMS, PER_ROOM = 10, 2
POOL_MAX = 6


@contextlib.contextmanager
def gateway(store, pool_max=POOL_MAX, slot_wait_s=30.0):
    pool = SessionServerPool(store, max_servers=pool_max, idle_ttl_s=0, slot_wait_s=slot_wait_s)
    gw.reset_for_tests(store, AgentRunner(provider=MockProvider(), store=store, persistent=True, pool=pool))
    with socket.socket() as s:
        s.bind(("127.0.0.1", 0)); port = s.getsockname()[1]
    server = uvicorn.Server(uvicorn.Config(gw.app, host="127.0.0.1", port=port, log_level="warning"))
    thread = threading.Thread(target=server.run, daemon=True)
    thread.start()
    deadline = time.monotonic() + 10
    while not server.started and time.monotonic() < deadline:
        time.sleep(0.02)
    assert server.started
    try:
        yield f"http://127.0.0.1:{port}", pool
    finally:
        server.should_exit = True
        thread.join(timeout=30)
        gw.reset_for_tests()


def steel_of(room: int, seat: int) -> int:
    return 1100 + 97 * (room * PER_ROOM + seat)          # 20 different four-digit stockpiles, none a substring of another


def snapshot_for(room: int, seat: int) -> dict:
    s = load_fixture("under_attack_north" if seat == 0 else "west_under_attack")      # each seat's own bloc: a plan for a bloc whose base lacks the production building is (rightly) sent back
    s["match_id"] = f"room-{room:02d}"                   # the gateway's match id: the room's id, not anything a player typed
    s["player_index"] = seat
    s["faction"] = "east" if seat == 0 else "west"
    s["resources"] = [{"id": r["id"], "amount": steel_of(room, seat) if r["id"] == "steel" else r["amount"]} for r in s["resources"]]
    return s


async def open_all(client):
    players = []
    for room in range(ROOMS):
        for seat in range(PER_ROOM):
            r = await client.post("/session/start", json={"match_id": f"room-{room:02d}", "player_index": seat, "player_name": "p"})
            assert r.status_code == 200
            players.append({"room": room, "seat": seat, "headers": {"Authorization": "Bearer " + r.json()["token"]}})
    return players


QUESTIONS = ["How are my resources and economy?", "What does Sloped Armor do?",
             "Enemy tanks are attacking from the west. What should I do to defend?"]


def test_twenty_players_in_ten_rooms_ask_at_once_without_a_timeout_or_a_leak(store):
    with gateway(store) as (base, pool):
        async def go():
            async with httpx.AsyncClient(base_url=base, timeout=120) as client:
                players = await open_all(client)
                peak = {"servers": 0}

                async def watch():
                    while True:
                        stats = (await client.get("/health")).json()["tool_servers"]
                        peak["servers"] = max(peak["servers"], stats["servers"])
                        await asyncio.sleep(0.05)
                watcher = asyncio.create_task(watch())

                async def play(p):
                    out = []
                    for q in QUESTIONS:
                        r = await client.post("/commander/ask", headers=p["headers"], json={"question": q, "snapshot": snapshot_for(p["room"], p["seat"])})
                        out.append((r.status_code, r.json()))
                    return p, out

                t0 = time.monotonic()
                results = await asyncio.gather(*[play(p) for p in players])
                elapsed = time.monotonic() - t0
                watcher.cancel()
                final = (await client.get("/health")).json()["tool_servers"]
                return players, results, elapsed, peak, final
        players, results, elapsed, peak, final = asyncio.run(go())

    all_numbers = {steel_of(r, s) for r in range(ROOMS) for s in range(PER_ROOM)}
    for p, answers in results:
        mine = steel_of(p["room"], p["seat"])
        for code, body in answers:
            assert code == 200 and not body["error"], body.get("error")                      # nothing refused, nothing timed out
            assert not body["limited_confidence"]
        economy = answers[0][1]["answer"]
        assert f"{mine} steel" in economy                                                    # my own stockpile ...
        for other in all_numbers - {mine}:
            assert str(other) not in "".join(b["answer"] + str(b["plan"]) for _, b in answers)   # ... and nobody else's
        assert answers[2][1]["has_plan"] and answers[2][1]["plan_precheck"]
    assert elapsed < 90, f"{ROOMS * PER_ROOM} players took {elapsed:.0f} s"
    assert peak["servers"] <= POOL_MAX                                                        # the pool limit held all the time
    assert final["max_servers"] == POOL_MAX and final["started_total"] > POOL_MAX             # ... while many more servers came and went
    assert final["slot_waits_total"] > 0                                                      # sessions queued for a free slot


def test_nobody_can_read_another_rooms_log_or_state(store):
    with gateway(store) as (base, _):
        async def go():
            async with httpx.AsyncClient(base_url=base, timeout=60) as client:
                players = await open_all(client)
                mine = {}
                for p in players[:6]:
                    r = await client.post("/commander/ask", headers=p["headers"], json={"question": QUESTIONS[0], "snapshot": snapshot_for(p["room"], p["seat"])})
                    mine[(p["room"], p["seat"])] = r.json()["request_id"]
                leaks = []
                for p in players[:6]:
                    for key, rid in mine.items():
                        if key == (p["room"], p["seat"]):
                            continue
                        body = (await client.get(f"/commander/log/{rid}", headers=p["headers"])).json()
                        if body["tool_log"] or body["security_log"] or body["decisions"]:
                            leaks.append((p["room"], p["seat"], key))
                # a snapshot that names another room or seat is refused (403): identity comes from the token
                p = players[0]
                wrong_room = await client.post("/commander/ask", headers=p["headers"], json={"question": "hi", "snapshot": snapshot_for(5, 0)})
                wrong_seat = await client.post("/commander/ask", headers=p["headers"], json={"question": "hi", "snapshot": snapshot_for(0, 1)})
                own = await client.get(f"/commander/log/{mine[(0, 0)]}", headers=p["headers"])
                return leaks, wrong_room.status_code, wrong_seat.status_code, own.json()
        leaks, wrong_room, wrong_seat, own = asyncio.run(go())
    assert leaks == []
    assert wrong_room == 403 and wrong_seat == 403
    assert own["tool_log"]                                                                   # the owner does see the log


def test_a_full_pool_makes_sessions_wait_and_a_slow_wait_says_busy_instead_of_hanging(store, monkeypatch):
    monkeypatch.setenv("ZVEZDA_MOCK_LLM_DELAY_MS", "600")
    # one slot, patient: three players are served one after the other, none fails
    with gateway(store, pool_max=1, slot_wait_s=30.0) as (base, pool):
        async def patient():
            async with httpx.AsyncClient(base_url=base, timeout=120) as client:
                players = (await open_all(client))[:3]
                rs = await asyncio.gather(*[client.post("/commander/ask", headers=p["headers"], json={"question": QUESTIONS[0], "snapshot": snapshot_for(p["room"], p["seat"])}) for p in players])
                return [r.json() for r in rs], (await client.get("/health")).json()["tool_servers"]
        bodies, stats = asyncio.run(patient())
    assert all(not b["error"] for b in bodies)
    assert stats["servers"] <= 1 and stats["slot_waits_total"] >= 1

    # one slot, impatient: the ones that cannot get a slot in time are told the commander is busy, at once and without hanging
    with gateway(store, pool_max=1, slot_wait_s=0.2) as (base, pool):
        async def impatient():
            async with httpx.AsyncClient(base_url=base, timeout=120) as client:
                players = (await open_all(client))[:3]
                t0 = time.monotonic()
                rs = await asyncio.gather(*[client.post("/commander/ask", headers=p["headers"], json={"question": QUESTIONS[0], "snapshot": snapshot_for(p["room"], p["seat"])}) for p in players])
                return [r.json() for r in rs], time.monotonic() - t0
        bodies, elapsed = asyncio.run(impatient())
    errors = [b["error"] for b in bodies if b["error"]]
    assert errors and all("busy" in e for e in errors)
    assert any(not b["error"] for b in bodies)                                               # the one that got the slot was served
    assert elapsed < 30
