# Zvezda - Rules and Strategy Knowledge

Each `##` section below is one retrievable knowledge chunk. The id in the HTML comment is the
source id returned by `search_game_knowledge`. Unit, building and technology records are generated
from the game data JSON files (see `build_index.py`), so this file only holds rules and strategy.

## Resource rules
<!-- id: rule_resources_v1 -->
There are three resources. Steel is the basic construction and armor material and is needed for
every building and most units. Coal feeds the workforce: Trudoviks and infantry cost mostly coal.
Oil is the advanced resource: vehicles (T-34, Scout Motorcycle, Katyusha) and advanced research need
oil. Trudoviks gather 10 units per trip and must carry them back to the Comrades' Assembly, which is
the only drop-off point, so deposits far from the Assembly yield resources more slowly. Deposits are
finite and disappear when empty. Each player starts with 250 steel, 250 coal, 50 oil and 4 Trudoviks.
Only one small oil deposit lies near each base; the large oilfields are in the northwest and
southeast corners and at the Central Rail Junction, so oil must be fought for.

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
on coal and steel evenly, build a Kommunalka before population reaches 10, then a Heavy Foundry.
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
Research is an investment: the Five-Year Plan costs 200 steel, 150 coal and 100 oil and takes 40
seconds, during which those resources cannot buy defenders. Do not start it while under attack
unless the defense is already paid for. The Stakhanovite Movement pays for itself once there are
eight or more Trudoviks. A balanced mid-game economy has about 6 Trudoviks on steel, 5 on coal and 4
on oil. If a resource is piling up unused, move Trudoviks off it.

## Attacking and sieging
<!-- id: strategy_attack_v1 -->
To win, the enemy Comrades' Assembly must be destroyed; it has 1500 health. Katyushas are the most
efficient siege unit because of their triple damage against buildings, but they need an escort of
T-34s or Red Guards. Scout first: attacking into unexplored fog risks meeting a counter army.
Raiding enemy Trudoviks with T-34s slows the enemy economy.
