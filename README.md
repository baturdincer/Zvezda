# ★ ZVEZDA — Red Directive

An Age-of-Empires-inspired two-player RTS with a Cold War industrial theme, built for
**CSE-377 Game Programming — Agentic Multiplayer RTS Project** (Unity 6 + Photon Fusion 2 + MCP + LLM + RAG).

Two blocs with their own rosters, buildings and mission trees: the **Eastern Bloc** (cheap, many, heavy armour and artillery; planned economy; *Five-Year Plans*) and the **Western Bloc**
(few, expensive, repair and healing; free market; *Initiatives and Doctrines*). Workers gather **steel, coal, oil and rare metals** and work the **grain** farms; a sixth resource, the **currency**
(Ruble / Dollar), cannot be gathered: it comes from taxes, **trade** (a market and caravans to neutral trade colonies), **villages** taken by tribute, and mission rewards. The map is **192 x 192**, generated
from a seed (the same on both machines), with lakes, rocks, forests, neutral villages and trade colonies. Win by destroying the enemy's headquarters. Play against another player over Photon, or against
the computer (Easy / Normal / Hard).

Each player also has **Gosplan**, a runtime AI Strategic Commander: an LLM agent that inspects only that player's fog-of-war-filtered state through a custom MCP server (14 tools), retrieves game knowledge
through RAG (130 records written from the game data), and proposes schema-validated directives (train, build, move, research, assign workers, trade, send a caravan, activate or claim a mission) that the
player must approve.

```
PLAYER ──question──▶ Unity client ──fog-filtered snapshot──▶ AI Gateway (FastAPI, bearer token per player)
                                                                │
                                                     Agent loop (LLM chooses tools, ≤ 8 steps)
                                                                │ MCP (stdio, one tool server per session)
                                                     Zvezda MCP server: 11 live-state tools (resources, army, base, enemies, game phase,
                                                     technology, events, known places, market, trade routes, missions),
                                                     estimate_plan_cost, search_game_knowledge (RAG),
                                                     submit_action_plan (proposal only)
                                                                │
Unity ◀── ActionPlan JSON (schema-valid) ───────────────────────┘
  │  approval panel:  APPROVE / REJECT / ASK WHY
  ▼
GameActionValidator (live state) ─▶ PlayerAgent.RPC_Command ─▶ host CommandProcessor (authority)
```

## Repository layout

