# ★ ZVEZDA — Red Directive

An Age-of-Empires-inspired two-player RTS prototype with a Soviet heavy-industry theme, built for
**CSE-377 Game Programming — Agentic Multiplayer RTS Project** (Unity 6 + Photon Fusion 2 + MCP + LLM + RAG).

Each player commands a collective: Trudoviks gather **steel, coal, oil and rare metals** and work the **grain** farms (a sixth resource, the **currency**, is earned through taxes and trade), build a Heavy Foundry
and a Design Bureau, research the Five-Year Plan and try to destroy the enemy Comrades' Assembly.
Each player also has **Gosplan**, a runtime AI Strategic Commander: an LLM agent that inspects only
that player's fog-of-war-filtered state through a custom MCP server, retrieves game knowledge
through RAG, and proposes schema-validated directives that the player must approve.

```
PLAYER ──question──▶ Unity client ──fog-filtered snapshot──▶ AI Gateway (FastAPI, bearer token per player)
                                                                │
                                                     Agent loop (LLM chooses tools, ≤ 8 steps)
                                                                │ MCP (stdio, bound to one session)
                                                     Zvezda MCP server: 6 live-state tools,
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
| `UnityRTS/Assets/Resources/GameData/` | Units, buildings, technologies, map — the single source of balance data |
| `ai/mcp_server/` | Custom MCP server (official Python SDK), 9 tools |
| `ai/agent/` | Provider-neutral tool-calling agent loop, ActionPlan JSON Schema |
| `ai/rag/` | Knowledge base, index builder, hybrid retriever |
| `ai/gateway/` | FastAPI gateway between Unity and the agent |
| `ai/tests/` | 58 automated tests (tools, agent safety, prompt injection, isolation) |
| `evaluation/` | Labelled prompt set, fixtures, harness, results, security tests |
| `docs/` | Design brief, architecture, setup, MCP tool reference, demo script, report outline |
| `tools/` | Model generator (`modelgen`), demo-session seeding script, local C# type-check project |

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
   - import the Photon Fusion 2 SDK and enter your App Id
   - menu  Zvezda > Setup Project
   - menu  Zvezda > Build Windows Player   (this is player 2)
   - press Play in the editor and click HOST MATCH; start the .exe and click JOIN MATCH
```

## Requirement coverage

| Requirement (project brief) | Where |
|---|---|
| 6 resources: gathered, produced, trade-only | steel / coal / oil / rare metals gathered (`UnitEntity.TickGather`, `ResourceNode`); grain produced by farms (`BuildingEntity.ProduceTick`); currency from taxes and trade |
| ≥ 3 unit types, different stats and roles | 6 units — `GameData/units.json` |
| ≥ 3 buildings, one required for training | 4 buildings — Heavy Foundry trains all military units |
| Selection, move, attack, formation | `SelectionController`, `CommandProcessor.FormationOffset`, unit separation |
| Combat with counters | Bronebóyshchik > T-34 > Red Guard > Bronebóyshchik — `GameRules.ComputeDamage` |
| Technology that changes gameplay | 4 technologies; the Five-Year Plan unlocks T-34 and Katyusha |
| Fog of war, also for the AI | `FogOfWar`, `AiSnapshotBuilder`, host check in `CommandProcessor` |
| Win / lose condition | destroy the enemy Comrades' Assembly — `MatchState` |
| Two-player Photon multiplayer | Fusion 2 Host Mode — `ZvezdaNetwork`, `PlayerAgent` RPCs |
| ≥ 5 MCP tools, ≥ 3 live-state | 9 tools, 6 live-state — [`docs/mcp-tools.md`](docs/mcp-tools.md) |
| Dynamic tool calling, step limit, logging | `ai/agent/agent_runner.py` |
| RAG with source ids | `ai/rag/`, tool `search_game_knowledge` |
| ActionPlan JSON Schema | `ai/agent/schemas/action_plan.schema.json`, `ActionPlanSchema.cs` |
| Human approval | `AiCommanderPanel` — approve / reject / ask why |
| Deterministic validation before execution | `GameActionValidator`, then the host's `CommandProcessor` |
| Security and prompt-injection test | [`evaluation/security-tests.md`](evaluation/security-tests.md) |
| Evaluation metrics | `evaluation/run_eval.py` → `results/<provider>/summary.md` |

## Status and honesty notes

- The Python AI stack is tested end to end (`pytest`, and the evaluation harness).
- The Unity scripts are type-checked against Unity reference assemblies and a stub of the Fusion
  API (`tools/typecheck`). **They have not yet been compiled or run inside Unity with the real
  Fusion SDK**, because the SDK cannot be redistributed in this repository. Expect a short first
  session of fixing whatever the real compiler and the first play test reveal; `docs/setup.md`
  lists the few places that touch the Fusion API.
- `evaluation/results/mock/` comes from an offline rule-based test double, not from an LLM. Run the
  harness with a real provider for the numbers in the report.
- API keys and the Photon App Id are never committed (`.gitignore`, `ai/.env.example`).
