# Performance notes (phase 12)

What was measured here (a Linux build machine, no Unity, no GPU) and what only the owner can measure in Unity. Nothing below is a claim about the frame rate.

## Measured here

### Pure game logic (`tools/simtests`, `PerformanceTests`; run `dotnet test --filter PerformanceTests --logger "console;verbosity=detailed"` to see the numbers)

| What | Result |
|---|---|
| Generating the Large map (192 x 192, 2 players): lakes, rocks, forests, deposits, villages, colonies, connectivity check | mean **38 ms**, worst 65 ms over 12 seeds |
| One A* search across the Large map (base to base and to the four corners), budget 18432 nodes | mean **1.5 ms**, worst 3.9 ms; the hardest needed 11390 nodes (62% of the budget) |
| 100 base-to-base searches in a row (a large army ordered at once) | **238 ms** in total (2.4 ms each); the game also staggers repaths |
| The market simulation: 30 game minutes of ticks | **15 ms** |
| The mission hub: one `Tick` per second per player | not measurable (a loop over at most 24 missions) |

Conclusion: the logic that scales with the map size is cheap. If the frame rate on the 192 map is poor, the suspects are rendering (many `Renderer`s, the obstacle chunks, the fog texture upload), the per-frame `World.Units`
scans in `Separate`, `FindEnemyInSight` and `FogOfWar.Update`, and IMGUI - not the generator or the path search.

### The AI gateway (`evaluation/gateway_load_test.py`, mock provider, one real gateway process)

Each lobby is two players (East and West) with their own session; every player asks four questions at once with everybody else.

| Run | Players | Questions | Errors | Mean | p95 | Tool-server processes at the peak | Servers started / evicted |
|---|---|---|---|---|---|---|---|
| 4 lobbies, pool 16 | 8 | 32 | 0 | 530 ms | 1.9 s | 8 | 8 / 0 |
| 12 lobbies, pool 32 | 24 | 96 | 0 | 1.7 s | 5.9 s | 24 | 24 / 0 |
| 12 lobbies, pool 16 (too small) | 24 | 96 | 0 | 5.6 s | 7.4 s | **16** | 96 / 80 (thrashing) |

Cross-lobby isolation held in every run: no answer of an Eastern player mentioned the Western bloc's mission or market names and the other way round, and every snapshot uploaded with another player's token was refused (403).

Two findings:

1. **Bug found and fixed.** Before the fix the pool closed an evicted server in the background while the next one started, so 24 players on a pool of 16 had **29 tool-server processes alive at once** (the documented cap is 16).
   An evicted server that is still shutting down now counts against the cap (`SessionServerPool._make_room`); `test_the_cap_holds_for_the_processes_not_only_for_the_handles_under_a_burst` fails without the fix (4 processes on a pool of 2).
2. **Sizing.** With more active players than `ZVEZDA_POOL_MAX` the pool evicts and restarts a tool server for almost every question (each restart is a cold start of about 0.6 s plus queueing). Set `ZVEZDA_POOL_MAX` to at least the number of
   players that ask at the same time (two per lobby). The mock answers instantly, so with a real model the model time comes on top; the queueing part of these numbers stays.

### Evaluation timing (mock stand-in, 61 prompts, warm tool servers)

Mean 27 ms per question: tool server ready 0 ms (warmed by `/session/start`), model 1 ms (the stand-in), tools 16 ms, bookkeeping 7 ms, 2.0 model turns. A real provider adds its own turn time (`docs/ai-performance.md`).

## Only measurable in Unity (the owner's list)

| Measure | How | Target |
|---|---|---|
| Frame rate, Large map, start of the match / at the base / scrolling across / 100 units fighting | `F3` in a single-player match (the FPS chip), screenshots | 60 |
| Pause when ordering a large army to the far corner | order 40 units across the map, watch for a hitch | none longer than a frame or two |
| Fog and terrain rebuild when a map is chosen | start a match, note the time on the loading text | under 2 s |
| Memory after ten matches in a row | Task Manager / Profiler, the bot arena at x4 | flat |
| Two windows, same seed | compare minimaps; `F3` on both | same map, no desync warnings |
| Bot arena speed | SINGLE PLAYER > BOT ARENA at x8: wall seconds per match (column `wall_s`) | the factor of x8 is not verified with Fusion |

Notes on the code that matters for the frame rate (read these first if a number is bad): `GridMap` rebuilds only when `MarkDirty`, obstacles are drawn in 8 x 8 chunks that are shown only where the ground is explored
(`TerrainView`), the fog texture is rebuilt on `MapVersion`, `GridPath.BudgetFor(size) = max(6000, size*size/2)`, `UnitEntity.Separate` is O(units) per unit.
