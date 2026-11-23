# Playtest checklist: phase 7 (six resources)

The Unity side could only be type-checked here. **After pulling, run Zvezda > Setup Project again** (game stopped): units and buildings gained networked fields
(`WorkSiteId`, `Workers`), and there are new models and buildings.

Start-up (send me the exact console text if anything is red):

- [ ] No compile errors. The top bar shows **six** resources (`STEEL 250  COAL 250  OIL 50  GRAIN 150  RARE 0  RUB 100` for the Eastern Bloc, `USD` for the Western) and still fits on one or two rows at your window sizes; resize the window and press **F9** (stress test): nothing overflows.
- [ ] Hover each top-bar item: a tooltip with the income per minute ("income about 78 per minute"); the grain one says (farms); the currency one says it cannot be gathered.

The economy:

- [ ] The build menu offers **Collective Farm**, **Supply Depot** and **Tax Office** (the last needs a Heavy Foundry). Cost lines such as `60 steel, 30 coal` read well in the buttons; the Five-Year Plan reads `... 50 Ruble` (Dollar for the West).
- [ ] Build a farm, select 3-4 Trudoviks and **right-click the farm**: they walk to it and stay. Grain rises faster with more workers (about 24 a minute alone, about 216 with four); a fifth worker adds nothing; the sixth is told there is no free workplace.
- [ ] Training a Trudovik now costs **grain**; infantry cost steel/coal/grain; with no grain nothing can be trained (the button is grey, the reason says insufficient resources).
- [ ] Build a **Supply Depot** beside a far deposit (the oil fields, or a rare-metal vein): workers there bring loads faster (the tooltip income rises; watch the stock).
- [ ] The Tax Office adds currency slowly (about 21 a minute) without workers.
- [ ] **Rare metals**: veins far in the corners and mid-edge; explore to find them; workers can mine them; T-34, Katyusha, Sloped Armor and Armor-Piercing Rounds cost them. The new deposit model (blue crystals) looks right.
- [ ] Both blocs: the currency chip is RUB for the Eastern and USD for the Western Bloc.

AI and computer opponent:

- [ ] Ask the commander "My grain is running out. What should I do about my economy?": the tool log shows `get_player_resources`; the answer mentions grain, farms or workers, and a directive (build a farm / put workers on it) is accepted and carried out when you approve.
- [ ] A single-player match: the computer builds a farm early, works it, builds a depot, and its army still appears (it may need a while to find rare metals for tanks; it should not stall).
- [ ] Console: warnings `Zvezda bot command rejected` stay rare.
