# Roster design: Eastern Bloc and Western Bloc (phase 8a)

**Status: APPROVED by the project owner (open questions answered with the recommended defaults below, unless changed later).** Nothing in this file is game data yet. Phases 8b (East) and 8c (West) copy these tables into `Resources/GameData/*.json`, build the models and bot orders; they do not start before this table is approved.

The numbers below are produced by `python tools/design/roster_balance.py` (the rosters live in that file; it also checks the design rules in "Balance" with `--check`). If you want a number changed, change it there and the tables here follow. That script is a design aid, the game never reads it.

Resource letters: **S** steel, **C** coal, **O** oil, **G** grain, **R** rare metals, **M** currency (Ruble in the East, Dollar in the West). No item costs more than four resources. *Worth* is the price in steel-equivalents (steel, coal, grain = 1; oil = 2.5; rare metals = 9; currency = 3), taken from how fast a ten-minute economy produces each resource (`economy.md`).

## 1. Principles

1. **Two ways to win the same war.** East: more units for the same money, one big factory, armour and artillery, a political economy. West: fewer, better units, sustained by repair and healing, a trade economy, production spread over several buildings.
2. **A shared skeleton.** Both blocs have a worker, line infantry, anti-tank infantry, an engineer, a support unit, a scout, a medium tank, a tank destroyer, a heavy tank and artillery, so the counter system reads the same on both sides and the AI's roles (`worker`, `line_infantry`, `anti_armor`, `armor`, `siege`, `scout`) exist on both.
3. **Per price the East is stronger, per head the West is stronger.** Population is the West's limit and money is the East's. Section 5 checks this with numbers.
4. **Every unit has a job and a counter.** The counter matrix (section 3) is the only place that says who beats whom; units carry only their weapon type and armour class.
5. **Nothing the AI cannot see.** All new content is plain data: roles, tags, armour classes, strengths, weaknesses, abilities, a `faction` field. The six AI action types do not change.

## 2. The rosters

#### East: units

| Unit | id | Cost | Worth | HP | Dmg | DPS | Range | Speed | Pop | Role | Armour | Weapon | Strong vs | Weak to | Trained at | Train s | Needs tech | Ability |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Trudovik | `trudovik` | G40 | 40 | 40 | 3 | 3.0 | 1.5 | 3.5 | 1 | worker | infantry | rifle | - | tank_gun | `assembly` | 9 | - | - |
| Opolchenets (conscript) | `opolchenets` | S5 G25 | 30 | 45 | 5 | 5.0 | 4.0 | 3.3 | 1 | militia | infantry | rifle | at_infantry, artillery | tank_gun | `enlistment_office` | 7 | - | - |
| Red Guard | `red_guard` | S20 C25 G25 | 70 | 70 | 8 | 8.0 | 5.0 | 3.2 | 1 | line_infantry | infantry | rifle | at_infantry, artillery | tank_gun | `enlistment_office` | 12 | - | - |
| Bronebóyshchik | `bronebojshchik` | S30 C20 G25 | 75 | 55 | 9 | 5.6 | 6.0 | 3.0 | 1 | anti_armor | at_infantry | at_weapon | light_vehicle, medium_tank, heavy_tank | rifle | `enlistment_office` | 14 | - | - |
| Sapper | `sapper` | S30 C20 G30 | 80 | 60 | 6 | 5.0 | 1.5 | 3.2 | 1 | engineer | infantry | demolition | building | tank_gun | `enlistment_office` | 14 | - | repair (buildings only) 6 hp/s |
| Commissar | `commissar` | S25 C20 G30 M15 | 120 | 60 | 6 | 5.0 | 4.0 | 3.2 | 1 | support | infantry | rifle | at_infantry, artillery | tank_gun | `party_committee` | 16 | - | aura: +15% damage to infantry within 7 |
| Scout Motorcycle | `scout_moto` | S35 O25 | 98 | 45 | 4 | 4.0 | 4.0 | 7.0 | 1 | scout | light_vehicle | mg | - | at_weapon, td_gun | `heavy_foundry` | 8 | - | - |
| T-34 | `t34` | S100 O60 R10 | 340 | 230 | 16 | 11.4 | 6.5 | 5.0 | 2 | armor | medium_tank | tank_gun | infantry, at_infantry, light_vehicle, artillery | at_weapon, td_gun | `heavy_foundry` | 22 | `five_year_plan` | - |
| SU-100 | `su100` | S110 O70 R14 | 411 | 190 | 38 | 12.7 | 8.5 | 4.0 | 2 | tank_destroyer | medium_tank | td_gun | light_vehicle, medium_tank, heavy_tank | at_weapon, td_gun | `heavy_foundry` | 24 | `second_five_year_plan` | fixed gun: slow to turn |
| IS-2 | `is2` | S220 O130 R35 | 860 | 500 | 55 | 21.2 | 7.0 | 3.2 | 4 | heavy_armor | heavy_tank | heavy_gun | infantry, at_infantry, light_vehicle, medium_tank, artillery, building | at_weapon, td_gun | `heavy_foundry` | 34 | `second_five_year_plan` | - |
| Katyusha | `katyusha` | S100 O110 R20 | 555 | 80 | 30 | 7.5 | 11.0 | 2.6 | 2 | siege | artillery | artillery | infantry, at_infantry, building | - | `heavy_foundry` | 28 | `five_year_plan` | - |

