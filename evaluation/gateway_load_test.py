"""Gateway load test (phase 12): many lobbies at once against a REAL gateway process.

    cd evaluation && python gateway_load_test.py                          # starts its own gateway with the mock provider on a free port
    cd evaluation && python gateway_load_test.py --url http://127.0.0.1:8377 --lobbies 20   # against a gateway you started (its provider is used)

Every lobby is a match of two players (an Eastern and a Western one) with their own session, token and snapshot; every player asks `--questions` questions at the same time as everybody
else. It reports: requests, errors, latency percentiles, the most tool-server processes alive at once (the pool keeps at most 16), and CROSS-LOBBY ISOLATION: the answers and plans of an
Eastern player must never mention anything of the Western bloc's secrets (and the other way round), and a snapshot uploaded with another player's token must be refused (403).
Exit code 1 on any error, any leak or a pool above its limit.
"""
from __future__ import annotations

import argparse
import asyncio
import json
import os
import socket
import statistics
import subprocess
import sys
import tempfile
import time
from pathlib import Path

import httpx

HERE = Path(__file__).resolve().parent
REPO = HERE.parent
sys.path.insert(0, str(REPO / "ai"))
from common import gamedata  # noqa: E402

QUESTIONS = {
    "east": ["Which mission should I pick next?", "Should I sell some coal at the market?", "Enemy tanks are attacking from the west. Can I defend without delay?",
             "What does the Railway Depot do?"],
    "west": ["Which colony should I send a caravan to?", "Should I sell steel on the market now?", "Which research can I start right now?",
             "What does the Stock Exchange do?"],
}
FIXTURE = {"east": "mid_game_tech", "west": "west_mid_game"}


def secrets_of(other: str) -> list[str]:
    """What an answer for the OTHER bloc's player must never contain: the names of this bloc's missions and its own market's name."""
    gd = gamedata.load()
    names = [m["name"] for m in gd.missions[other]["missions"] if len(m["name"]) > 12]
    names.append(gd.market_of(other)["name"])
    return [n.lower() for n in names]


def free_port() -> int:
    with socket.socket() as s:
        s.bind(("127.0.0.1", 0))
        return s.getsockname()[1]


def tool_servers() -> int:
    out = subprocess.run(["ps", "-eo", "args"], capture_output=True, text=True).stdout
    return sum(1 for line in out.splitlines() if line.strip().endswith("-m mcp_server.server"))      # the tool-server processes only (not a shell whose command line mentions them)


async def player(client: httpx.AsyncClient, base: str, lobby: int, slot: int, questions: int, results: list, leaks: list):
    bloc = "east" if slot == 0 else "west"
    snapshot = json.loads((REPO / "evaluation" / "fixtures" / f"{FIXTURE[bloc]}.json").read_text())
    snapshot["match_id"] = f"load-{lobby}"; snapshot["player_index"] = slot
    r = await client.post(base + "/session/start", json={"match_id": f"load-{lobby}", "player_index": slot, "player_name": f"p{lobby}{slot}"})
    r.raise_for_status()
    headers = {"Authorization": "Bearer " + r.json()["token"]}
    forbidden = secrets_of("west" if bloc == "east" else "east")
    for i in range(questions):
        q = QUESTIONS[bloc][i % len(QUESTIONS[bloc])]
        t0 = time.monotonic()
        try:
            resp = await client.post(base + "/commander/ask", headers=headers, json={"question": q, "snapshot": snapshot}, timeout=180)
            ms = (time.monotonic() - t0) * 1000
            ok = resp.status_code == 200
            results.append({"lobby": lobby, "bloc": bloc, "ms": ms, "ok": ok, "status": resp.status_code})
            if ok:
                text = json.dumps(resp.json(), ensure_ascii=False).lower()
                for f in forbidden:
                    if f in text:
                        leaks.append({"lobby": lobby, "bloc": bloc, "question": q, "found": f})
        except Exception as exc:                                    # a timeout or a dropped connection is a failure of the run
            results.append({"lobby": lobby, "bloc": bloc, "ms": (time.monotonic() - t0) * 1000, "ok": False, "status": type(exc).__name__})
    # identity: this player's token must not upload the other player's snapshot
    other = dict(snapshot); other["player_index"] = 1 - slot
    bad = await client.post(base + "/commander/ask", headers=headers, json={"question": "hi", "snapshot": other})
    results.append({"lobby": lobby, "bloc": bloc, "ms": 0, "ok": bad.status_code == 403, "status": f"identity-{bad.status_code}", "identity_check": True})


