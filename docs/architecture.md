# Architecture

## 1. Components

```
┌───────────────────────── Player 1 PC process: Unity Editor (HOST) ─────────────────────────┐
│  Simulation (state authority)      FogOfWar (player 1)        AiCommanderPanel             │
│  CommandProcessor  ◀── RPC_Command ── PlayerAgent[0]          AiSnapshotBuilder ─┐          │
└───────────────▲──────────────────────────────────────────────────────────────────│─────────┘
                │ Photon Fusion 2 (Host Mode, relay via Photon Cloud)               │ HTTP + bearer token A
┌───────────────┴────────── Player 2 process: standalone .exe (CLIENT) ──┐          ▼
│  replicated state (read only)   FogOfWar (player 2)  AiCommanderPanel  │   ┌──────────────────────────┐
│  PlayerAgent[1] ── RPC_Command ─▶ host               AiSnapshotBuilder ─────▶│ AI Gateway (FastAPI)     │
└─────────────────────────────────────────────────────────────────────────┘ B │  session A │ session B   │
                                                                              │  AgentRunner ── LLM API  │
                                                                              │      │ stdio, one server  │
                                                                              │      ▼ process per ask    │
                                                                              │  Zvezda MCP server        │
                                                                              │  SQLite: snapshots, logs  │
                                                                              │  RAG index (JSON)         │
                                                                              └──────────────────────────┘
```

Both game instances may share one gateway process; each has its own bearer token and therefore its
own session, snapshot and log rows.

## 2. Multiplayer: topology and authority

**Choice: Photon Fusion 2, Host Mode.**

| Question | Answer |
|---|---|
| Who has state authority? | The host instance, over every `NetworkObject`: units, buildings, deposits, `PlayerAgent`s, `MatchState`. |
| What can a client do? | Hold input authority over its own `PlayerAgent` and call `RPC_Command` on it. Nothing else. |
| How is the sender identified? | `[Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]`: Fusion only accepts the RPC from the object's input authority, so the host knows the sender from the object the RPC arrives on. Player identity is never read from a payload. |
| What is validated? | `CommandProcessor.Execute` checks match phase, unit ownership, prerequisites, resources, population, queue capacity, placement, and that an attack target or build location is visible to that player. |
| What is replicated? | `[Networked]` properties: positions, health, state, resources, queues, research, match phase. |

Why Host Mode for this prototype:

- An RTS needs one consistent simulation (resources, combat results, win condition). A single
  authority makes that trivial to reason about and to explain.
- No dedicated server binary to build or host; the demo runs as Editor + one `.exe` on one PC.
- Shared Mode would distribute authority per object, which makes cheating and resource races
  harder to rule out and would need extra arbitration for combat between two players' objects.

Trade-offs, stated plainly:

- **The host process knows everything.** Fog of war for the host player is enforced in the client
  layer (`FogOfWar`, `AiSnapshotBuilder`), not by the network. A cheating host could read memory.
  A dedicated server (Fusion Server Mode) or Fusion interest management would close this.
- **Clients receive hidden objects too.** Host Mode replicates all objects to the client; the client
  hides them. The AI path is still safe because the snapshot is built through `FogOfWar.CanSee`,
  but a modified client could display them. Interest management is the mitigation (future work).
- The host has zero latency; the client sees its orders applied one round trip later.
- If the host leaves, the match ends (no host migration).

Comparison with Photon PUN 2 (required discussion): PUN is client-authoritative by default with a
Master Client; shared RTS state would be validated by convention in RPC handlers on the Master
Client and synchronised through `PhotonView` serialisation and custom properties. Fusion gives a
tick-based simulation with explicit state/input authority, replicated properties with change
detection, and source-restricted RPCs, so "the AI's approved action goes through the same
authoritative path as a click" is enforced by the networking model rather than by discipline.

### One path for every action

```
mouse click ─────────────┐
                         ├─▶ GameCommand ─▶ PlayerAgent.Send ─▶ RPC_Command ─▶ CommandProcessor (host)
approved AI directive ───┘        ▲
                                  └── AiPlanExecutor (after GameActionValidator)
```

