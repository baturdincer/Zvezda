# The map (phase 9)

The map is **generated from a seed**, in pure C# (`UnityRTS/Assets/Scripts/Sim/Map`), with a random number generator of our own (`Prng`, SplitMix64). The same
(preset, seed, number of players) gives the same map on every machine, so two clients build the same ground without anything being sent except two numbers.

![six seeds](maps/sheet.png)

`python tools/map_preview.py --seed 7` draws any seed (`--preset small|standard|large`, `--players 2|4`, `--sheet 1 2 3 4 5 6` for a contact sheet); it runs the very
same C# through `tools/mapgen`. Colours: lakes blue, rocks grey, forests dark green, deposits (steel pale, coal black, oil brown, rare metals cyan), spawn points
numbered discs, villages yellow houses, trade colonies white squares, railway dark lines, the thin coloured line is each player's way to the nearest village.

## What is generated

| Part | How |
|---|---|
| **Zones** | The 5 x 5 grid of `zones.json` (25 named zones; ids are what the AI says). Size follows the map. |
| **Spawn points** | One on the diagonal at 34% of the size from the middle, at a seeded angle; the others are its rotations. |
| **Deposits** | `map.json` `resourcePlan`: per resource, "home" slots (a distance from the player's own spawn point; `scales` makes it grow with the map) and "shared" slots (a ring around the middle). |
| **Villages and trade colonies** | Counts per preset; colonies are placed first (near the rim, at least 30% of the size from every spawn point, each with a coastal lake on its outer side and a railway spur), then villages (between the bases, at least 26% of the size from every spawn point). |
| **Obstacles** | Lakes, rocks, forests (counts per preset). A reserved disc keeps the base (radius 16), deposits, settlements and the railway corridor free. |
| **Connectivity** | After the obstacles are placed a flood fill (4-connected) must reach every spawn point, village, colony and deposit; if not, the last obstacle groups are dropped until it does. |
| **Railway** | Visual only: a line from the middle to every spawn point and every colony. |

Presets (`map.json`): **small** 96, **standard** 144, **large** 192 (a single-player game is always on large; a room picks one with its map setting and its seed).

## Fairness by construction

Everything is placed for player 0 (or as a group) and then **repeated for every player by rotating about the middle** by 360/players degrees: for 2 players that is the point
reflection (x, z) -> (-x, -z), for 4 the quarter turns; both are exact on the grid. So every player has the same deposits at the same distances, the same villages and colonies at
the same distances, and the same obstacles around (obstacles are rotated cell by cell). `tools/simtests` (`MapTests`) checks, over many seeds and all three presets:
same seed same map; different seeds different maps; per resource the sorted distances from every spawn point and the total within 60% of the size are equal (the brief asks +-5%; it is
exact); villages and colonies are equally near; obstacles are symmetric; everything is reachable (also with an independent 8-connected flood fill); nothing overlaps; the minimum
distances hold; the paths found by the A* search (`GridPath`) stay close to the shortest possible. For other player counts (3, 5 ... 8) the positions are rounded to whole
units, fair to within about two units.

## Neutral settlements

* **Village** (`map.json` `village`): neutral and unable to be destroyed. While nobody holds it its militia fires at any unit within 7 (6 damage, every 1.2 s). A player brings a unit within
  5 of it and pays the tribute (60 currency) with the **Tribute** command (the button in its panel, or a right click with the selected units: they walk there first). An owned village yields
  6 grain and 2 currency every 10 s, sees around itself (a fog source) and is drawn in its owner's colour. It can be bought away by paying the tribute again, but only while its owner has no
  unit within 12 of it. The rules are pure (`VillageRules`), the host checks them again (`CommandProcessor`), including that the village is in sight. The tribute range lies inside every unit's
  sight (a test), because the host refuses orders at places its player cannot see.
* **Trade colony**: neutral, fixed, equally far from every player, a railway halt on a coast. It does nothing yet: phase 10's trade convoys will run to it.

## Ground, scaling, minimap

* The ground, lakes, rocks, trees and railway are drawn by `TerrainMesh` (pure C#, integer hash noise, tested for determinism and winding) into three meshes by `TerrainView`; `ground.bytes` and `rail.bytes` no longer exist.
* The obstacle grid is the same integer grid on every machine and is what blocks `GridMap` (the combat and collision rules never depend on floating-point terrain).
* A* (`GridPath`, extracted from `GridMap`) has a budget of half the cells (18,432 on 192; at least the old 6000).
* The fog texture, the minimap (now with the terrain picture and the settlements), the camera limits and the camera's zoom all follow the map size. F3 shows the frame rate and the map caption above the minimap shows preset and seed.

## What the AI knows

Only what its player has **found**. `visible_neutrals` in the snapshot lists, per kind and zone, how many villages and colonies the player has explored, and in whose hands *as far as can be told*: `neutral`, `yours`,
`enemy` (never which player or bloc) or `unknown` (seen earlier, out of sight now). There is no position and no player index in it. `NeutralReport` (pure, tested) is the filter; the Python snapshot model
(strict) refuses extra fields and refuses a settlement in a zone the player has not explored. The tool `get_known_locations` returns exactly that plus the village terms. The leak canaries of the evaluation include the zones of a hidden village and a hidden colony.