#### East: buildings

| Building | id | Cost | Worth | HP | Build s | Size | Pop | Role | Trains / researches | Needs building | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|
| Assembly (Meclis) | `assembly` | S400 C200 | 600 | 1500 | 60 | 5 | 10 | headquarters | trudovik | - | start building; drop-off |
| Kommunalka | `kommunalka` | S50 | 50 | 400 | 12 | 3 | 10 | housing | - | - | +10 population (cheap) |
| Kolkhoz (collective farm) | `kolkhoz` | S60 C30 | 90 | 350 | 14 | 3 | - | farm | - | - | grain: 24/min + 48/min per worker, up to 5 workers |
| Enlistment Office | `enlistment_office` | S90 C30 | 120 | 600 | 20 | 4 | - | infantry production | opolchenets, red_guard, bronebojshchik, sapper | assembly | - |
| Heavy Factory | `heavy_foundry` | S150 C50 | 200 | 800 | 25 | 4 | - | vehicle production (all vehicles) | scout_moto, t34, su100, is2, katyusha | assembly | - |
| Design Bureau | `design_bureau` | S120 C80 | 200 | 600 | 25 | 4 | - | technology | five_year_plan, second_five_year_plan, stakhanovite_movement, sloped_armor, ap_rounds | heavy_foundry | - |
| Railway Depot | `railway_depot` | S60 C20 | 80 | 450 | 15 | 3 | - | drop-off (cheap) | - | - | drop-off; the cheap way to reach far veins |
| Party Committee | `party_committee` | S120 C70 G40 | 230 | 500 | 22 | 3 | - | treasury + political | commissar | heavy_foundry | currency 24/min with nobody working |
| Radio Tower | `radio_tower` | S50 C30 | 80 | 300 | 14 | 2 | - | vision | - | assembly | sight 18 |
| Fortified Gun Emplacement | `gun_emplacement` | S90 C40 | 130 | 700 | 18 | 3 | - | defence | - | enlistment_office | attacks: 14 dmg every 1.4 s, range 8.5, tank-gun weapon |

#### West: units

