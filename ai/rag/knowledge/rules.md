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
Buildings are constructed by Trudoviks. The Kommunalka has no prerequisite. The Heavy Foundry
requires a Comrades' Assembly. The Design Bureau requires a completed Heavy Foundry. All military
units are trained at the Heavy Foundry; Trudoviks are trained at the Comrades' Assembly. The T-34 and
the Katyusha additionally require the Five-Year Plan technology. All research is done at the Design
Bureau, one technology at a time per bureau. A building under construction provides nothing until it
is finished.

## Combat and counter rules
<!-- id: rule_counters_v1 -->
Combat uses a counter triangle. Bronebóyshchik anti-tank riflemen deal triple damage to vehicles and
therefore beat the T-34. The T-34 deals 150% damage to infantry and beats Red Guards. Red Guards deal
double damage to anti-tank infantry and beat Bronebóyshchiks, but only 40% damage to vehicles. The
Katyusha deals triple damage to buildings but is fragile, and the Scout Motorcycle loses every fight.
Rule of thumb: against tanks train Bronebóyshchiks, against anti-tank teams train Red Guards, against
massed Red Guards train T-34s. A mixed army of Red Guards screening Bronebóyshchiks is safe against
most attacks. Units automatically attack enemies that come into range.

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

## Opening strategy
<!-- id: strategy_opening_v1 -->
A solid opening: keep the Assembly training Trudoviks until there are about 10, put the first four
on coal and steel evenly, build a Kommunalka before population reaches 10 and a Collective Farm
within the first two minutes (Trudoviks cost grain), then a Heavy Foundry.
Send two Trudoviks to the small oil deposit near the base early, because the Five-Year Plan and all
vehicles need oil. Train a Scout Motorcycle to find the enemy and to see attacks coming.

## Defending the base
<!-- id: strategy_defense_v1 -->
When the base is attacked, first identify the attackers. Against T-34 tanks, Bronebóyshchiks are the
cost-efficient answer: roughly two Bronebóyshchiks per tank. Against infantry, T-34s or a larger
group of Red Guards work. Gather the army at the threatened zone before engaging instead of sending
units one by one, and pull Trudoviks away from the fight because they die quickly. Never let the
army leave the base undefended while the enemy army position is unknown.

## Economy and technology timing
<!-- id: strategy_economy_tech_v1 -->
Research is an investment: the Five-Year Plan takes 40 seconds and costs steel, coal, oil and currency,
during which those resources cannot buy defenders. Do not start it while under attack
unless the defense is already paid for. The Stakhanovite Movement pays for itself once there are
eight or more Trudoviks. A balanced mid-game economy has about 6 Trudoviks on steel, 5 on coal, 4 on oil, 4 on a farm and 2 on
rare metals. If a resource is piling up unused, move Trudoviks off it.

## Attacking and sieging
<!-- id: strategy_attack_v1 -->
To win, the enemy Comrades' Assembly must be destroyed; it has 1500 health. Katyushas are the most
efficient siege unit because of their triple damage against buildings, but they need an escort of
T-34s or Red Guards. Scout first: attacking into unexplored fog risks meeting a counter army.
Raiding enemy Trudoviks with T-34s slows the enemy economy.