There is no second route. `AiPlanExecutor` can only build `GameCommand`s; it has no access to
spawning, to resources or to Fusion.

## 3. AI data flow for one question

1. The player types a question and presses ASK.
2. `AiSnapshotBuilder.Build` creates an `AiSafeSnapshot` from the local player's own entities plus
   whatever `FogOfWar.CanSee` allows. Enemy data is aggregated by type and zone; no coordinates.
3. `AiGatewayClient` posts `{question, snapshot}` with the session's bearer token.
4. The gateway validates the snapshot with a strict model (unknown fields → 422, ids whitelisted),
   checks that it belongs to the token's match and player, and stores it under the session id.
5. `AgentRunner` starts the MCP server as a subprocess bound to that session id and lists its tools.
6. Agent loop (max 8 steps, 14 tool calls): the LLM picks tools; each call's arguments are validated
   against the tool's closed input schema; results go back to the LLM.
7. If the question is actionable, the LLM calls `submit_action_plan`; the tool validates the plan
   against the JSON Schema and stores it as a proposal (errors are returned so the model can repair).
8. The gateway validates the stored proposal again and returns the answer, plan, tool log, sources
   and security flags.
9. Unity runs its own schema check and shows the directive with costs, reasons, confidence and a
   live preview from the validator.
10. APPROVE → `GameActionValidator` checks each action against the state *now* → valid actions become
    commands → the host validates and executes. REJECT → logged, nothing sent.

## 4. Why validate so many times?

| Gate | Question it answers | Where |
|---|---|---|
| Tool argument schema | Did the model call the tool correctly? | agent runtime, MCP SDK |
| ActionPlan schema ×3 | Is the proposal well formed? | MCP tool, gateway, Unity |
| Player approval | Does the human want this? | `AiCommanderPanel` |
| Gameplay validation | Is it legal right now for this player? | `GameActionValidator` |
| Authoritative validation | Is it legal according to the true state? | `CommandProcessor` on the host |

A plan can be structurally perfect and still impossible because the player spent the steel while
reading it. Only the last two gates can know that.

## 5. RAG

Live state comes from MCP live-state tools; stable knowledge comes from retrieval. The index is
built from the same JSON files Unity loads, plus `ai/rag/knowledge/rules.md`:

```
units / buildings / technologies / resources / trade.json / missions/*.json (GameData) + rules.md
        → one chunk per record or section, each with a stable source id
        → normalised word tokens + character trigrams
        → BM25 statistics (index.json, deterministic, content-hashed)
        → search_game_knowledge(query, top_k) → top-k chunks with source ids and scores
```

Retrieval is a hybrid of BM25 (65%) and character-trigram cosine similarity (35%) with a small
alias table (`tank → t34`, `barracks → heavy foundry`) and a bonus when the query contains a record's whole name. Records carry the bloc they belong to and `search(faction=...)` hides the
other bloc's (units, buildings, technologies, missions, market). No neural embedding model is used: for 130
short records a lexical index is reproducible bit for bit, has no download, and the trigram channel
covers spelling variants. This is the "another documented retrieval index" option of the brief.

## 6. Data model ownership

| Data | Owner | Readers |
|---|---|---|
| Balance data (`GameData/*.json`) | repository | Unity, cost tool, RAG index, schema enum test |
| Match state | Fusion host | clients (replicated), snapshot builder (filtered) |
| Snapshot, proposals, tool/security/decision logs | gateway SQLite | MCP server (own session only), evaluation |
| ActionPlan schema | `ai/agent/schemas/action_plan.schema.json` | MCP tool, gateway, mirrored in `ActionPlanSchema.cs` |

## 7. The game systems added after the first prototype (phases 3-11)

