# Game data: the single source of truth

Everything the game balances lives in `UnityRTS/Assets/Resources/GameData/*.json`. Unity loads the files at runtime
(`GameDatabase` → the Unity-free `GameCatalog`), the AI stack reads the same files (cost tool, snapshot whitelists, generated
plan schema, knowledge index) and the tests read them too. No code names a resource, a unit, a building or a technology.

| File | Holds |
|---|---|
| `resources.json` | the resources, in index order: `id`, `name`, `shortName` (top bar), `color`, `startingAmount` |
| `factions.json` | the blocs: names, `palette` and `altPalette` (primary, secondary, accent), `emblem`, `advisor`, `capitalBuilding`, `workerUnit`, `start` (buildings and units a player begins with), `tagline`, `playstyle`, optional `modelTone` (tools/modelgen only) |
| `units.json` | units: `role`, `roleLabel`, `tags`, `armorClass`, `cost`, stats, `trainedAt`, `requiresTech`, `bonuses` … |
| `buildings.json` | buildings: `category` (hq, housing, production, tech, economy, defense …), `cost`, `trains`, `researches`, `requiresBuilding`, `buildable` … |
| `technologies.json` | technologies: `cost`, `researchedAt`, `requiresTech`, `effectType`, `effectTarget`, `effectValue` |
| `bots/{bloc}_{difficulty}.json` | how the computer opponent plays (easy, normal, hard for every bloc): pace, worker targets per resource, build steps by building category, army shares by unit role, attack threshold and time, retreat rules, scouting |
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

## Blocs (phase 4)

* A player picks a bloc before the match (`PlayerAgent.FactionIndex`, set through `RPC_ChooseFaction`); the host places the
  bloc's `start` buildings and units when every player is ready. Nothing in the code names a bloc.
* Colours, names, emblem and the UI band come from the bloc. Two players of one bloc: the higher-numbered one uses
  `altPalette` (`FactionRules.PaletteVariant`).
* Until phase 8 both blocs share the same units, buildings and technologies; `faction` on a unit/building/technology record
  (optional, default `any`) marks bloc-specific content, and the knowledge search only returns shared records and the
  player's own bloc's.
* **AI rule:** the snapshot carries only the player's OWN bloc id (`faction`). The opponent's bloc has no field anywhere; it
  would only ever be added to an enemy entry after that enemy is seen. The system prompt is built for the player's bloc.
* Models: `python tools/modelgen/build_models.py` also writes `{model}_{bloc}.bytes` (a re-toned copy; placeholder art). The
  game loads that file first and falls back to `{model}.bytes`.

## The computer opponent (phase 5)

* `Sim/Bot` is Unity-free and role-based: it names resources, unit **roles**, building **categories** and technology **effect
  types**, never a particular unit - new content does not break it. `bots/*.json` is validated like the rest of the data.
* **Fair play by construction.** The decision core only sees an `IWorldView`; the Unity view (`UnityBotView`) puts an enemy
  unit, enemy building or deposit in it only when one of the bot's own units or buildings can see it (the same sight rule the
  host enforces). It remembers buildings and deposits it has seen (until it looks at the spot again and they are gone), never
  units. There are no resource or speed bonuses. `tools/simtests` proves that two worlds differing only in a hidden enemy base
  produce identical bot commands.
* **It plays through the same door as a human**: its commands are `GameCommand`s executed by `CommandProcessor.Execute` on the
  host, with the same validation. Its player object has no input authority, so no RPC can speak for it. It never uses the AI
  gateway or any language model.
* **Human pace:** a decision every `decisionInterval` seconds and an action allowance (`commandsPerSecond`, `commandBurst`; a
  group order is one action). Defending and retreating are never held up by the allowance, but they use it up.
* **Tuning:** edit the personality files; run `cd tools/simtests && dotnet test` (a ten-minute simulated game per difficulty
  checks that every command is legal). The simulation's economy is simplified, so real timings need a playtest.
