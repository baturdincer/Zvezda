# Trade (phase 10): how the numbers work

All numbers live in `UnityRTS/Assets/Resources/GameData/trade.json`; the pure code is `Sim/Trade/MarketSim.cs` (prices, quotas, colony room, caravan revenue) and
`TradeRules.cs` (the legality of the two commands). The AI and the tests read the same file, and `ai/common/trade.py` mirrors the arithmetic for the advisory
pre-check (the numbers it produces are compared with the C# code in `tools/simtests`, through `ai/tests/golden/trade_snapshot.json`).

## Two layers

1. **The market** (your bloc's own building: East Railway Depot, West Stock Exchange): any of steel, coal, grain, oil, rare metals against the currency, in lots of
   20 units (1 to 20 lots a trade). Base prices per unit in currency: steel 0.40, coal 0.40, grain 0.35, oil 1.00, rare metals 3.50 (the ratios follow the
   worth table of `docs/design/rosters.md`: a currency is worth about 3 steel).
2. **Caravans to trade colonies**: an unarmed caravan (East Supply Truck, 80 units, trained at the Railway Depot; West Trade Convoy, 100 units, at the Trade
   Station) takes goods to a colony the player has found, sells them there at a better price and brings the money home.

## The market, per bloc

| | East: State exchange (planned) | West: Stock Exchange (free market) |
|---|---|---|
| Price | fixed at the plan price, never moves | moves with trading, swings by itself, returns to the average |
| Spread / commission | the state buys 15% under and sells 15% over the plan price; no commission | no spread; 4% commission on every trade |
| Limit | **daily quota** 8 lots (160 units) per good per player, resets every 240 s | no quota |
| Price impact | none | every lot moves the price 4% against the trader (a big trade pays a worse price lot by lot) |
| Drift | none | back to the base price by 1.2% of the gap per second; ±3% random step every 15 s (deterministic from the match seed) |
| Bounds | - | 60% to 160% of the base price |

Buying and selling the same goods again always loses money (spread or commission, and the price moves against you): the market turns a surplus into
currency or covers a shortage, it is not a profit machine. Tests: `MarketTests.Buying_and_selling_the_same_goods_again_and_again_only_loses_money`,
`Prices_stay_between_their_limits_whatever_is_traded`, `The_planned_market_has_fixed_rates_no_commission_and_a_daily_quota`.

## Caravans and colonies

* A colony of a **kind** (`harbor`: steel, coal, grain; `garrison_town`: grain, oil, coal; `rail_junction`: rare metals, oil, steel) buys only those goods. Colonies of one orbit
  are alike, so every player has one of each kind at the same distance.
* Price per unit = base price × the colony's multiple (1.2 to 1.5) × **stock factor** × (1 + **distance bonus**).
  * The stock factor goes from 1 (the colony is hungry) down to `floorMul` 0.4 (it is full of your goods); each delivery uses up room, the colony recovers about
    one unit per second. The price is taken half way through the delivery, so a big load is paid at a falling price.
  * The distance bonus is 0.3% per unit of road, at most 40%. A route may be at most 150 long (no minimum) (from the depot the caravan starts from).
* **Profit** = revenue at the colony − what the same goods fetch at the home market now. Example (80 steel to a Harbour colony 90 away, a fresh colony): 56 at the colony against
  27 at the Eastern market (30 at the Western one). Driving the same road with the same good again and again (a 30 second round trip, the colony recovering in between) stops
  paying after about eight trips (`The_same_road_again_and_again_pays_less_each_time_until_it_is_not_worth_it`); averaged over ten minutes one caravan earns 5-40 a minute
  (`Trade_income_is_a_supplement_not_a_replacement_for_the_economy`), about what the East's Party Committee gives. What lasts is the colony's recovery, about 54 units of each good
  a minute: more colonies and more goods are what earn more, which is why the same road is a trap and the AI is told to spread trips.
* The goods leave the stockpile when the caravan sets out; the money arrives when it is back at a depot. Stop (or Move) turns a loaded caravan back home with its load.
* **Risk:** a caravan has no weapon. Every hit takes away `lossPerDamage` (1.5) times the share of its hit points it lost from the goods and the money on board; when it dies all of
  it is gone (the owner gets a "caravan lost" notice).
* A route can be set to **repeat**: the caravan reloads at the depot while it has the goods and the colony is still worth it.

## Why it cannot become the only strategy

Commission/spread, the daily quota, price impact, the colony's room, the distance cap, the caravan's cost (a vehicle, population 1) and its defencelessness each cut the income;
the population cap and the need for a Railway Depot / Trade Station / Stock Exchange gate it. The balance is a set of tests with ranges, not a promise: the numbers in `trade.json`
are the knobs and the first playtest is what tunes them.

## Fog of war

Prices are public. A colony is told to the AI only after the player has explored its ground (`TradeReport`, `get_trade_routes`); the host accepts a `StartRoute` only for a colony one of the player's
units or buildings has been close enough to see (`TradeColony.DiscoveredBy`). The AI never gets a position or a player index for a colony; own caravans are own state.

## What is not in this phase

* Villages stay as in phase 9 (tribute and yield); "buying and selling small amounts at a village" from the roadmap sketch is not done (the roadmap lists it under the layers, but the
  prompt of this phase asks only for the market and the caravans).
* No loot for the attacker when a caravan is killed, no escort order, no rail/train transport for the East (a truck only): the roadmap sketch mentions trains.
