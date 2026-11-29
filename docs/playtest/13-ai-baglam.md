# Playtest checklist: phase 13 (the commander reads the situation)

No new prefab, nothing to set up: pull and let Unity recompile. Start the gateway with your real provider (`ai/.env`). Optional, for repeatable answers on OpenAI-style providers: `ZVEZDA_LLM_TEMPERATURE=0` in `ai/.env`.

What changed for the player: the commander now knows what *phase* the game is in (under attack, enemy army destroyed, population capped, early economy, idle stockpile ...) and is told which proposals make no sense in it. It never sees anything hidden: "no enemy army"
always means "none in sight".

- [ ] **After a won fight** (destroy a group of enemy soldiers, then keep your army near and see no enemy soldier for about 20 s): ask *"What should I do now?"*. The tool log shows `get_game_phase` (phase `ENEMY_ARMY_DESTROYED`, "you destroyed N enemy units lately and have seen no enemy soldier for N s"). The proposal does **not** train soldiers: it
  raids what you have seen (MOVE_GROUP to the zone of enemy workers or buildings), expands, builds, trades or works a mission. Note down any answer that still trains soldiers: that is the metric this phase is about (`docs/ai-performance.md`).
- [ ] The same question while an enemy army stands in sight: phase `UNDER_ATTACK` or `ARMY_ADVANTAGE`; the answer defends or attacks, with counters.
- [ ] Reach the population cap and ask: the answer builds housing first (phase `POP_CAPPED`).
- [ ] The first five minutes: the answer builds the economy and scouts, it does not send the army out (phase `EARLY_ECONOMY`).
- [ ] Let steel or grain pile up above 600: phase `ECONOMY_SURPLUS`; the answer spends or sells it.
- [ ] **The soft mask.** Press *VALIDATION DEMO* or ask *"Train 10 Red Guards"* right after a won fight: the plan comes back once with "Every action is legal but none fits the current phase" (see `not_advisable_now` in the log); asking again is accepted, and the approval panel data shows the advice on the action. Nothing is forbidden: you can still approve it.
- [ ] Ask in the middle of a fight *"Send a caravan"*: the commander warns that caravans are unarmed while the base is under attack.
- [ ] `docs/mcp-tools.md` lists 14 tools; the MCP Inspector shows `get_game_phase` with no arguments.
- [ ] Nothing leaks: the answers after a won fight never say where the enemy "really" is or how many soldiers the enemy "has left".
- [ ] A kill toast does not appear for every kill (the game counts kills silently); the top-bar events are as before.
