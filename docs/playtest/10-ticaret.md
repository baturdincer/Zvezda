# Playtest checklist: phase 10 (trade)

The Unity side could only be type-checked here. **After pulling, run Zvezda > Setup Project again** (game stopped): a new network prefab `Market` is created, and
`UnitEntity` and `TradeColony` gained networked fields. Then, if Unity complains about unknown prefabs, Tools > Fusion > Rebuild Prefab Table. The new models are
`supply_truck` (East) and `trade_convoy` (West). Start the AI gateway as before for the commander questions.

Also fixed in this phase: `zones.json` is now loaded by the game (phase 9 passed no zone names to the generator, so zones had numbered ids such as `zone_2_3` in the minimap caption,
the AI snapshot and the events). If you saw odd zone names or an AI that rejected your snapshot, this is the cause.

The market panel:

- [ ] A **MARKET (M)** button under the top bar; it opens a panel (and M toggles it). It names your market (East: *State exchange (planned rates)*, West: *Stock Exchange (free market)*).
- [ ] Before the market building is finished (East: Railway Depot, West: Stock Exchange) the panel says to build it and every BUY/SELL button is dimmed. After it, **SELL** a few lots of steel: the stockpile falls by 20 per lot and the currency chip rises; **BUY** does the opposite. A toast and a line in TRADE LOG report each trade.
- [ ] The lots stepper (- 1 +) changes the amounts on the buttons; Shift+click steps by five.
- [ ] **West:** sell 10 lots of steel: the price (buy/sell numbers and the DOWN tag) drops; wait a few minutes: it returns towards the base. The numbers move on their own a little. Buying pushes it up. A 4% commission is in the numbers.
- [ ] **East:** the rates never move; each good shows `quota n/8`; after trading 8 lots of one good the next trade is refused ("daily quota"), other goods still work, and after 240 s the quota is back.
- [ ] Buying then selling back the same goods always leaves you with less currency.
- [ ] Two windows: both see the same prices (West) after a trade in the other.

Caravans and colonies:

- [ ] The Railway Depot (East) trains the **Supply Truck**, the Trade Station (West) the **Trade Convoy** (unarmed, 1 population). Select it: the panel offers the goods to load, lots and a repeat toggle.
- [ ] Find a trade colony with a scout (white square on the minimap). Select it: the panel lists the three goods it buys, the room it has (%), the road length and, on each "Send" button, the profit of a trip.
- [ ] Press **Send steel**: the caravan drives to the colony (a gold line from the caravan to where it is heading), stops a moment, drives back, and the currency arrives at the depot (a toast "Caravan home: +N"). The goods leave your stockpile at the start.
- [ ] With a caravan selected, **right click the colony** does the same with the good chosen in the panel. Stop (S) or a move order on a loaded caravan sends it home with its load (the goods come back to the stockpile).
- [ ] Send again and again on the same road: the profit shown on the button falls (the room bar drops) and finally goes to zero or negative. A rested colony pays more again.
- [ ] **Repeat** toggle: the caravan keeps going while you have the goods; it stops by itself (with a message) when it cannot.
- [ ] Park an enemy unit (or a computer unit) on the road: the caravan loses part of its load with every hit ("under attack" notice) and everything when it dies ("Your Supply Truck was destroyed ... lost").
- [ ] A colony you have not found cannot be a target (rejection "has not been discovered").

AI and the computer opponent:

- [ ] Ask the commander "Should I sell some coal?" - it reads `get_market_prices`, may propose **TRADE** (a sale); the approval panel shows "Sell N lot(s) of coal at the market"; APPROVE: the sale happens; with no market building or no coal, the plan is shown as not legal now and an approved one is refused with the reason.
- [ ] Ask "Which colony should I send a caravan to?" with a caravan and a found colony: a **START_ROUTE** plan; approve it: the caravan leaves. With no caravan, or no found colony, the answer says so.
- [ ] Ask about colonies you have not found: it only mentions found ones (and never coordinates).
- [ ] Computer opponent (Normal/Hard): after about 5 minutes it sells a surplus at its market and, once it has a depot and has seen a colony, trains one caravan and keeps it on a road. Easy sells only a big surplus and never sends a caravan. Raid its caravan to see it replaced.
- [ ] Nothing that worked before broke: tribute, villages, fog of war, minimap.

Scouting (added after the first trial):

- [ ] The **Assembly** (East) and the **Capitol / City Hall** (West) now train the scout (Scout Motorcycle / Jeep); the Heavy Factory and the Motor Pool no longer do.
- [ ] Select a scout (or several): a button **Explore the whole map** appears in the selection panel. Press it: the scouts drive by themselves, one after another, to the nearest unexplored place until the fog is gone ("The map is explored." toast). Two scouts share the work.
- [ ] The button changes to "Exploring the map... click to stop"; any other order (move, stop, attack) also ends it. Unreachable spots are skipped after two tries.