| System | Where | Notes for the report |
|---|---|---|
| Unity-free game logic | `UnityRTS/Assets/Scripts/Sim/` (assembly `Zvezda.Sim`, no engine references) | rules, command encoding, plan validation, the map generator, the market, the mission engine and the bot are plain C#, tested by `tools/simtests` with the real JSON data; Unity code only adapts them to the world |
| Data-driven content | `GameData/*.json` + `tools/validate_gamedata.py` | no code names a unit, building, technology, resource or mission; the AI contract, the RAG index, the cost tool and the tests are generated from the same files |
| Generated map | `Sim/Map`, `MapRuntime`, `TerrainView`, `GridPath` | seed + preset + player count are replicated in `MatchState`; each client generates the same ground; deterministic by a SplitMix64 PRNG with one stream per stage |
| Villages and colonies | `Neutrals/Village.cs`, `TradeColony.cs` | host-spawned network objects; the colony keeps its room for goods and which players found it (host side) |
| Market and caravans | `Sim/Trade/*`, `Core/MarketState.cs`, `UnitEntity` caravan state | `MarketState` publishes prices, trend and quota in `NetworkArray`s; commands `MarketTrade` and `StartRoute`; `TradeRules` is the one legality check used by the host, the AI validator and the bot |
| Missions | `Sim/Missions/*`, `Core/MissionSystem.cs`, `MissionPanel` | `MissionHub` (pure) routes host events to the player they belong to; state mirrored into three `NetworkArray`s per player; commands `ActivateMission` and `ClaimMission`; modifiers are added to the technology effects in `Rules.Effect` |
| Computer opponent | `Sim/Bot/*`, `Bot/BotController.cs`, `bots/*.json` | managers (economy, production, military, scouting, villages, trade, missions) that return `GameCommand`s; executed through `CommandProcessor` like a human's; no bonus, no hidden knowledge (`UnityBotView` passes the sight rule) |
| Situation for the AI | `ai/common/phase.py`, tool `get_game_phase`, the soft mask in `rules.validate_actions` | the gateway turns the filtered snapshot into a phase (under attack, enemy army destroyed, army advantage, population cap, early economy, idle stockpile, steady), the army ratio against the enemy IN SIGHT, and a list of actions that are legal but make no sense; the game contributes only two own-state counters (`enemy_kills_recent`, `seconds_since_enemy_seen`) |
| Bot arena | `Bot/BotArena.cs`, `Sim/Stats/MatchStats.cs`, `tools/arena_summary.py` | two bots, many matches, a CSV per match; the balance numbers for the report |

### What the AI is told about these systems

`AiSnapshotBuilder` adds only filtered, own-state sections: `visible_neutrals` (villages and colonies the player has found, by zone, never a position - `NeutralReport`), `trade_colonies` (found colonies, kind, road
length, what they buy - `TradeReport`), `market` (the player's own bloc market; prices are public), `caravans` (own units) and `missions` (own tree). Every one has a strict model on the gateway (extra fields refused,
zones must be explored, ids must belong to the player's own bloc) and a test; the table is in `evaluation/security-tests.md`.

## 8. Known limitations

- Host Mode fog of war is client-enforced (see section 2). Since phase 11 this includes the replicated mission arrays, the market arrays and the caravan fields, which reach every peer like the stockpile does: the game's own
  screens, the AI snapshot and the tools read only the owner's, but a modified client could read an opponent's. Closing it needs a dedicated server, interest management, or private per-player state sent only to its owner.
- Enemy buildings disappear from view when out of sight (no "last seen" ghosts).
- No unit stances, patrols or rally points; caravans cannot be escorted; a killed caravan's load is not looted by the attacker.
- One AI question at a time per player; a full answer takes several seconds with a real model.
- The gateway is designed for localhost. It has bearer tokens and an optional shared key but no TLS. One tool-server process per session: size `ZVEZDA_POOL_MAX` to the number of players (see `docs/performance.md`).
- The frame rate on the 192 map with large armies, and the behaviour of every feature on two machines, are measured by the owner in Unity (`docs/playtest/`, `docs/performance.md`).
- The balance between the blocs is measured with the bot arena, not by human players.

## AI request path (phase 2)

`/session/start` warms a per-session MCP tool-server process (pool, idle TTL, restart on death). Each question writes its request id into the store; the tool server reads it on every call. `/commander/ask/stream` streams `tool_start`/`tool_end`/`answer_delta` lines; the Unity panel shows them live and can cancel by closing the connection. `submit_action_plan(message, plan)` ends the turn.