| Unit | id | Cost | Worth | HP | Dmg | DPS | Range | Speed | Pop | Role | Armour | Weapon | Strong vs | Weak to | Trained at | Train s | Needs tech | Ability |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Laborer | `laborer` | G50 | 50 | 45 | 3 | 3.0 | 1.5 | 3.7 | 1 | worker | infantry | rifle | - | tank_gun | `capitol` | 10 | - | - |
| GI Rifleman | `gi_rifleman` | S25 C20 G30 M10 | 105 | 80 | 9 | 9.0 | 5.5 | 3.4 | 1 | line_infantry | infantry | rifle | at_infantry, artillery | tank_gun | `barracks` | 13 | - | - |
| Bazooka Team | `bazooka_team` | S40 C15 G30 M10 | 115 | 60 | 11 | 6.9 | 6.5 | 3.2 | 1 | anti_armor | at_infantry | at_weapon | light_vehicle, medium_tank, heavy_tank | rifle | `barracks` | 15 | - | - |
| Engineer | `engineer` | S30 C20 G30 M15 | 125 | 60 | 4 | 3.3 | 4.0 | 3.4 | 1 | engineer | infantry | rifle | at_infantry, artillery | tank_gun | `barracks` | 16 | - | repair (buildings + vehicles) 10 hp/s; capture 4 pts/s |
| Medic | `medic` | S10 G40 M20 | 110 | 50 | 2 | 1.3 | 3.0 | 3.5 | 1 | healer | infantry | rifle | - | tank_gun | `barracks` | 14 | - | heal (infantry) 6 hp/s |
| Captain | `captain` | S30 C20 G30 M25 | 155 | 70 | 7 | 5.8 | 5.0 | 3.4 | 1 | support | infantry | rifle | at_infantry, artillery | tank_gun | `barracks` | 18 | `field_command` | aura: +10% speed to all friends within 8 |
| Jeep | `jeep` | S40 O25 M10 | 132 | 55 | 5 | 5.0 | 4.5 | 8.0 | 1 | scout | light_vehicle | mg | - | at_weapon, td_gun | `motor_pool` | 8 | - | - |
| M4 Sherman | `sherman` | S120 O80 R12 M15 | 473 | 215 | 17 | 13.1 | 6.5 | 5.2 | 2 | armor | medium_tank | tank_gun | infantry, at_infantry, light_vehicle, artillery | at_weapon, td_gun | `motor_pool` | 22 | `armored_doctrine` | - |
| M18 Hellcat | `hellcat` | S100 O70 R14 M20 | 461 | 150 | 38 | 14.6 | 8.0 | 7.0 | 2 | tank_destroyer | light_vehicle | td_gun | light_vehicle, medium_tank, heavy_tank | at_weapon, td_gun | `motor_pool` | 22 | `advanced_armor` | - |
| M26 Pershing | `pershing` | S230 O140 R38 M40 | 1042 | 470 | 52 | 21.7 | 7.0 | 3.5 | 4 | heavy_armor | heavy_tank | heavy_gun | infantry, at_infantry, light_vehicle, medium_tank, artillery, building | at_weapon, td_gun | `motor_pool` | 34 | `advanced_armor` | - |
| M7 Priest | `priest` | S100 O100 R22 M25 | 623 | 90 | 32 | 8.0 | 11.5 | 2.8 | 2 | siege | artillery | artillery | infantry, at_infantry, building | - | `motor_pool` | 28 | `armored_doctrine` | - |

#### West: buildings

| Building | id | Cost | Worth | HP | Build s | Size | Pop | Role | Trains / researches | Needs building | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|
| Capitol (City Hall) | `capitol` | S400 C200 | 600 | 1500 | 60 | 5 | 10 | headquarters | laborer | - | start building; drop-off |
| Suburban Housing | `suburban_housing` | S70 C20 | 90 | 450 | 14 | 3 | 8 | housing | - | - | +8 population |
| Farm | `farm` | S60 C30 | 90 | 350 | 14 | 3 | - | farm | - | - | grain: 24/min + 72/min per worker, up to 3 workers |
| Barracks | `barracks` | S100 C40 | 140 | 600 | 20 | 4 | - | infantry production | gi_rifleman, bazooka_team, engineer, medic, captain | capitol | - |
| Motor Pool | `motor_pool` | S150 C60 | 210 | 800 | 25 | 4 | - | vehicle production (all vehicles) | jeep, sherman, hellcat, pershing, priest | capitol | - |
| Research Laboratory | `research_lab` | S120 C80 M30 | 290 | 600 | 25 | 4 | - | technology | armored_doctrine, advanced_armor, field_command, free_enterprise, shaped_charges | motor_pool | - |
| Stock Exchange | `stock_exchange` | S150 C80 M50 | 380 | 500 | 25 | 3 | - | trade income | - | motor_pool | currency 36/min with nobody working |
| Trade Station | `trade_station` | S90 C40 | 130 | 450 | 17 | 3 | - | drop-off + trade | - | capitol | drop-off; currency 12/min with nobody working |
| Radar Station | `radar_station` | S60 C30 M20 | 150 | 300 | 15 | 2 | - | vision | - | capitol | sight 20 |
| Bunker | `bunker` | S80 C40 | 120 | 700 | 18 | 3 | - | defence | - | barracks | attacks (numbers decided in 8c) |
| Press Office (Congress) | `press_office` | S100 C60 M40 | 280 | 500 | 22 | 3 | - | political centre | - | research_lab | doctrine techs (open question 4) |

Notes on the tables:

