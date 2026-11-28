"""Persistent MCP tool servers, one per player session.

Starting a Python process, importing the MCP SDK and loading the knowledge index costs about 0.6 s, and
tearing it down another 0.2 s; doing that for every question was most of the non-model latency. The pool keeps
one server process per session alive between questions.

Identity binding is unchanged: a process is started for exactly one session (ZVEZDA_SESSION) and serves
only that session for its whole life, so "one process = one session" still holds. What the process cannot know
at start-up - which question is being answered - is read from the store on every call (see
mcp_server.server.request_id), never from a tool argument.

Lifecycle: started lazily (or by warm()), reused while busy or recently used, closed after an idle TTL, closed
least-recently-used first when the pool is full, replaced when it dies or hangs, closed cleanly on shutdown.

Why each server runs in its own task: the MCP client keeps anyio task groups open, and an anyio scope must be
exited by the task that entered it. A dedicated worker task enters the client, waits until it is told to stop,
and exits it - so requests from any task can use the client, and shutdown from any task is safe.
"""
from __future__ import annotations

import asyncio
import contextlib
import sys
import time
from contextlib import asynccontextmanager
from pathlib import Path
from typing import Any

from mcp import Client
from mcp.client.stdio import StdioServerParameters

from common import config
from common.store import Store

AI_DIR = Path(__file__).resolve().parent.parent


class PoolBusy(RuntimeError):
    """Every server slot is in use by a question that is still being answered."""


class ServerStartError(RuntimeError):
    pass


class ServerHandle:
    """One running tool server (one process) for one session."""

    _generation = 0

    def __init__(self, session_id: str, params: StdioServerParameters):
        ServerHandle._generation += 1
        self.generation = ServerHandle._generation
        self.session_id = session_id
        self.client: Client | None = None
        self.tools: list = []
        self.prepared: Any = None            # filled by the agent: tool specs and argument validators
        self.error: BaseException | None = None
        self.broken = False                  # set after a failed or timed-out call: never reuse this server
        self.in_use = 0
        self.last_used = time.monotonic()
        self.ready = asyncio.Event()
        self._stop = asyncio.Event()
        self._params = params
        self.task = asyncio.get_running_loop().create_task(self._run(), name=f"mcp-server-{session_id}")

    @property
    def alive(self) -> bool:
        return not self.broken and not self.task.done()

    async def _run(self) -> None:
        try:
            async with Client(self._params) as client:
                self.client = client
                self.tools = (await client.list_tools()).tools
                self.ready.set()
                await self._stop.wait()
        except asyncio.CancelledError:
            raise
        except (KeyboardInterrupt, SystemExit):
            raise
        except BaseException as exc:       # includes the ExceptionGroup the transport raises when the process dies
            self.error = exc
        finally:
            self.broken = True
            self.ready.set()               # wake anyone waiting for a server that failed to start

    async def close(self, timeout: float = 5.0) -> None:
        """Asks the worker to leave the client context (which ends the process) and waits for it."""
        self.broken = True
        self._stop.set()
        try:
            await asyncio.wait_for(asyncio.shield(self.task), timeout)
        except BaseException as exc:
            if isinstance(exc, (KeyboardInterrupt, SystemExit)):
                raise
            self.task.cancel()
            with contextlib.suppress(BaseException):
                await self.task


class PoolSession:
    """What the agent holds during one question: the tools and a call method that survives a dead server."""

    def __init__(self, pool: "SessionServerPool", handle: ServerHandle, spawn_ms: float):
        self._pool = pool
        self._handle = handle
        self.spawn_ms = spawn_ms

    @property
    def tools(self) -> list:
        return self._handle.tools

    @property
    def prepared(self) -> Any:
        return self._handle.prepared

    @prepared.setter
    def prepared(self, value: Any) -> None:
        self._handle.prepared = value

    @property
    def generation(self) -> int:
        return self._handle.generation

    async def call_tool(self, name: str, arguments: dict, timeout: float) -> Any:
        """Calls a tool. A transport failure (the process died) replaces the server and retries once; a timeout
        marks the server broken (it may still be busy) and is raised to the caller."""
        for attempt in (0, 1):
            handle = self._handle
            try:
                return await asyncio.wait_for(handle.client.call_tool(name, arguments), timeout)
            except asyncio.TimeoutError:
                handle.broken = True
                raise
            except asyncio.CancelledError:
                raise
            except Exception:
                handle.broken = True
                if attempt == 1:
                    raise
                self._handle = await self._pool._replace(handle)


