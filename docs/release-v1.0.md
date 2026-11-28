# Zvezda v1.0 - release checklist

**Suggested tag: `v1.0`** on `main` after the phase 12 merge and the owner's last playtest. (The tag is not created by the build scripts: it is the owner's decision.)

```bash
git checkout main && git pull
git tag -a v1.0 -m "Zvezda v1.0: two blocs, generated 192 map, villages, trade, mission trees, AI commander with 13 tools, bot arena"
git push origin v1.0
```

## What v1.0 contains

Phases 1-12 of `docs/roadmap/`: the UI scaling helpers, the AI speed work, the data-driven core, the lobby and rooms, the computer opponent, the unit/building/technology rosters of both blocs, the generated map with villages and trade colonies, trade
(market, caravans), mission trees, and the integration work of phase 12 (RAG audit, 55-prompt evaluation, bot arena, gateway load test, security matrix, documentation).

## Before tagging (the owner's list)

1. Pull `main`, run **Zvezda > Setup Project**, play one match of each of: single player (both blocs), two windows on one room (same seed on both), the bot arena (a few matches).
2. Work through `docs/playtest/` for the phases you have not signed off yet; at least 10-ticaret and 11-gorev-agaclari.
3. Run the evaluation with a real provider (`docs/ai-performance.md`, "Phase 12") and keep `evaluation/results/<provider>/summary.md`.
4. Run the bot arena and `python tools/arena_summary.py <csv>`; if a bloc is out of the 50 +/- 15% range, change one number as the summary suggests and run it again (a few rounds at most).
5. Read the FPS numbers (`F3`) into `docs/performance.md`.
6. `cd ai && python -m pytest -q tests`, `cd tools/simtests && dotnet test`, `python tools/validate_gamedata.py` - all green.
7. Tag.

## Known limitations at v1.0

See `docs/architecture.md` section 8: host-mode state replication (the opponent's raw state reaches every peer), no host migration, no stances/patrols/rally points, no caravan escort or looting, localhost-only gateway without TLS,
frame rate and two-machine behaviour verified by playtest only, bloc balance measured by bots only.