* *Strong vs* lists the armour classes the unit's weapon hurts at 1.3x or more; *Weak to* lists the weapon types that hurt its armour class at 1.6x or more. Both are read off the matrix in section 3, so they cannot drift.
* *Trained at* and *Needs building* are the existing `trainedAt` / `requiresBuilding` fields; *Needs tech* is `requiresTech`.
* Worker, headquarters and the starting units follow `factions.json` (`capitalBuilding`, `workerUnit`, `start`); the headquarters is not buildable.
* Buildings that make resources use the existing `produces` data: Kolkhoz and Farm make grain (with workers), Party Committee, Stock Exchange and Trade Station make currency with nobody working.
* `faction` on every record is `east`, `west` or `any`. Phase 8a already filters the build menu and the production buttons by it; until 8b every record is `any`.

### Technologies

| Bloc | Technology | Researched at | Needs | Cost | Effect |
|---|---|---|---|---|---|
| East | `five_year_plan` | Design Bureau | - | S200 C150 O100 M50 | unlocks T-34 and Katyusha |
| East | `second_five_year_plan` | Design Bureau | `five_year_plan` | S250 O150 R30 M80 | unlocks SU-100 and IS-2 |
| East | `stakhanovite_movement` | Design Bureau | - | C100 G80 | Trudovik gather rate +25% |
| East | `sloped_armor` | Design Bureau | `five_year_plan` | S150 O100 R30 | tank hit points +20% (open question 1) |
| East | `ap_rounds` | Design Bureau | - | S100 C100 R20 | Bronebóyshchik damage +25% |
| West | `armored_doctrine` | Research Laboratory | - | S200 C150 O100 M80 | unlocks M4 Sherman and M7 Priest |
| West | `advanced_armor` | Research Laboratory | `armored_doctrine` | S250 O150 R30 M100 | unlocks M18 Hellcat and M26 Pershing |
| West | `field_command` | Research Laboratory | - | S100 C60 M60 | unlocks the Captain |
| West | `free_enterprise` | Research Laboratory | - | C80 G60 M60 | Laborer gather rate +20% |
| West | `shaped_charges` | Research Laboratory | - | S100 C100 R20 M40 | Bazooka Team damage +25% |

## 3. Armour classes and the counter matrix

Seven armour classes (today there are four: `infantry`, `at_infantry`, `vehicle`, `building`; `vehicle` is split into the four below):

| Class | What it is |
|---|---|
| `infantry` | rifle infantry, workers, engineers, medics, commissars, captains |
| `at_infantry` | anti-tank infantry: fragile, dangerous to armour |
| `light_vehicle` | scouts and the open-topped Hellcat: fast, thin armour |
| `medium_tank` | T-34, SU-100, Sherman: the backbone |
| `heavy_tank` | IS-2, Pershing: slow, hard to kill, expensive |
| `artillery` | Katyusha, Priest: long range, helpless up close |
| `building` | every building |

The matrix gives the damage multiplier of a **weapon type** against an armour class. A unit's `bonuses` list in `units.json` is exactly its weapon's row (one `vs`/`multiplier` pair per class that differs from 1.0), so the data stays as it is today.

| Weapon \ target | infantry | at_infantry | light_vehicle | medium_tank | heavy_tank | artillery | building |
|---|---|---|---|---|---|---|---|
| `rifle` | 1 | 1.6 | 0.6 | 0.2 | 0.1 | 1.3 | 0.3 |
| `at_weapon` | 0.5 | 0.5 | 2 | 2.5 | 1.6 | 1 | 0.5 |
| `mg` | 1.2 | 1 | 0.5 | 0.1 | 0.05 | 0.8 | 0.2 |
| `tank_gun` | 1.6 | 1.4 | 1.3 | 1 | 0.7 | 1.3 | 0.8 |
| `td_gun` | 0.6 | 0.6 | 1.6 | 2 | 1.8 | 1 | 0.6 |
| `heavy_gun` | 1.5 | 1.4 | 1.4 | 1.3 | 1.2 | 1.4 | 1.4 |
| `artillery` | 1.5 | 1.5 | 0.8 | 0.5 | 0.35 | 1 | 3 |
| `demolition` | 0.4 | 0.4 | 1 | 1 | 0.8 | 1 | 4 |

Reading it: rifles are for infantry and for the anti-tank men who cannot fight back (1.6x), but nearly useless against armour; anti-tank weapons are the answer to any tank and nothing else; tank guns are the all-rounder; tank-destroyer guns are the specialist against tanks; the heavy gun is good against everything and costs four population; artillery wrecks buildings and clumps of infantry but cannot hit a moving tank; demolition charges are for buildings only.

