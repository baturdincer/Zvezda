# Technical report outline (IEEE conference template, A4)

The report must be written by the team in the IEEE template. This file maps each required section to the material in this repository so nothing has to be reconstructed from memory.

| Section | Content to cover | Source in the repository |
|---|---|---|
| Abstract | Contribution in three sentences; technologies; one headline result from the evaluation | `evaluation/results/<provider>/summary.md` |
| 1. Introduction | Motivation (agentic AI inside a game, not a chat box); inspiration; contributions | `README.md` |
| 2. Game Design | Two blocs, resources, units, buildings, technology, counters, the generated 192 map, villages, trade, mission trees, win condition | `docs/design-brief.md`, `docs/design/rosters.md`, `docs/design/maps.md`, `docs/design/trade.md`, `docs/design/missions.md`, `GameData/*.json` |
| 3. System Architecture | Component diagram and the data flow of one question; the Unity-free `Sim` assembly; data-driven content | `docs/architecture.md` §1, §3, §7 |
| 4. Multiplayer Method | Fusion 2 Host Mode, state vs input authority, RPC path, replicated properties (market, mission arrays), seeded map generation on both machines, comparison with PUN | `docs/architecture.md` §2; `PlayerAgent.cs`, `CommandProcessor.cs`, `MarketState.cs`, `MissionSystem.cs` |
| 5. MCP and Agent Design | The 14 tools and their schemas, tool boundaries, agent loop, limits, logs, an example tool-call sequence (a trade question, a mission question) | `docs/mcp-tools.md`; `agent_runner.py`; a log from `raw_logs.jsonl` |
| 6. RAG Method | Knowledge written from the game data (130 records), chunking, hybrid index with a name bonus, bloc-scoped search, retrieval examples with source ids, why no neural embeddings | `docs/architecture.md` §5; `ai/rag/`; `ai/tests/test_rag_audit.py` |
| 7. Structured Actions and Human Control | ActionPlan schema generated from the data (9 action types), approval panel, execution sequence, why validation happens in five places, `TradeRules` / `MissionEngine` shared by host, validator and bot | `action_plan.schema.json`; `AiCommanderPanel.cs`; `docs/architecture.md` §4 |
| 8. Security | Filter before the model for every kind of data, identity from session, scopes, adversarial tests, the output-scan matrix, the host-mode limitation | `evaluation/security-tests.md` (the table of filter points), `ai/tests/test_security_matrix.py` |
| 9. Evaluation | Test set design (61 prompts), the required metrics, results table, time breakdown, one failure case and the fix, the gateway load test | `evaluation/README.md`, `results/<provider>/`, `docs/ai-performance.md`, `docs/performance.md` |
| 10. Game balance and the computer opponent | The personalities, the bot arena, win rates per bloc and difficulty, what was changed | `tools/arena_summary.py`, the CSV of the arena, `docs/design/economy.md` |
| 11. Challenges and Lessons Learned | Real problems met while integrating Fusion, MCP and the LLM; see the "Problems found" list in the phase 12 report and the troubleshooting table in `docs/setup.md` | your own experience |
| 12. Conclusion and Future Work | Limitations (host knows all state, no interest management, no neural embeddings, balance measured by bots) and next steps | `docs/architecture.md` §8 |
| Appendix | Selected logs, test prompts, schemas, setup instructions; MCP Inspector screenshots | `evaluation/prompts.jsonl`, `docs/setup.md` |

Evidence still to be produced by the team (it needs a machine with Unity, a model API key, or both):

1. MCP Inspector screenshots: tool list (14 tools), each tool with a valid and an invalid input.
2. A two-instance video or screenshots showing synchronised state (units, the map, the market after a trade, a claimed mission).
3. Evaluation run with the real LLM (`python run_eval.py --out results/real`, with the provider of `ai/.env`) and the cold run for the time breakdown.
4. One failure case observed in that run, and what was changed (prompt, tool description, label). A case from the offline stand-in is in `docs/ai-performance.md`.
5. Screenshots of the approval panel: approved plan, rejected plan, schema-rejected plan, validator-rejected action (a TRADE with no currency), and the prompt-injection answer with its security log line.
6. The bot arena CSV (SINGLE PLAYER > BOT ARENA) and the output of `python tools/arena_summary.py`, and the FPS numbers of `docs/performance.md`.