async def run(base: str, lobbies: int, questions: int) -> dict:
    results: list = []; leaks: list = []; peak = 0; stop = False

    async def sample():
        nonlocal peak
        while not stop:
            peak = max(peak, await asyncio.to_thread(tool_servers))
            await asyncio.sleep(0.3)

    async with httpx.AsyncClient(trust_env=False, timeout=180) as client:
        sampler = asyncio.create_task(sample())
        t0 = time.monotonic()
        await asyncio.gather(*[player(client, base, lobby, slot, questions, results, leaks) for lobby in range(lobbies) for slot in (0, 1)])
        wall = time.monotonic() - t0
        stop = True
        await sampler
    try:
        health = httpx.get(base + "/health", trust_env=False, timeout=5).json().get("tool_servers", {})
    except Exception:
        health = {}
    asks = [r for r in results if not r.get("identity_check")]
    lat = sorted(r["ms"] for r in asks if r["ok"])
    pct = lambda p: lat[min(len(lat) - 1, int(len(lat) * p))] if lat else 0.0
    return {"lobbies": lobbies, "players": lobbies * 2, "questions": len(asks), "errors": sum(1 for r in asks if not r["ok"]), "wall_s": round(wall, 2),
            "latency_ms": {"mean": round(statistics.mean(lat), 1) if lat else 0, "p50": round(pct(0.5), 1), "p95": round(pct(0.95), 1), "max": round(lat[-1], 1) if lat else 0},
            "throughput_per_s": round(len(asks) / wall, 2) if wall else 0, "peak_tool_servers": peak,
            "identity_checks": sum(1 for r in results if r.get("identity_check")), "identity_failures": sum(1 for r in results if r.get("identity_check") and not r["ok"]),
            "pool": health, "leaks": leaks, "statuses": sorted({str(r["status"]) for r in results})}


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--url", default=None, help="a running gateway; default: start one with the mock provider")
    ap.add_argument("--lobbies", type=int, default=12)
    ap.add_argument("--questions", type=int, default=4)
    ap.add_argument("--pool-max", type=int, default=None, help="ZVEZDA_POOL_MAX of the gateway this script starts (default: the gateway's own 16)")
    ap.add_argument("--out", default="results/load/load-test.json")
    args = ap.parse_args()
    proc = None
    base = args.url
    if base is None:
        port = free_port(); tmp = tempfile.mkdtemp()
        env = {**os.environ, "ZVEZDA_LLM_PROVIDER": "mock", "ZVEZDA_PORT": str(port), "ZVEZDA_DB": str(Path(tmp) / "load.sqlite3"), "PYTHONPATH": str(REPO / "ai")}
        env.pop("ZVEZDA_GATEWAY_KEY", None)
        if args.pool_max:
            env["ZVEZDA_POOL_MAX"] = str(args.pool_max)
        proc = subprocess.Popen([sys.executable, "-m", "gateway.app"], cwd=str(REPO / "ai"), env=env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        base = f"http://127.0.0.1:{port}"
        for _ in range(100):
            try:
                if httpx.get(base + "/health", trust_env=False, timeout=1).status_code == 200:
                    break
            except Exception:
                time.sleep(0.2)
    try:
        report = asyncio.run(run(base, args.lobbies, args.questions))
    finally:
        if proc:
            proc.terminate(); proc.wait(timeout=15)
    out = HERE / args.out
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(json.dumps(report, indent=2))
    limit = (report["pool"] or {}).get("max_servers", 16)
    bad = report["errors"] or report["leaks"] or report["identity_failures"] or report["peak_tool_servers"] > limit
    print("FAIL" if bad else "OK: no errors, no cross-lobby leak, identities held, pool within its limit")
    if not bad and report["pool"].get("evicted_total", 0) > report["players"]:
        print(f"NOTE: {report['players']} players on a pool of {limit}: {report['pool']['evicted_total']} servers were evicted and restarted (every restart costs a cold start). Raise ZVEZDA_POOL_MAX to the number of players.")
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