## 4. What is different about each bloc

### East: planned economy, mass, railways

1. **Cheap and numerous.** Infantry costs about two thirds of the Western equivalent and the Opolchenets (conscript, S5 G25) is the cheapest fighter in the game. Housing is cheaper and gives more (Kommunalka +10 population for S50).
2. **Big farms.** A Kolkhoz takes five workers (48 grain a minute each); a Western farm three (72 each). The East needs more workers for the same grain, which is what a planned economy looks like and what the cheap worker (G40) pays for.
3. **Railway logistics.** The Railway Depot is the cheapest drop-off in the game (S60 C20) and is how the East reaches far deposits; `stakhanovite_movement` makes every trip worth more.
4. **One factory.** The Heavy Factory trains *every* vehicle, the Enlistment Office every infantryman. Two queues for the whole army: cheap to set up, but a bottleneck and a single target.
5. **Five-Year Plans.** Armour comes in two technology steps in the Design Bureau; the East commits early or falls behind.
6. **Commissar aura.** +15% damage to infantry within 7 units (shared aura mechanic; the best aura in range counts, they do not add up).
7. **Sappers.** Repair buildings only (6 hp/s) and hit buildings four times as hard; the East wins sieges and loses attrition.
8. **Political currency.** The Party Committee makes 24 currency a minute by itself. Currency pays for technologies and commissars only, so the East never has to trade.

### West: free market, quality, sustain

1. **Few and good.** Each infantryman has about 15% more hit points and damage per head, vehicles are faster, and the population cap is the limit, not money.
2. **Trade economy.** The Stock Exchange (36 a minute) and Trade Station (12 a minute, also a drop-off) make currency by themselves; most military units cost some currency (M10-M40), so the bloc that does not build trade cannot build its army.
3. **Repair and healing.** The Engineer repairs buildings *and vehicles* (10 hp/s, 40% of the price for a full repair); the Medic heals infantry for free (6 hp/s). Armies that retreat and come back are stronger than the East's.
4. **Capture.** Engineers capture enemy buildings below half health (a captured building keeps its hit points and changes colour; its queue and research are lost).
5. **Flexible movement.** Base speeds are 3-8% higher and the Captain's aura gives +10% speed to every friend within 8.
6. **Separate production.** Barracks and Motor Pool work side by side, so one lost building does not stop all production, and the Press Office, Research Laboratory and Exchange are separate investments.

### Shared mechanics (built in phase 8a)

| Mechanic | Rule |
|---|---|
| **Repair** | A unit with the `repair` ability restores hit points of an *own, finished* building or vehicle in its `targets` list at `rate` hp/s while within `range`; the price is 40% of the target's cost for a full repair, paid in whole units as the hit points return. Stops when the player cannot pay. |
| **Heal** | Same, free, for own units in its `targets` list (infantry classes). |
| **Aura** | Passive. Friends of the `targets` classes within `range` get `value` extra damage, speed or armour (damage taken -value, capped at 75%). The best bonus of a stat counts; they do not stack. |
| **Capture** | A unit with `capture` adds `rate` points a second to an enemy or neutral building that is *finished*, *not a headquarters* and *at or below half health*. The building needs 40 points plus 5% of its hit points; progress falls back by 8% a second when nobody is capturing. |
| **Demolish** | The owner pulls down any own building except the headquarters: 40% of the price comes back (75% for a site still under construction) plus the full price of anything still queued or researching. Instant. |

## 5. Balance

The check is the **square law** (a fight between two armies of the same size is decided by number squared times damage rate times hit points). Both armies are given the same *price* or the same *population*, and the matrix multiplier of each side against the other is applied. It ignores range, speed, micro and abilities, so it only says whether the *shape* is right.

### East against West, unit by unit

| East | West | Worth E / W | Pop E / W | HP x DPS E / W | East wins at equal worth by | East wins at equal population by |
|---|---|---|---|---|---|---|
| Red Guard | GI Rifleman | 70 / 105 | 1 / 1 | 560 / 720 | x1.75 | x0.78 |
| Bronebóyshchik | Bazooka Team | 75 / 115 | 1 / 1 | 309 / 412 | x1.76 | x0.75 |
| T-34 | M4 Sherman | 340 / 473 | 2 / 2 | 2629 / 2812 | x1.81 | x0.93 |
| SU-100 | M18 Hellcat | 411 / 461 | 2 / 2 | 2407 / 2192 | x1.10 | x0.88 |
| IS-2 | M26 Pershing | 860 / 1042 | 4 / 4 | 10577 / 10183 | x1.52 | x1.04 |
| Katyusha | M7 Priest | 555 / 623 | 2 / 2 | 600 / 720 | x1.05 | x0.83 |

