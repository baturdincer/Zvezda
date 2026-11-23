# Playtest checklist: phase 8a (shared systems; no new content yet)

Phase 8a is the **design table** (`docs/design/rosters.md`, waiting for your approval) plus the shared mechanics. No unit or building was added, so most of
the new systems can only be seen after a *local, temporary* edit of the data (do not commit it). The Unity side could only be type-checked here, and no
networked field was added, so **Zvezda > Setup Project does not have to be run again** (run it anyway if Unity complains).

Start-up:

- [ ] No compile errors; the game plays exactly as in phase 7 (all content is still shared by both blocs).

Demolish (works with today's content):

- [ ] Select a finished Kommunalka (or any building except the Assembly): the panel shows a **Demolish** button with the refund (about 40% of the price) in its subtitle. Click: the building goes, the refund arrives.
- [ ] A building in production: queue two Red Guards at the Heavy Foundry and demolish it: the price of both comes back as well.
- [ ] Place a construction site and demolish it at once: 75% back.
- [ ] The Assembly (headquarters) shows no Demolish button.

Temporary edit for the rest (put it back afterwards): in `Resources/GameData/units.json` give `red_guard` these `abilities`, and give `trudovik` a repair ability:

```json
"abilities": [
  { "kind": "heal",    "rate": 8,  "range": 4, "targets": ["infantry", "at_infantry"] },
  { "kind": "capture", "rate": 10, "range": 2 },
  { "kind": "aura",    "stat": "damage", "value": 0.5, "range": 10, "targets": ["infantry"] }
]
```
```json
"abilities": [ { "kind": "repair", "rate": 15, "range": 2, "targets": ["building", "vehicle"] } ]
```

- [ ] **Repair:** damage a building of yours (let the computer attack it), select a Trudovik, right-click the building: it walks up and the hit points rise; the steel/coal fall slowly; with no money it stops. Right-clicking a hurt T-34 repairs it too.
- [ ] **Heal:** wound a Red Guard, select another Red Guard, right-click the wounded one: it heals for free until full, then stops.
- [ ] **Capture:** bring the enemy Heavy Foundry below half health, select Red Guards and right-click it: they stand next to it, then it changes colour and becomes yours (queue and research gone). Above half health the command is refused ("Damage the building below half its hit points first"). The enemy Assembly cannot be captured.
- [ ] **Aura:** the selection panel of a Red Guard shows the aura line; with several around, they hit visibly harder (`value 0.5` is exaggerated on purpose).
- [ ] Unit panel shows a line for each ability. Right-clicking a hurt friend with a unit that cannot help just moves, as before.

Bloc filter (temporary): add `"faction": "west"` to the `farm` building and `"faction": "east"` to `tax_office` in `buildings.json`.

- [ ] As the Eastern Bloc the build menu shows Tax Office but not Farm; as the Western Bloc the other way round. The AI commander and the computer opponent do not try to build the hidden one (the plan is refused: "Not available to your bloc").
- [ ] Remove the edits: both appear again for both blocs.

Console: no `COMMAND_REJECTED` noise during ordinary play.
