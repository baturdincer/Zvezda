# Zvezda - Rules and Strategy Knowledge

Each `##` section below is one retrievable knowledge chunk. The id in the HTML comment is the
source id returned by `search_game_knowledge`. Unit, building and technology records are generated
from the game data JSON files (see `build_index.py`), so this file only holds rules and strategy.

## Resource rules
<!-- id: rule_resources_v1 -->
There are six resources. Steel is the basic construction and armor material. Coal equips infantry and
feeds most buildings. Oil runs vehicles and advanced research. Steel, coal, oil and rare metals are
gathered: Trudoviks mine them from deposits, carry 10 units per trip and must walk the load back to a
drop-off point (the Comrades' Assembly or a Supply Depot), so deposits far from a drop-off yield less.
Grain is grown, not mined: a Collective Farm produces it every second and more with Trudoviks working
on it. Rare metals lie in a few veins far from the bases and are needed for advanced armor, rockets and
the top technologies. Currency (Ruble for the Eastern Bloc, Dollar for the Western Bloc) cannot be
gathered: it comes from the starting stock, a Tax Office, and later from trade. Deposits are finite
and disappear when empty; farms never run dry. Each player starts with 250 steel, 250 coal, 50 oil,
150 grain, 100 currency and 4 Trudoviks. Only one small oil deposit lies near each base; the large
oilfields are in the northwest and southeast corners and at the Central Rail Junction.

## Grain, farms, depots and rare metals
<!-- id: rule_economy_v1 -->
Trudoviks and infantry cost grain, so an army needs a farm early. Build a Collective Farm soon after the
first Kommunalka and right-click it with Trudoviks to put them to work (up to four per farm); a farm
with four workers yields several times what it makes alone. A Supply Depot is a second drop-off point:
build it beside a distant steel, coal or oil deposit and every worker there carries a much shorter way.
Rare metals are scarce on purpose: two veins in the far corners belong to nobody, and one far vein lies
on each side of the map. Reach them with a scout first and escort the workers. Currency cannot be mined
or worked: a Tax Office adds a small steady amount, and some technologies cost it. If you are short of
something, ask what the shortage is blocking: the commander's resource report names the bottleneck.

## Population rules
<!-- id: rule_population_v1 -->
Every unit uses population: infantry, Trudoviks and the Scout Motorcycle use 1, the T-34 and the
Katyusha use 2. The Comrades' Assembly provides 10 population and each Kommunalka Housing Block adds
8, up to a hard maximum of 60. A unit cannot be trained when it would exceed the population cap, so
build a Kommunalka before the cap is reached. Losing a Kommunalka lowers the cap but does not kill
existing units.

## Building prerequisites
<!-- id: rule_prerequisites_v1 -->
Buildings are constructed by workers. Housing and farms have no prerequisite. Production buildings require the headquarters;
the technology building requires a completed vehicle production building. Every unit is trained at exactly one building and
some units additionally require a technology; every technology is researched at one building, one at a time per building. A
building under construction provides nothing until it is finished. Content marked for one bloc is not offered to the other.

## Combat and counter rules
<!-- id: rule_counters_v1 -->
Combat uses armour classes: infantry, anti-tank infantry, light vehicles, medium tanks, heavy tanks, artillery and buildings.
Each weapon type has a damage multiplier against each class. Rifles are good against anti-tank infantry (x1.6) and artillery crews
(x1.3) and almost useless against tanks (x0.2 medium, x0.1 heavy). Anti-tank weapons deal x2.5 to medium tanks, x2 to light
vehicles and x1.6 to heavy tanks but only x0.5 to infantry. Tank guns are the all-rounder (x1.6 infantry, x1.3 light vehicles).
Tank-destroyer guns deal x2 to medium tanks and x1.8 to heavy tanks but x0.6 to infantry. Heavy guns are good against everything.
Artillery deals x3 to buildings and x1.5 to infantry but only x0.5 to medium tanks. Rule of thumb: against tanks train anti-tank
infantry or tank destroyers, against anti-tank teams train rifle infantry, against massed infantry train tanks, escort artillery.
Units automatically attack enemies that come into range.

## Win condition
<!-- id: rule_win_condition_v1 -->
A player loses when their Comrades' Assembly is destroyed; the other player wins the match. The
Assembly cannot be rebuilt, so it must always be defended. Destroying other buildings or all units
does not end the match by itself.

## Fog of war
<!-- id: rule_fog_of_war_v1 -->
Each player only sees the areas inside the sight radius of their own units and buildings. Enemy
units and buildings outside that vision are hidden, and the enemy's resources, population and
research are never visible. The Scout Motorcycle has the largest sight radius (14) and is the
cheapest way to explore. The Gosplan AI Commander is bound by the same rule: it only knows about
enemies the player can currently see and cannot reveal hidden positions.

## Eastern Bloc opening strategy
<!-- id: strategy_opening_v1 -->
<!-- faction: east -->
A solid opening: keep the Assembly training Trudoviks until there are about 10, put the first four
on coal and steel evenly, build a Kommunalka before population reaches 10 and a Collective Farm
within the first two minutes (Trudoviks cost grain), then an Enlistment Office for infantry and a Heavy Factory for vehicles.
Send two Trudoviks to the small oil deposit near the base early, because the Five-Year Plan and all
vehicles need oil. Train a Scout Motorcycle to find the enemy and to see attacks coming.

## Eastern Bloc: defending the base
<!-- id: strategy_defense_v1 -->
<!-- faction: east -->
When the base is attacked, first identify the attackers. Against T-34 tanks, Bronebóyshchiks are the
cost-efficient answer: roughly two Bronebóyshchiks per tank. Against infantry, T-34s or a larger
group of Red Guards work. Gather the army at the threatened zone before engaging instead of sending
units one by one, and pull Trudoviks away from the fight because they die quickly. Never let the
army leave the base undefended while the enemy army position is unknown.

## Eastern Bloc: economy and technology timing
<!-- id: strategy_economy_tech_v1 -->
<!-- faction: east -->
Research is an investment: the Five-Year Plan takes 40 seconds and costs steel, coal, oil and currency,
during which those resources cannot buy defenders. Do not start it while under attack
unless the defense is already paid for. The Stakhanovite Movement pays for itself once there are
eight or more Trudoviks. A balanced mid-game economy has about 6 Trudoviks on steel, 5 on coal, 4 on oil, 4 on a farm and 2 on
rare metals. If a resource is piling up unused, move Trudoviks off it.

## Eastern Bloc: attacking and sieging
<!-- id: strategy_attack_v1 -->
<!-- faction: east -->
To win, the enemy Comrades' Assembly must be destroyed; it has 1500 health. Katyushas are the most
efficient siege unit because of their triple damage against buildings, but they need an escort of
T-34s or Red Guards. Scout first: attacking into unexplored fog risks meeting a counter army.
Raiding enemy Trudoviks with T-34s slows the enemy economy.

## Repair, healing, capture, demolition and auras
<!-- id: rule_support_v1 -->
Some units have special abilities. A repairing unit restores the hit points of a finished building or vehicle of the classes it can
repair (right click the damaged target); a full repair costs 40 percent of the target's price, paid as the hit points come back, and
it stops when the player cannot pay. A healing unit restores friendly infantry for free. A capturing unit takes over an enemy
building that is at or below half health and is not a headquarters; progress falls back when nobody is capturing. The owner can
demolish any own building except the headquarters: 40 percent of its price comes back (75 percent for a construction site) plus
anything still in the queue. An aura gives friendly units of certain classes within its range a bonus to damage, speed or armour; the
best aura of a kind counts, they do not add up.

## Eastern Bloc: how the economy and the army fit together
<!-- id: strategy_east_economy_v1 -->
<!-- faction: east -->
The Eastern Bloc wins by numbers and by planning. A Kolkhoz takes five workers (0.4 grain per second alone plus 0.8 per worker) so
plan for more Trudoviks than usual; Trudoviks cost only 40 grain. A Kommunalka costs 50 steel and gives ten population, so housing is
cheap: build it ahead of need. The Railway Depot (60 steel, 20 coal) is the cheapest drop-off in the game: put one next to the oil
fields and the rare-metal veins. The Party Committee makes 0.4 currency per second by itself; currency pays for the Five-Year Plans
and for Commissars, so build one before the first Five-Year Plan (50 currency) and the Second Five-Year Plan (80 currency).
Stakhanovite Movement pays back from about eight Trudoviks.

## Eastern Bloc: armour in two steps
<!-- id: strategy_east_armor_v1 -->
<!-- faction: east -->
Infantry comes from the Enlistment Office, all vehicles from the single Heavy Factory, so protect it and keep a second factory in mind
if the first is lost. The Five-Year Plan unlocks the T-34 and the Katyusha; the Second Five-Year Plan (needs the first) unlocks the
SU-100 tank destroyer and the IS-2 heavy tank. Both heavy units need rare metals (SU-100 14, IS-2 35), so send Trudoviks to the far veins
and put a Railway Depot there. Sloped Armor adds 20 percent hit points to medium and heavy tanks. A strong mid-game army is
Opolchenets and Red Guards in front, Bronebóyshchiks behind them, a Commissar in the middle, T-34s and SU-100s as the core, an IS-2 or two
to break the line and Katyushas behind everything.

## Eastern Bloc: choosing the counter
<!-- id: strategy_east_counters_v1 -->
<!-- faction: east -->
Against medium tanks the Bronebóyshchik (x2.5) and the SU-100 (x2, from range 8.5) are the answers; against heavy tanks the same, as the
IS-2 is slow. Against anti-tank infantry use Red Guards (x1.6) or Opolchenets in numbers. Against massed infantry the T-34 (x1.6) and the
IS-2 (x1.5). Sappers hit buildings four times as hard, so a handful of them with an escort ends a siege quickly and they repair your own
buildings (not vehicles). A Commissar gives +15 percent damage to infantry within 7 units: keep him behind the line. The Fortified Gun
Emplacement (14 damage every 1.4 seconds, range 8.5) holds a choke point or an outlying depot but cannot move. The Eastern Bloc cannot
repair vehicles or heal infantry, so trade units for the enemy's units; retreating does not restore them.

## Western Bloc: opening and economy
<!-- id: strategy_west_economy_v1 -->
<!-- faction: west -->
The Western Bloc is limited by population, not money, so every unit must count. Keep the Capitol training Laborers until about ten,
put four on coal and steel, build Suburban Housing (+8 population) before the cap, a Farm (three Laborers each earn 1.2 grain per second)
and a Barracks within the first minutes. Most Western units cost currency, so the Stock Exchange (0.6 currency per second by itself, needs a
Motor Pool) is not optional: build the Motor Pool, then the Stock Exchange, then the Research Laboratory. A Trade Station is a drop-off for
far deposits and adds 0.2 currency per second. Free Enterprise makes Laborers gather 20 percent faster.

## Western Bloc: armour in two steps
<!-- id: strategy_west_armor_v1 -->
<!-- faction: west -->
Infantry comes from the Barracks and vehicles from the Motor Pool, two separate buildings, so losing one does not stop all production.
Armored Doctrine (80 currency) unlocks the M4 Sherman and the M7 Priest; Advanced Armor (needs it, 100 currency) unlocks the M18 Hellcat and
the M26 Pershing. The Pershing and the Hellcat need rare metals (38 and 14), so send Laborers to the far veins and put a Trade Station
there. Field Command unlocks the Captain. A strong army: GI Riflemen and a Medic in front, Bazooka Teams behind, an Engineer with the tanks,
a Captain in the middle, Shermans and Hellcats as the core, a Pershing to break the line and Priests behind everything.

## Western Bloc: counters, repair and healing
<!-- id: strategy_west_counters_v1 -->
<!-- faction: west -->
Against medium tanks the Bazooka Team (x2.5) and the Hellcat (x2, range 8, speed 7) are the answers, against heavy tanks the same. Against
anti-tank infantry use GI Riflemen (x1.6). Against massed infantry use Shermans (x1.6) and the Pershing (x1.5); a Bunker (10 damage a second,
range 7) holds a choke point but does nothing to tanks. The West wins by staying alive: the Engineer repairs buildings and vehicles (10 hp/s,
40 percent of the price for a full repair), the Medic heals infantry for free (6 hp/s), so pull wounded units back instead of trading them. The
Engineer also captures enemy buildings below half health, a cheap way to take an outlying depot or exchange. The Captain gives every friend
within 8 units +10 percent speed: use it to flank and to retreat. Keep Medics and Engineers behind the line; they are fragile.

## Neutral villages and trade colonies
<!-- id: rule_neutrals_v1 -->
Every map holds neutral villages and trade colonies at places picked from the map seed, equally far from every player. A village is taken by
paying its tribute (60 currency) with one of your units standing next to it; while it is neutral its militia fires at any unit that comes near,
so pay quickly or approach with a group. An owned village yields 6 grain and 2 currency every 10 seconds and sees around itself; an enemy can
buy it away by paying the tribute again, but only while its owner has no unit next to it. A village cannot be destroyed. A trade colony is a
neutral railway halt on the coast: it cannot be attacked or owned, and trade caravans run to it (see the trade rules). You only know the villages
and colonies you have found: a place in the fog is not on the list, and a village seen earlier may have changed hands since (its owner is shown as
unknown when it is out of sight).

## Taking villages
<!-- id: strategy_villages_v1 -->
A village is a cheap second income: the 60 currency tribute pays back in about five minutes from the currency alone and the grain is a free farm. The
East has little currency (the Party Committee makes 24 a minute), so it buys the village nearest to its base first; the West, which also spends
currency on units, earns it back faster with the Stock Exchange running. Scouts find villages; send a group of infantry with them, because the
neutral militia shoots and a lone worker dies. Keep a unit next to a village you own: it cannot be bought away while you stand there. Explore the
zones between the two bases early, because the villages lie between them and equally far from both players.

## Trade: the market
<!-- id: rule_market_v1 -->
Goods (steel, coal, grain, oil, rare metals) are bought and sold for the currency at your bloc's own market, in lots of 20 units, up to 20 lots a trade.
The Eastern market is the Railway Depot's planned exchange: rates are fixed, the state buys 15 percent under and sells 15 percent over the plan price, there is
no commission, and every good has a daily quota of 8 lots (160 units) per player; the quota resets every 240 seconds. The Western market is the Stock Exchange's
free market: the price of each good swings around its base price (never below 60 percent or above 160 percent), moves against you with every lot you trade, drifts
back to the average within minutes, and a 4 percent commission is taken on every trade; there is no quota. Buying and then selling the same goods always loses
money, so the market is for turning a surplus into currency or covering a shortage, not for profit. Base prices per unit: steel 0.4, coal 0.4, grain 0.35, oil 1.0,
rare metals 3.5 currency. Prices are public. You need the finished market building to trade.

## Trade: caravans and colonies
<!-- id: rule_caravans_v1 -->
The Supply Truck (East, trained at the Railway Depot) carries 80 units and the Trade Convoy (West, trained at the Trade Station) carries 100 to a trade colony you
have found. The goods leave your stockpile when it sets out; it drives to the colony, sells them there, and brings the money home (the money arrives only when it is
back at a depot). A colony pays a multiple of the base price (about 1.2 to 1.5 for the goods it wants) that falls to 40 percent of that as it fills up with your goods
and recovers slowly (about one unit a second), and the longer the road the better the price (0.3 percent per unit of distance, at most 40 percent). A route must be
at most 150 long (there is no minimum: a depot next to a colony can trade with it). Harbour colonies want steel, coal and grain; garrison towns grain, oil and coal; rail junctions rare metals, oil and steel. The same road
again and again pays less each trip and finally less than selling at home, so spread trips over several colonies and goods. Caravans are unarmed: an enemy that
catches one takes its load in proportion to the damage and all of it when the caravan dies. A caravan can be set to repeat its trip.

## Trade strategy
<!-- id: strategy_trade_v1 -->
Trade is a second, modest income (a caravan on a fresh road earns roughly as much as a Party Committee, 20 to 40 currency a minute), not a way to win without an army. Sell
only a real surplus and keep a reserve of 150 of each good; a stockpile that sits idle is worth nothing. Sell what the free market is paying well for (trend up) and wait
when the trend is down; at the planned market sell early in the day while the quota lasts. Send caravans on roads that do not cross the enemy's army, scout the road first,
and prefer the colony that has the most room for the good. The Western player spends more currency on units, so trade pays back sooner there; the Eastern player buys
the Commissar and technologies with the currency it makes.

## Missions
<!-- id: rule_missions_v1 -->
Each bloc has its own mission tree, shown at the Party Committee (East) or the Press Office (West) and opened with G. A mission asks for a result - build, own, train, gather a total, take a
village, earn caravan profit, destroy enemies, hold a zone, survive, research - and pays a reward: resources, a technology for free, or a permanent modifier (hit points, damage, gathering speed, pay for
caravans). Missions cost nothing, unlike technologies. A mission is available once everything it needs has been claimed; you ACTIVATE it (only active missions count; the tree allows 3 active at
once in the East and 4 in the West) and CLAIM the reward when it is completed. Some missions exclude each other: activating one closes the other for good. The East's Five-Year Plans have a time limit from
activation: miss it and the mission fails with a small penalty (it may be tried again); finishing in time is the bonus. The West's Initiatives and Doctrines have no time limits, but every fork is a choice.
You only see your own bloc's tree; nothing is known about the opponent's missions.

## Choosing missions
<!-- id: strategy_missions_v1 -->
Claim what is completed first: a reward does nothing until it is taken and it unlocks the next missions. Activate the missions you are already doing: gathering totals and building counts progress on their
own while you play, so start the matching missions early. In the East keep the three slots busy with plans whose limit you can meet (a plan you cannot finish in time costs a penalty), and pick the crown that
fits your game: the industrial and collectivisation crowns exclude each other, and so do holding the line and the export plan. In the West a fork decides your style: credit or investment, armour or infantry,
a strike force or a defensive doctrine, a merchant fleet or a protectorate - choose the one your army and economy already point to.

## Phases of the game and what to do in each
<!-- id: strategy_phases_v1 -->
The commander reads the situation as a phase (tool get_game_phase), worked out only from what the player can see. UNDER_ATTACK: enemy soldiers stand in a zone where the player has buildings, or something was hit in the last 25 seconds:
defend first with the counter to what attacks, pull the army back, repair, and postpone caravan trips and expansion. ENEMY_ARMY_DESTROYED: the player has destroyed at least three enemy units lately, has seen no enemy soldier for 20 seconds and still has an
army: do not train more soldiers; press the advantage by raiding the enemy workers and buildings that were seen (MOVE_GROUP to their zone), take villages, expand, invest in the economy, trade and missions. Example: 12 Red Guards, no enemy in sight for
75 seconds, 9 kills, 900 steel idle - raid the enemy workers, build a second production building or sell the surplus; adding Red Guards is the wrong answer. ARMY_ADVANTAGE: the army is at least twice as strong as the enemy army in sight: attack it, produce only
what the fight needs. POP_CAPPED: build housing before anything that trains units. EARLY_ECONOMY (first five minutes or a tiny army): workers on every resource, the grain and housing buildings of your own bloc (Kolkhoz and Kommunalka in the East, Farm and Suburban Housing in the West), the production building, a scout; no attack. ECONOMY_SURPLUS: a stockpile of
600 or more is idle: spend it on the units the army lacks, technology, buildings and missions, or sell it. STEADY: grow the economy, work the active missions, scout. "No enemy in sight" never means that none exists: the enemy army may be elsewhere.
Legal is not the same as wise: the rules allow training soldiers when the enemy army is gone, but the plan should not.