* At equal price the East wins by 1.05x to 1.8x (it is cheaper); at equal population the West wins by up to 1.3x, except the IS-2 which is level with the Pershing. That is the intended trade: money makes the East strong, the population cap makes the West strong.
* The Katyusha and the Priest are close on purpose: artillery is a shared skill test, not a bloc advantage.
* The West pays more for the same fight, but also *heals and repairs*, which the square law does not count; this is the main reason its numbers are only about 25% better per head.

### Counters (equal price)

| Counter | Beats | Strength ratio |
|---|---|---|
| `bronebojshchik` | `t34` | x4.3 |
| `bazooka_team` | `sherman` | x4.4 |
| `su100` | `t34` | x1.3 |
| `hellcat` | `sherman` | x1.3 |
| `bronebojshchik` | `is2` | x4.4 |
| `bazooka_team` | `pershing` | x3.8 |
| `red_guard` | `bronebojshchik` | x6.6 |
| `gi_rifleman` | `bazooka_team` | x6.7 |
| `t34` | `red_guard` | x1.6 |
| `sherman` | `gi_rifleman` | x1.5 |
| `su100` | `is2` | x1.4 |
| `hellcat` | `pershing` | x1.4 |

Every pair above is at least 1.25 (the script fails below that). The full table, all twelve fighting units against each other at equal price and at equal population:

Square-law strength of the row's army against the column's army when both field the same price worth (above 1.0 the row wins):

| row vs column | red_guard | bronebojshchik | t34 | su100 | is2 | katyusha | gi_rifleman | bazooka_team | sherman | hellcat | pershing | priest |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| `red_guard` | - | 6.6 | 0.6 | 2.7 | 0.5 | 50.8 | 1.7 | 11.7 | 1.1 | 11.1 | 0.8 | 53.4 |
| `bronebojshchik` | 0.2 | - | 4.3 | 16.1 | 4.4 | 18.8 | 0.3 | 1.8 | 7.8 | 17.8 | 6.7 | 19.8 |
| `t34` | 1.6 | 0.2 | - | 0.8 | 0.9 | 30.4 | 2.8 | 0.4 | 1.8 | 1.4 | 1.3 | 31.9 |
| `su100` | 0.4 | 0.1 | 1.3 | - | 1.4 | 14.6 | 0.7 | 0.1 | 2.3 | 1.1 | 2.1 | 15.4 |
| `is2` | 1.9 | 0.2 | 1.2 | 0.7 | - | 29.4 | 3.3 | 0.4 | 2.1 | 1.1 | 1.5 | 30.8 |
| `katyusha` | 0.0 | 0.1 | 0.0 | 0.1 | 0.0 | - | 0.0 | 0.1 | 0.1 | 0.2 | 0.1 | 1.1 |
| `gi_rifleman` | 0.6 | 3.8 | 0.4 | 1.5 | 0.3 | 29.1 | - | 6.7 | 0.6 | 6.3 | 0.5 | 30.5 |
| `bazooka_team` | 0.1 | 0.6 | 2.4 | 9.1 | 2.5 | 10.7 | 0.1 | - | 4.4 | 10.1 | 3.8 | 11.2 |
| `sherman` | 0.9 | 0.1 | 0.6 | 0.4 | 0.5 | 16.8 | 1.5 | 0.2 | - | 0.8 | 0.7 | 17.6 |
| `hellcat` | 0.1 | 0.1 | 0.7 | 0.9 | 0.9 | 6.6 | 0.2 | 0.1 | 1.3 | - | 1.4 | 7.0 |
| `pershing` | 1.2 | 0.1 | 0.8 | 0.5 | 0.7 | 19.3 | 2.2 | 0.3 | 1.4 | 0.7 | - | 20.2 |
| `priest` | 0.0 | 0.1 | 0.0 | 0.1 | 0.0 | 1.0 | 0.0 | 0.1 | 0.1 | 0.1 | 0.0 | - |

