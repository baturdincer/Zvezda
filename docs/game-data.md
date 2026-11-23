# Game data: the single source of truth

Everything the game balances lives in `UnityRTS/Assets/Resources/GameData/*.json`. Unity loads the files at runtime
(`GameDatabase` → the Unity-free `GameCatalog`), the AI stack reads the same files (cost tool, snapshot whitelists, generated
plan schema, knowledge index) and the tests read them too. No code names a resource, a unit, a building or a technology.

| File | Holds |
|---|---|
| `resources.json` | the resources, in index order: `id`, `name`, `shortName` (top bar), `color`, `startingAmount` |
| `units.json` | units: `role`, `roleLabel`, `tags`, `armorClass`, `cost`, stats, `trainedAt`, `requiresTech`, `bonuses` … |
| `buildings.json` | buildings: `category` (hq, housing, production, tech, economy, defense …), `cost`, `trains`, `researches`, `requiresBuilding`, `buildable` … |
| `technologies.json` | technologies: `cost`, `researchedAt`, `requiresTech`, `effectType`, `effectTarget`, `effectValue` |
| `map.json` | zones, resource deposits, one `spawns` entry per player slot (2 today, up to 8), population cap |

## Format decisions

* **A cost is a sparse list** `[{"id": "coal", "amount": 50}]`. Unity's `JsonUtility` cannot read dictionaries; a positional
  `int[]` would silently change meaning when a resource is added in the middle. The list names what it means and omits zeros.
* **Roles instead of names.** The logic asks for `role == "worker"`, the building of category `tech`, the unit with the best
  `bonuses` against an armour class; the offline AI stand-in works the same way. A new unit with a matching role/bonus is
  picked up without code. `roleLabel` is only prose for the knowledge index.
* **Limits that remain** are network-state sizes in `Sim/GameLimits.cs`: 8 resources, 256 technologies, 8 queue slots
  (any number of unit types), 8 players. The data is refused with a clear message when it outgrows one.

## Adding content

1. Edit the JSON (a resource also needs a deposit in `map.json`; a unit must be listed in its building's `trains`).
2. `python tools/validate_gamedata.py` — schema, references, no dependency loops, everything obtainable, spawns consistent.
3. `cd ai && python -m agent.build_contract && python -m rag.build_index` — regenerate the AI contract and the knowledge index
   (`pytest` fails while either is stale).
4. Art: `tools/modelgen` (`<id>` models, `deposit_<resource id>`); without a model the game draws a placeholder.
5. Run `cd ai && python -m pytest -q tests` and `cd tools/simtests && dotnet test`.

## Proof that no code is touched

`ai/tests/test_data_driven.py` copies the data, adds a fourth resource (`grain`), 18 units and 44 technologies and runs the
contract, the strict snapshot model, cost/pre-check, a live MCP server and the knowledge index against it.
`tools/simtests` does the same for the C# logic (queue, technology flags, rules, command encoding, plan validation).
`ai/tests/test_golden.py` and `RulesTests` check that costs and pre-check results equal what the code computed before this
refactor (recorded in `ai/tests/golden/`).
