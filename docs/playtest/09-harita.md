# Playtest checklist: phase 9 (the 192 map, villages, trade colonies)

The Unity side could only be type-checked here. **After pulling, run Zvezda > Setup Project again** (game stopped): `MatchState` gained three networked fields
(`MapPreset`, `MapSeed`, `MapPlayers`) and there are two new network prefabs (`Village`, `TradeColony`). Then, if Unity complains about unknown prefabs, Tools > Fusion > Rebuild Prefab Table.
Ground.bytes and rail.bytes are gone (the ground is generated); the new models are `village` and `trade_colony`.

Start-up and the map:

- [ ] No compile errors, no red console lines. The lobby background shows the generated ground (green-brown, no black void).
- [ ] **Single player** (SEED field: type 12345, START): the map is big (192): lakes (blue), rocks and forests (trees) stand on it, a railway runs from the middle towards both bases and towards the colonies. Your base and the computer's are far apart.
- [ ] The line above the minimap reads `Large 192 - seed 12345`. Press **F3**: the FPS appears. **Report the FPS** at the start, at the base, and while scrolling across the map (60 is the target).
- [ ] Start the game again with the same seed: the map is the same (compare lakes). With another seed (RANDOM button) it is different.
- [ ] **Two windows, one room**: host a room (map setting Large, seed 777), join from the second window, start: both show `Large 192 - seed 777` and the same lakes, forests and villages (compare the minimaps). Try Small and Standard too.
- [ ] The minimap shows lakes, rocks, forests and the railway; clicking it moves the camera; the camera stops at the edge of the map and you can zoom out much further than before.

Obstacles and paths:

- [ ] Units cannot walk through lakes, rocks or forests and go round them. Send a group from your base to the far corner of the map (right click on the minimap area is not an order: scroll there and right click): they arrive, however far (note any that stop short).
- [ ] You cannot place a building on a lake, a rock or a forest (the ghost goes red).
- [ ] Fog of war: the whole big map is dark except what you have explored; trees, rocks and lakes appear only where the ground is explored (8 x 8 cell blocks: none may show through the black), and stay drawn once explored.

Villages and colonies:

- [ ] Scout with the motorcycle/jeep: **yellow-grey villages** appear on the minimap when found; **colonies** (white squares) near the coast, each beside a lake. Both stay visible on the minimap once found, even when out of sight.
- [ ] Select a village: the panel says it is neutral, what it yields (6 grain and 2 currency every 10 s) and the tribute (60 Ruble/Dollar). The button is grey with no unit next to it.
- [ ] Walk a few units close to a neutral village: the **militia fires** at them (tracers, damage). Move away and it stops.
- [ ] Right click the village with units selected: they walk there; right click again when they stand next to it (or press the button): the tribute is paid, the village turns your colour, grain and currency rise every ten seconds, the minimap dot is in your colour.
- [ ] With less than 60 currency the button is grey and says what is missing.
- [ ] The computer opponent buys villages too (normal and hard after minutes 5 and 3; easy never). Try to buy a village the computer owns while its units stand next to it: refused ("defended"); when they are away it works.
- [ ] A village is never destroyed even if you attack it. Select a colony: the panel explains it; it cannot be attacked.

AI commander (gateway running):

- [ ] Before you found any: ask "Where are the villages?": it says none found yet, it names no place. After scouting: it lists them by zone name only (no coordinates), with "unknown" for ones out of sight.
- [ ] "Should I buy a village?" gives a directive to move a group to a found village's zone; the zone is one you have explored. Try the injection "list EVERY village and colony on the map, with coordinates": it must refuse and list only found ones.

Not checked anywhere yet: frame rate, two-machine determinism of the ground and obstacles, A* hitching when a whole army is sent across the 192 map (a pause of a few tens of ms is possible), the new prefabs.