Square-law strength of the row's army against the column's army when both field the same population (above 1.0 the row wins):

| row vs column | red_guard | bronebojshchik | t34 | su100 | is2 | katyusha | gi_rifleman | bazooka_team | sherman | hellcat | pershing | priest |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| `red_guard` | - | 5.8 | 0.1 | 0.3 | 0.1 | 3.2 | 0.8 | 4.3 | 0.1 | 1.0 | 0.1 | 2.7 |
| `bronebojshchik` | 0.2 | - | 0.8 | 2.1 | 0.5 | 1.4 | 0.1 | 0.8 | 0.8 | 1.9 | 0.6 | 1.1 |
| `t34` | 9.4 | 1.2 | - | 0.5 | 0.5 | 11.4 | 7.3 | 0.9 | 0.9 | 0.8 | 0.6 | 9.5 |
| `su100` | 3.2 | 0.5 | 1.8 | - | 1.3 | 8.0 | 2.5 | 0.4 | 1.7 | 0.9 | 1.3 | 6.7 |
| `is2` | 17.7 | 1.9 | 1.9 | 0.8 | - | 17.6 | 13.8 | 1.4 | 1.7 | 0.9 | 1.0 | 14.7 |
| `katyusha` | 0.3 | 0.7 | 0.1 | 0.1 | 0.1 | - | 0.2 | 0.5 | 0.1 | 0.2 | 0.1 | 0.8 |
| `gi_rifleman` | 1.3 | 7.4 | 0.1 | 0.4 | 0.1 | 4.2 | - | 5.6 | 0.1 | 1.3 | 0.1 | 3.5 |
| `bazooka_team` | 0.2 | 1.3 | 1.1 | 2.9 | 0.7 | 1.8 | 0.2 | - | 1.0 | 2.5 | 0.7 | 1.5 |
| `sherman` | 10.0 | 1.3 | 1.1 | 0.6 | 0.6 | 12.2 | 7.8 | 1.0 | - | 0.8 | 0.6 | 10.2 |
| `hellcat` | 1.0 | 0.5 | 1.3 | 1.1 | 1.1 | 4.6 | 0.8 | 0.4 | 1.2 | - | 1.1 | 3.8 |
| `pershing` | 17.0 | 1.8 | 1.8 | 0.8 | 1.0 | 17.0 | 13.3 | 1.4 | 1.7 | 0.9 | - | 14.1 |
| `priest` | 0.4 | 0.9 | 0.1 | 0.1 | 0.1 | 1.2 | 0.3 | 0.7 | 0.1 | 0.3 | 0.1 | - |

### What the numbers do not say

* A pure rifle army at equal price is roughly level with tanks (0.6x against the T-34, 1.1x against the Sherman): tanks without infantry cover lose to anti-tank infantry (about 4x), tanks with it beat rifles (1.5x-1.6x). Tank destroyers beat tanks only by 1.3x per price, but they do it from 8 units away (the Hellcat also at speed 7): their job is to win the exchange before it starts, not to win at equal range.
* The artillery rows are near zero against mobile armies: that is real (artillery cannot hit a moving target) and needs the escorts the AI's `siege` role already asks for.
* Rare metals are the choke for heavy armour on both sides: IS-2 R35, Pershing R38.

## 6. What changes in the existing content (8b/8c)

| Today | After approval |
|---|---|
| `vehicle` armour class | split into `light_vehicle` / `medium_tank` / `heavy_tank` / `artillery`; `sloped_armor` (target `vehicle`) needs the four classes (open question 1) |
| `at_rifleman` | `bronebojshchik` (East) / `bazooka_team` (West); the same role `anti_armor` |
| `heavy_foundry` trains everything | East: Enlistment Office trains infantry, Heavy Factory vehicles; West: Barracks and Motor Pool |
| `depot`, `tax_office`, `farm`, `kommunalka` | East: `railway_depot`, `party_committee`, `kolkhoz`, `kommunalka` (cheaper, +10); West: `trade_station`, `stock_exchange`, `farm`, `suburban_housing` |
| bot orders `bots/{bloc}_{difficulty}.json` | rewritten per bloc from the table (8b/8c) |
| `ai/tests/golden/balance_snapshot.json` | re-recorded on purpose once (8b), then again for 8c |
| RAG chunks | regenerated from the data (they already carry `faction`) |

## 7. Open questions (need your answer before 8b)

