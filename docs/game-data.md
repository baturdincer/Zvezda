# Game data: the single source of truth

Everything the game balances lives in `UnityRTS/Assets/Resources/GameData/*.json`. Unity loads the files at runtime
(`GameDatabase` → the Unity-free `GameCatalog`), the AI stack reads the same files (cost tool, snapshot whitelists, generated
plan schema, knowledge index) and the tests read them too. No code names a resource, a unit, a building or a technology.

| File | Holds |
|---|---|
| `resources.json` | the resources, in index order: `id`, `name`, `shortName` (top bar), `color`, `startingAmount`, `collect` (`gather` from deposits by workers, `produce` by buildings, `trade_only`: never gathered), `description` |
| `factions.json` | the blocs: names, `palette` and `altPalette` (primary, secondary, accent), `emblem`, `advisor`, `capitalBuilding`, `workerUnit`, `start` (buildings and units a player begins with), `tagline`, `playstyle`, optional `modelTone` (tools/modelgen only) |
| `units.json` | units: `role`, `roleLabel`, `tags`, `armorClass`, `cost`, stats, `trainedAt`, `requiresTech`, `bonuses` … |
| `buildings.json` | buildings: `category` (hq, housing, production, tech, economy, defense …), `cost`, `trains`, `researches`, `requiresBuilding`, `buildable` … |
| `technologies.json` | technologies: `cost`, `researchedAt`, `requiresTech`, `effectType`, `effectTarget`, `effectValue` |
| `bots/{bloc}_{difficulty}.json` | how the computer opponent plays (easy, normal, hard for every bloc): pace, worker targets per resource, build steps by building category, army shares by unit role, attack threshold and time, retreat rules, scouting |
| `trade.json` | trade (phase 10): `lotSize`, `maxLots`, tradable `resources` (base price per unit, price limits), one `markets` entry per bloc (`planned` East: spread, daily quota; `floating` West: commission, impact, reversion, volatility; the market `building`), `colonyKinds` (what each buys at which multiple of the base price, room `stockCap`, `regenPerSecond`, `floorMul`), `caravans` (the `trader` units and their capacity), `route` (distance limits and bonus, loss per damage) |
| `missions/{bloc}.json` | the bloc's mission tree (phase 11): `tree` (name, `centerBuilding`, `maxActive`, branches) and `missions` (`requires`, `exclusiveWith`, `objective{type,target,count,timeLimit}`, `reward{resources,unlock,modifiers}`, `penalty`); see `docs/design/missions.md` |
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

## Six resources (phase 7)

* **Kinds** (`resources.json` `collect`): steel, coal, oil and rare metals are `gather` (deposits in `map.json`); grain is `produce`; the
  currency is `trade_only`. A building lists what it makes in `produces: [{resource, perSecond, perWorker, maxWorkers}]`: the farm makes
  grain, workers on it add `perWorker` each up to `maxWorkers`; the tax office makes currency with nobody working.