| Path | Contents |
|---|---|
| `UnityRTS/` | Unity 6 project: gameplay, Fusion networking, fog of war, UI, AI client code |
| `UnityRTS/Assets/Scripts/Sim/` | Unity-free game logic (`Zvezda.Sim` assembly): rules, the map generator, the market, the mission engine, the bot, match statistics - tested with plain `dotnet test` |
| `UnityRTS/Assets/Resources/GameData/` | Units, buildings, technologies, factions, resources, zones, trade, `bots/`, `missions/` - the single source of balance data |
| `ai/mcp_server/` | Custom MCP server (official Python SDK), 14 tools |
| `ai/agent/` | Provider-neutral tool-calling agent loop, ActionPlan JSON Schema (generated from the data) |
| `ai/rag/` | Knowledge base (written from the data), index builder, hybrid retriever |
| `ai/gateway/` | FastAPI gateway between Unity and the agent |
| `ai/tests/` | 446 automated tests (tools, agent safety, prompt injection, isolation, data, trade, missions, RAG, security matrix) |
| `evaluation/` | 63 labelled prompts, fixtures, harness, results, security tests, gateway load test |
| `docs/` | Design brief, architecture, setup, MCP tool reference, performance, demo script, report outline, per-phase playtest lists, design notes (`docs/design/`) |
| `tools/` | `simtests` (266 C# tests), `uitests` (30), `typecheck` (Unity + Fusion stubs), `modelgen` (all 3D models), `validate_gamedata.py`, `arena_summary.py`, `mapgen`, `map_preview.py` |

## Quick start

Full instructions: [`docs/setup.md`](docs/setup.md).

```bash
# 1. AI stack
cd ai
python -m venv .venv && source .venv/bin/activate      # Windows: .venv\Scripts\activate
pip install -r requirements.txt
cp .env.example .env                                    # put your OpenAI or Claude key in .env
python -m rag.build_index
python -m pytest -q tests
python -m gateway.app                                   # http://127.0.0.1:8377 (optional: the game starts it itself)
```

```text
2. Unity
   - open UnityRTS/ with Unity 6
   - import the Photon Fusion 2 SDK and enter your App Id (Tools > Fusion > Fusion Hub)
   - menu  Zvezda > Setup Project            (creates the network prefabs; run it again after a pull that says so)
   - Play > SINGLE PLAYER (against the computer, no Photon needed) or MULTIPLAYER > create / join a room
   - menu  Zvezda > Build Windows Player     (the second player on one PC)
```

## Verification commands

| What | Command |
|---|---|
| Python tests (446) | `cd ai && python -m pytest -q tests` |
| Pure game logic (266) and UI maths (30) | `cd tools/simtests && dotnet test` · `cd tools/uitests && dotnet test` |
| Unity scripts against Unity + Fusion stubs | `cd tools/typecheck && dotnet build` |
| Game data | `python tools/validate_gamedata.py` · `cd ai && python -m agent.build_contract --check` |
| Evaluation (63 prompts) | `cd evaluation && python run_eval.py --provider mock` (offline stand-in) or `python run_eval.py --out results/real` (the provider of `ai/.env`: OpenAI or Claude) |
| Gateway load test | `cd evaluation && python gateway_load_test.py` |
| Balance (bot against bot) | in the game: SINGLE PLAYER > BOT ARENA; then `python tools/arena_summary.py <csv>` |

## Requirement coverage

| Requirement (project brief) | Where |
|---|---|
| 6 resources: gathered, produced, trade-only | steel / coal / oil / rare metals gathered (`UnitEntity.TickGather`, `ResourceNode`); grain produced by farms (`BuildingEntity.ProduceTick`); currency from taxes, villages, the market, caravans and missions - `resources.json` |
| ≥ 3 unit types, different stats and roles | 24 units (12 per bloc, 11 roles) - `GameData/units.json`, `docs/design/rosters.md` |
| ≥ 3 buildings, one required for training | 21 buildings (10-11 per bloc); each bloc's production buildings train its army |
| Selection, move, attack, formation | `SelectionController`, `CommandProcessor.FormationOffset`, unit separation |
| Combat with counters | armour classes x weapon rows (`docs/design/rosters.md`), e.g. Bronebóyshchik / Bazooka Team > medium tanks > line infantry |
| Technology that changes gameplay | 10 technologies (5 per bloc); unlock units, raise hit points, damage or gathering |
| Fog of war, also for the AI | `FogOfWar`, `AiSnapshotBuilder` (`NeutralReport`, `TradeReport`), host check in `CommandProcessor` |
| Win / lose condition | destroy the enemy headquarters - `MatchState` |
| Two-player Photon multiplayer | Fusion 2 Host Mode - `ZvezdaNetwork`, `PlayerAgent` RPCs; rooms with a seed and a map size |
| ≥ 5 MCP tools, ≥ 3 live-state | 14 tools, 11 live-state - [`docs/mcp-tools.md`](docs/mcp-tools.md) |
| Dynamic tool calling, step limit, logging | `ai/agent/agent_runner.py` |
| RAG with source ids | `ai/rag/` (130 records from the game data), tool `search_game_knowledge` |
| ActionPlan JSON Schema | `ai/agent/schemas/action_plan.schema.json` (generated), `PlanValidator.cs` |
| Human approval | `AiCommanderPanel` - approve / reject / ask why |
| Deterministic validation before execution | `GameActionValidator`, then the host's `CommandProcessor` |
| Security and prompt-injection test | [`evaluation/security-tests.md`](evaluation/security-tests.md): a filter point and a test for every kind of data |
| Evaluation metrics | `evaluation/run_eval.py` → `results/<provider>/summary.md` |
| Beyond the brief | generated 192 map, villages, trade (market, caravans, colonies), mission trees, a computer opponent with three difficulties, a bot arena for balance |

## Status and honesty notes

- The Python AI stack is tested end to end (`pytest`, the evaluation harness, a gateway load test).
- The Unity project has been played by its author phase by phase; the log of what was seen is in the playtest lists under `docs/playtest/`. The scripts are also type-checked against Unity
  reference assemblies and a stub of the Fusion API (`tools/typecheck`), because the Fusion SDK cannot be redistributed here. `docs/setup.md` lists the lines that touch the Fusion API and
  which of them were verified against the SDK and which were not.
- Not measured in this repository: the frame rate on the 192 map with many units, the two-machine behaviour of every feature after phase 8, and the balance between the blocs (the bot arena exists
  to measure it; its output is the owner's to run). See `docs/performance.md`.
- `evaluation/results/mock/` comes from an offline rule-based test double, not from an LLM. Run the harness with a real provider for the numbers in the report (the command is in `docs/ai-performance.md`).
- API keys and the Photon App Id are never committed (`.gitignore`, `ai/.env.example`).

## Version

The release candidate is tagged **v1.0** (see the end of `docs/roadmap/12-entegrasyon.md`): `git tag -a v1.0 -m "Zvezda v1.0"` after the last playtest.