class SessionServerPool:
    def __init__(self, store: Store, max_servers: int | None = None, idle_ttl_s: float | None = None,
                 reap_interval_s: float | None = None, slot_wait_s: float | None = None):
        self.store = store
        self.max_servers = max_servers or config.SERVER_POOL_MAX
        self.idle_ttl_s = config.SERVER_IDLE_TTL_S if idle_ttl_s is None else idle_ttl_s
        self.slot_wait_s = config.SERVER_SLOT_WAIT_S if slot_wait_s is None else slot_wait_s
        self.reap_interval_s = reap_interval_s or max(0.05, min(30.0, self.idle_ttl_s / 4 if self.idle_ttl_s else 30.0))
        self._handles: dict[str, ServerHandle] = {}
        self._lock: asyncio.Lock | None = None
        self._reaper: asyncio.Task | None = None
        self._closing: set[asyncio.Task] = set()
        self.started_total = 0
        self.reaped_total = 0
        self.evicted_total = 0
        self.replaced_total = 0
        self.slot_waits_total = 0       # sessions that had to wait for a free slot

    # ---- configuration of the child process ----------------------------------------------------------
    def _params(self, session_id: str) -> StdioServerParameters:
        env = {"ZVEZDA_SESSION": session_id, "ZVEZDA_DB": str(self.store.path), "ZVEZDA_SCOPES": "read,propose",
               "ZVEZDA_GAME_DATA": str(config.GAME_DATA_DIR), "ZVEZDA_INDEX": str(config.INDEX_PATH)}
        # Only configuration is passed on. API keys are deliberately NOT forwarded to the tool server, and the
        # request id is deliberately not passed either: the server reads it from the store per call.
        return StdioServerParameters(command=sys.executable, args=["-m", "mcp_server.server"], env=env, cwd=str(AI_DIR))

    def stats(self) -> dict:
        return {"servers": len(self._handles), "ready": sum(h.ready.is_set() and h.alive for h in self._handles.values()),
                "in_use": sum(h.in_use > 0 for h in self._handles.values()),
                "max_servers": self.max_servers, "idle_ttl_s": self.idle_ttl_s, "started_total": self.started_total,
                "reaped_total": self.reaped_total, "evicted_total": self.evicted_total,
                "replaced_total": self.replaced_total, "slot_waits_total": self.slot_waits_total, "slot_wait_s": self.slot_wait_s}

    def has(self, session_id: str) -> bool:
        h = self._handles.get(session_id)
        return h is not None and h.alive

    # ---- acquiring ------------------------------------------------------------------------------------
    def _guard(self) -> asyncio.Lock:
        if self._lock is None:
            self._lock = asyncio.Lock()
        return self._lock

    def _ensure_reaper(self) -> None:
        if self.idle_ttl_s > 0 and (self._reaper is None or self._reaper.done()):
            self._reaper = asyncio.get_running_loop().create_task(self._reap_loop(), name="mcp-pool-reaper")

    def _close_in_background(self, handle: ServerHandle) -> None:
        task = asyncio.get_running_loop().create_task(handle.close())
        self._closing.add(task)
        task.add_done_callback(self._closing.discard)

    async def _make_room(self) -> None:
        while len(self._handles) >= self.max_servers:
            idle = [h for h in self._handles.values() if h.in_use == 0]
            if not idle:
                raise PoolBusy(f"all {self.max_servers} tool servers are busy")
            victim = min(idle, key=lambda h: h.last_used)
            del self._handles[victim.session_id]
            self.evicted_total += 1
            self._close_in_background(victim)
        # A server that is still shutting down is a process too: wait for it, so that "at most max_servers alive" holds for the processes, not just for the handles
        # (found by the phase 12 load test: 24 players on a pool of 16 had 29 processes alive at the peak).
        while self._closing and len(self._handles) + len(self._closing) >= self.max_servers:
            await asyncio.wait(set(self._closing), timeout=5.0, return_when=asyncio.FIRST_COMPLETED)

    async def _start(self, session_id: str) -> ServerHandle:
        await self._make_room()
        handle = ServerHandle(session_id, self._params(session_id))
        self._handles[session_id] = handle
        self.started_total += 1
        return handle

    async def _ready(self, handle: ServerHandle) -> None:
        try:
            await asyncio.wait_for(handle.ready.wait(), config.SERVER_START_TIMEOUT_S)
        except asyncio.TimeoutError:
            handle.broken = True
            raise ServerStartError("the tool server did not start in time")
        if handle.client is None or not handle.alive:
            raise ServerStartError("the tool server failed to start: " + (type(handle.error).__name__ if handle.error else "unknown"))

    @asynccontextmanager
    async def session(self, session_id: str, wait: bool = True):
        """Yields a PoolSession bound to this player's own server, starting it first if needed. A full pool of busy servers
        makes it wait for a slot (`wait=False`: give up at once, as a warm-up should)."""
        t0 = time.perf_counter()
        self._ensure_reaper()
        # With every server busy a new session waits (outside the lock, so releases can happen) for a slot, up to slot_wait_s.
        deadline = time.monotonic() + (self.slot_wait_s if wait else 0.0)
        waited = False
        while True:
            async with self._guard():
                handle = self._handles.get(session_id)
                if handle is not None and not handle.alive:
                    self._handles.pop(session_id, None)
                    self._close_in_background(handle)
                    handle = None
                try:
                    if handle is None:
                        handle = await self._start(session_id)
                except PoolBusy:
                    if time.monotonic() >= deadline:
                        raise
                    handle = None
                if handle is not None:
                    handle.in_use += 1
                    break
            if not waited:
                waited = True
                self.slot_waits_total += 1
            await asyncio.sleep(0.02)
        try:
            await self._ready(handle)
        except BaseException:
            await self._release(handle)
            raise
        sess = PoolSession(self, handle, round((time.perf_counter() - t0) * 1000, 1))
        try:
            yield sess
        finally:
            await self._release(sess._handle)

    async def _release(self, handle: ServerHandle) -> None:
        async with self._guard():
            handle.in_use = max(0, handle.in_use - 1)
            handle.last_used = time.monotonic()
            if not handle.alive and self._handles.get(handle.session_id) is handle:
                del self._handles[handle.session_id]
                self._close_in_background(handle)

    async def _replace(self, old: ServerHandle) -> ServerHandle:
        """A server failed during a call: start a fresh one for the same session and hand over the in-use count."""
        async with self._guard():
            if self._handles.get(old.session_id) is old:
                del self._handles[old.session_id]
            old.in_use = max(0, old.in_use - 1)
            self._close_in_background(old)
            new = await self._start(old.session_id)
            new.in_use += 1
            self.replaced_total += 1
        await self._ready(new)
        return new

    async def warm(self, session_id: str) -> None:
        """Starts the server for a session ahead of its first question (called when a session opens)."""
        async with self.session(session_id, wait=False):          # a warm-up never queues behind real questions
            pass

    # ---- closing --------------------------------------------------------------------------------------
    async def close(self, session_id: str) -> None:
        async with self._guard():
            handle = self._handles.pop(session_id, None)
        if handle is not None:
            await handle.close()

    async def invalidate(self, session_id: str) -> None:
        """Drops a session's server without waiting for it to finish (after a cancelled or timed-out question)."""
        async with self._guard():
            handle = self._handles.pop(session_id, None)
        if handle is not None:
            handle.broken = True
            self._close_in_background(handle)

    async def close_all(self) -> None:
        if self._reaper is not None:
            self._reaper.cancel()
            with contextlib.suppress(BaseException):
                await self._reaper
            self._reaper = None
        async with self._guard():
            handles = list(self._handles.values())
            self._handles.clear()
        pending = list(self._closing)
        await asyncio.gather(*(h.close() for h in handles), *pending, return_exceptions=True)

    async def _reap_loop(self) -> None:
        while True:
            await asyncio.sleep(self.reap_interval_s)
            now = time.monotonic()
            async with self._guard():
                stale = [h for h in self._handles.values() if h.in_use == 0 and now - h.last_used > self.idle_ttl_s]
                for h in stale:
                    del self._handles[h.session_id]
                    self.reaped_total += 1
                    self._close_in_background(h)