* **Workers:** right-click a farm (or the AI's `ASSIGN_WORKERS` grain) puts workers to work there (`UnitEntity.OrderWork`); the host's
  `BuildingEntity.ProduceTick` counts them twice a second and adds the output to the owner's stock. Deposits are worked as before; a
  **Supply Depot** (`isDropOff`) is a second drop-off, so a worker's trip - and income - depends on the distance to the nearest one.
* **Income arithmetic:** `Sim/Economy.cs` (`EconomyMath`), mirrored in `ai/common/economy.py`, checked against each other by `tools/simtests`.
  The top bar's tooltips and the AI snapshot's `income_per_min` use it, so the player and the commander see the same numbers.
* **Costs:** at most four different resources per item; every resource is spent somewhere; rare metals only on second-tier items.
  The tables are generated: `python tools/economy_report.py` -> `docs/design/economy.md`. A cost change is deliberate:
  `python ai/tests/golden/make_balance_snapshot.py` re-records the balance snapshot the tests compare against.
* **The currency** is named per bloc (`factions.json` `currencyName`, `currencyShortName`): Ruble / Dollar. It starts at 100, a Tax Office
  adds about 21 a minute, and the Five-Year Plan costs 50. Trade and village tribute arrive in later phases.
* **AI:** `get_player_resources` also returns `income_per_min` and a `bottleneck` (the resource blocking the most purchases, with advice).

## Support abilities and bloc content (phase 8a)

* `faction` (units, buildings, technologies; optional, default `"any"`): `any` or a bloc id. `Rules.CheckTrain/CheckBuild/CheckResearch`
  refuse other blocs' content ("Not available to your bloc") and the build menu and production buttons do not show it. The
  validator rejects an unknown bloc, a unit of one bloc trained at or unlocked by another bloc's building or technology.
* `abilities` (units, optional): a list of `{kind, rate, range, value, stat, targets}`. `kind` is `repair`, `heal`, `capture` or
  `aura`; `rate` is hp/s (repair, heal) or capture points/s; `range` is how close the unit must be (or the aura's reach);
  `aura` needs `stat` (`damage`, `speed`, `armor`) and `value` (0.15 = 15%); `targets` lists the armour classes it works on
  (empty = all). A kind may appear once per unit.
* Commands (`GameCommand`): `Repair`, `Heal`, `Capture` (`A` = target id + unit ids) and `Demolish` (`A` = building id). The pure
  rules (`Sim/SupportRules.cs`) say who may do what; `CommandProcessor` repeats the check on the host, including fog of war.
  Right-clicking a hurt friendly building or unit sends Repair/Heal for the selected units that can; right-clicking an enemy
  building sends Capture for the ones that can (the rest attack). Aura has no command.
* Numbers (`SupportRules`): a full repair costs 40% of the price (paid as the hp comes back); demolishing returns 40% (75% for a
  construction site) plus anything still queued; only buildings at or below 50% hp can be captured, needing 40 points + 5% of
  their hit points, with progress falling 8% a second when nobody captures.
* Rosters of both blocs: `docs/design/rosters.md` (generated numbers: `tools/design/roster_balance.py`).

## The Eastern roster (phase 8b)

* `docs/design/rosters.md` is the approved table; `ai/tests/test_rosters.py` fails when an Eastern record differs from it (the
  numbers live in `tools/design/roster_balance.py`). Eleven units, ten buildings, five technologies.
* **Armour classes** are now `infantry`, `at_infantry`, `light_vehicle`, `medium_tank`, `heavy_tank`, `artillery`, `building`.
  A unit's `bonuses` are exactly its weapon's row of the counter matrix.
* `TechDef.effectTarget` may be a comma list of unit ids and armour classes (`"medium_tank,heavy_tank"`).
* A building with `damage`, `range`, `cooldown` (and `bonuses`) shoots the nearest enemy unit in range (`BuildingDef.CanShoot`, the
  Fortified Gun Emplacement); the new building category `vision` is for the Radio Tower.
* (Until phase 8c the West played the shared and four legacy records; since 8c nothing is shared, see below.)
* The bot builds an unowned building type of a category before a duplicate ("two production buildings" = Enlistment Office and Heavy
  Factory) and waits for the money for it instead of building a second cheap one.
* Python (`common/gamedata.available`, `rules.validate_actions`, `economy`, the mock provider) and C# (`Rules`, bot) both honour the
  bloc: content of the other bloc is "Not available to your bloc".

## The Western roster (phase 8c)

* Eleven units, eleven buildings, five technologies exactly as `docs/design/rosters.md`; `ai/tests/test_rosters.py` now checks both blocs, and
  that **nothing is shared**: every unit, building and technology is `east` or `west`, the data holds exactly the roster tables.
* Western `abilities`: Engineer (`repair` 10 hp/s on buildings and all vehicle classes, `capture` 4 points/s), Medic (`heal` 6 hp/s on infantry),
  Captain (`aura` speed +10%, range 8, every class). The Bunker shoots (10 damage, 1.0 s, range 7, machine-gun row); the Press Office is passive
  until phase 11; building categories `market` (Stock Exchange) and `political` (Press Office) were added.
* Each bloc has its own headquarters and worker (`factions.json`): Assembly/Trudovik and Capitol/Laborer. `GameCatalog.CapitalOf(faction)` finds it
  (the bot and the victory text use it); `StartingBuilding()` is only the fallback for an unknown bloc.
* Models: bloc content is drawn as modelled (`{id}.bytes` and `{id}_{bloc}.bytes` of its own bloc only); only content shared by both blocs would be
  re-toned per bloc (there is none now). `tools/modelgen/west.py`: light plaster and glass, navy, khaki and white.
* Bot: the bot holds back the currency of the structure steps still to come and of the next unit-unlocking technology (`BotMemory.ReservedTrade`);
  without it the units, which almost all cost currency in the West, ate it all and the Stock Exchange and the armour technologies were never bought.
* Evaluation: `west_*` fixtures and questions W01-W05; the leak canaries of a Western player name the Eastern Bloc.
* `docs/design/economy.md` now has a reference ten-minute game per bloc.

## The map (phase 9)

* `map.json` now holds the **settings** of the map, not the map: `presets` (small 96, standard 144, large 192, with counts of villages, colonies, lakes, rocks, forests), `defaultPreset`,
  `resourcePlan` (where each resource's deposits go), `village` (tribute, yield, militia) and `colony`, next to the old `maxPopulation`, `gatherAmount`, `gatherTime`. `zones.json` names the 25 zones of the 5 x 5 grid.
* The map itself (zones with their centres, deposits, spawn points, villages, colonies, obstacles) is generated from (preset, seed, players) by `Sim/Map/MapGenerator`; `GameCatalog.UseMap(...)` puts one in use and
  `Catalog.Map` then shows its zones, deposits and spawn points as before. Until a match chooses one the default preset with seed 1 is in use.
* `tools/validate_gamedata.py` checks the zone grid, the presets, the resource plan (every gathered resource has a home slot, only gathered resources have deposits) and the village terms; the fairness of the
  generated maps is tested in `tools/simtests` and drawn by `tools/map_preview.py`. See `docs/design/maps.md`.
* Python reads the zones from `zones.json` laid over the default preset (`common/gamedata.py`), so the AI contract's zone enum is the 25 ids.
