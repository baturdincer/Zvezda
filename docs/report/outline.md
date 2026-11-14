# Technical report outline (IEEE conference template, A4)

The report must be written by the team in the IEEE template. This file maps each required section
to the material in this repository so nothing has to be reconstructed from memory.

| Section | Content to cover | Source in the repository |
|---|---|---|
| Abstract | Contribution in three sentences; technologies; one headline result from the evaluation | `evaluation/results/<provider>/summary.md` |
| 1. Introduction | Motivation (agentic AI inside a game, not a chat box); inspiration; contributions | `README.md` |
| 2. Game Design | Resources, units, buildings, technology, counters, map, win condition | `docs/design-brief.md`, `GameData/*.json` |
| 3. System Architecture | Component diagram and the data flow of one question | `docs/architecture.md` §1, §3 |
| 4. Multiplayer Method | Fusion 2 Host Mode, state vs input authority, RPC path, replicated properties, comparison with PUN | `docs/architecture.md` §2; `PlayerAgent.cs`, `CommandProcessor.cs` |
| 5. MCP and Agent Design | Tool list and schemas, tool boundaries, agent loop, limits, logs, an example tool-call sequence | `docs/mcp-tools.md`; `agent_runner.py`; a log from `raw_logs.jsonl` |
| 6. RAG Method | Knowledge sources, chunking, hybrid index, retrieval examples with source ids, why no neural embeddings | `docs/architecture.md` §5; `ai/rag/` |
| 7. Structured Actions and Human Control | ActionPlan schema, approval panel, execution sequence, why validation happens twice | `action_plan.schema.json`; `AiCommanderPanel.cs`; `docs/architecture.md` §4 |
| 8. Security | Filter before the model, identity from session, scopes, adversarial tests, failure handling | `evaluation/security-tests.md` |
| 9. Evaluation | Test set design, the four required metrics, results table, one failure case and the fix | `evaluation/README.md`, `results/<provider>/` |
| 10. Challenges and Lessons Learned | Real problems met while integrating Fusion, MCP and the LLM | your own experience |
| 11. Conclusion and Future Work | Limitations (host knows all state, no interest management, no embeddings) and next steps | `docs/architecture.md` §7 |
| Appendix | Selected logs, test prompts, schemas, setup instructions; MCP Inspector screenshots | `evaluation/prompts.jsonl`, `docs/setup.md` |

Evidence still to be produced by the team:

1. MCP Inspector screenshots: tool list, each tool with a valid and an invalid input.
2. A two-instance video or screenshots showing synchronised state.
3. Evaluation run with the real LLM (`python run_eval.py --provider anthropic`).
4. One failure case observed in that run, and what was changed (prompt, tool description, label).
5. Screenshots of the approval panel: approved plan, rejected plan, schema-rejected plan,
   validator-rejected action, and the prompt-injection answer with its security log line.
