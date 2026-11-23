# Playtest checklist: phase 8b (Eastern roster)

The Unity side could only be type-checked here. **After pulling, run Zvezda > Setup Project again** (game stopped): buildings gained networked fields
(`CaptureProgress`, `ShotCount`, `ShotTargetId`) and there are 12 new models (`Resources/Models/*.bytes`, Unity imports them itself).
Play as the **Eastern Bloc** (lobby: pick EAST). The Western Bloc still plays the old roster, with the shared units and four legacy buildings.

Start-up:

- [ ] No compile errors, no red lines in the console. The lobby, top bar and AI panel look as in phase 7.

The build menu (select a Trudoviks):

- [ ] Nine buttons: Kommunalka, Kolkhoz, Enlistment Office, Heavy Factory, Design Bureau, Railway Depot, Party Committee, Radio Tower, Fortified Gun Emplacement. None overflows; the grid scrolls if the window is small (also at 1024x600; press **F9** and check nothing is cut off).
- [ ] Costs read `50 steel` (Kommunalka), `60 steel, 30 coal` (Kolkhoz), `90 steel, 30 coal` (Enlistment Office); grey buttons say what is missing. Enlistment Office / Heavy Factory need the Assembly; Design Bureau needs the Heavy Factory; Party Committee needs the Heavy Factory; Gun Emplacement needs the Enlistment Office.
- [ ] As the **Western** bloc the menu does not show the new Eastern buildings but shows Collective Farm, Supply Depot, Tax Office and the shared ones.

Production:

- [ ] Enlistment Office: Opolchenets, Red Guard, Bronebóyshchik, Sapper (not the old "Anti-Tank Rifleman"). Heavy Factory: Scout Motorcycle, T-34, SU-100, IS-2, Katyusha (T-34 and Katyusha need the Five-Year Plan, SU-100 and IS-2 the Second Five-Year Plan). Party Committee: Commissar. The Heavy Factory no longer trains infantry.
- [ ] Prices: Opolchenets `5 steel, 25 grain` (the cheapest fighter), T-34 `100 steel, 60 oil, 10 rare metals`, IS-2 `220 steel, 130 oil, 35 rare metals` and 4 population.
- [ ] Design Bureau: Five-Year Plan, Second Five-Year Plan (needs the first; 80 currency), Stakhanovite Movement, Sloped Armor, Armor-Piercing Rounds.
- [ ] Each of the 12 new models looks right (silhouettes: Opolchenets with a bayonet, Bronebóyshchik with a very long rifle, Sapper with a steel bib and a satchel, Commissar tall in a long coat; SU-100 without a turret; IS-2 with a huge round turret; the buildings as in `tools/modelgen/preview.png`). Colours change with your player colour.

The mechanics:

- [ ] Kolkhoz: five workers fit (about 24 grain a minute alone, about 264 with five); a sixth is told there is no free workplace.
- [ ] Railway Depot is a drop-off (workers return to it). Party Committee shows +currency over time (about 24 a minute).
- [ ] Commissar: the selection panel shows the aura line; Red Guards near him hit harder (15%).
- [ ] Sapper: right click a damaged building of yours, it repairs it (not a tank); it hurts enemy buildings a lot.
- [ ] Fortified Gun Emplacement: enemy units that come within about 8.5 shoot-able range get shot (tracer), its panel shows the gun line.
- [ ] Capture: bring an enemy building (not the Assembly) below half health and right-click it with units that can capture (none in the East yet: use the temporary edit in `08a-roster-sistemleri.md`). The panel of the building shows "BEING CAPTURED: x%" for its owner and "Capturing: x%" for the others.
- [ ] Sloped Armor raises the hit points of T-34, SU-100 and IS-2 you already have.

Computer opponent (single player, Eastern bot):

- [ ] The bot builds a Kolkhoz, an Enlistment Office, then a Heavy Factory (one of each, not two Enlistment Offices), a Design Bureau, a Railway Depot, a Party Committee.
- [ ] Its army contains infantry, anti-tank men, T-34s, later SU-100s and IS-2s and Katyushas; no old `at_rifleman`. Console: `Zvezda bot command rejected` stays rare.

AI commander (needs the gateway running):

- [ ] Ask "Enemy heavy tanks are coming. What should I train?": the answer names a Bronebóyshchik or SU-100 and a directive is accepted. "What does the Commissar do?" quotes the aura (knowledge only, no live tools). "Which technology unlocks the IS-2?" answers Second Five-Year Plan.