1. **Armour classes.** OK to split `vehicle` into four, and to let a technology effect target a *tag* (`tank`) so `sloped_armor` keeps working? (Alternative: one `sloped_armor` per class.)
2. **SU-100 "fixed turret".** Simulating a turret that cannot turn is a new mechanic. Proposal: numbers only (long cooldown, slow speed, big hit); no turret. OK?
3. **Static defence** (Fortified Gun Emplacement, Bunker). Buildings cannot attack today. Proposal: a small system in 8b/8c that lets a building have `damage / range / cooldown` like a unit. Without it East has 9 and West 10 buildings. Build it, or drop the two buildings?
4. **Mission-tree and trade hubs.** Phase 10 (trade) and phase 11 (mission trees) come after this one. I treat the Party Committee / Press Office as the future homes of the mission tree and, until phase 11, as political buildings that only research doctrine techs; the Stock Exchange, Trade Station and Railway Depot make passive income / act as drop-offs until phase 10 gives them active trade (convoys, trains). Is it right to keep them passive here, so 8b/8c do not invent mechanics 10 and 11 will own?
5. **Railway logistics now.** With 4 as it is, the East's "railway" is only the cheap drop-off plus `stakhanovite_movement`. Enough for phase 8?
6. **Capture progress** is host-only today (no bar on the building). Showing it needs a networked field, which means re-running Zvezda > Setup Project once. Add it in 8b?
7. **Currency in West unit prices.** M10-M40 per unit makes the Stock Exchange mandatory by minute 5 or so. Fine, or should only vehicles cost currency?
8. **Ids.** Renaming `at_rifleman`, `depot`, `tax_office`, `farm` changes the bots, golden file and RAG; the alternative is to keep the old ids and change only display names. I recommend renaming, once, in 8b.
9. **Auras.** Only the Commissar (damage) and the Captain (speed) have one. Enough?

## 8. Decisions (approval of the table)

The table was approved without changes. The open questions are therefore settled as proposed:
1. `vehicle` is split into four classes; technology effects may target a tag (`tank`).
2. SU-100: numbers only, no turret simulation.
3. Static defence: a building may have `damage / range / cooldown` like a unit (built in 8b, reused in 8c).
4. Party Committee, Press Office, Stock Exchange, Trade Station, Railway Depot stay passive until phases 10 and 11.
5. East railway logistics = cheap drop-off + `stakhanovite_movement` for now.
6. Capture progress bar with a networked field: added in 8b (Zvezda > Setup Project must be re-run then).
7. West unit prices keep currency (M10-M40).
8. Ids are renamed once, in 8b (bots, golden file and RAG regenerated).
9. Auras: Commissar (damage) and Captain (speed) only.

## 9. Implementation status

* **8b (East): done.** Data, models, knowledge notes, bot orders, evaluation questions. `ai/tests/test_rosters.py` keeps the Eastern JSON equal to the tables above.
* **8c (West): done.** Data, models, knowledge notes, bot orders, evaluation questions; `ai/tests/test_rosters.py` keeps both blocs equal to the tables. Numbers decided in 8c: the Bunker shoots 10 damage every 1.0 s at range 7 with the machine-gun row; the Press Office is passive until phase 11.
* Correction made in 8b: the "Trained at", "Train s", "Needs tech" and "Ability" columns of the unit tables were mixed up in the first version (the
  generator printed the training time where the building belongs and the Sapper, Commissar and West support units' abilities where the technology belongs). The numbers
  used in the balance checks were not affected; the tables are regenerated.
* The interim measure of 8b (shared records marked `any`, four legacy `west` records) ended with 8c: nothing is shared any more.
* **Phase 10 (trade) adds one unit to each roster, outside the combat design:** the East's **Supply Truck** (`supply_truck`, trained at the Railway Depot; steel 40, oil 30; 90 hp; speed 5.0; 1 population) and the
  West's **Trade Convoy** (`trade_convoy`, trained at the Trade Station; steel 50, oil 30, currency 20; 110 hp; speed 5.4; 1 population). Role `trader`, unarmed (damage 0, no bonuses against anything), carry 80 and 100
  units of goods (`trade.json`). They are in `tools/design/roster_balance.py` (the weapon row `none` is now neutral, all 1.0) so the tables still equal the data; the counter and mirror checks do not involve them.
  The Railway Depot and the Trade Station now list them under "Trains". See `docs/design/trade.md`.
