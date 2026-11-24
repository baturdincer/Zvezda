# Missions (phase 11): the two mission trees

Each bloc has its own tree of 18-19 missions in four branches (`UnityRTS/Assets/Resources/GameData/missions/{bloc}.json`); the tree is separate from the technology tree: a technology is *researched* at the Design Bureau / Research Lab for resources, a mission asks for *results* and pays a reward, and costs nothing.

**Interpretation (to be confirmed):** "mission tree" is read the way the roadmap file reads it - an EU4-style tree of prerequisite missions with a measurable goal and a reward - not scripted campaign scenarios and not a research tree.

## How it works

* States: Locked (a requirement is not Claimed yet) - Available - **Active** (the player activates it; at most `maxActive` at once: 3 in the East, 4 in the West; progress counts only while active) - Completed - **Claimed** (the player takes the reward; this is what opens the next missions) - Failed (the time limit ran out) - Excluded (a mission that excludes it is Active, Completed or Claimed).
* **East, Five-Year Plans:** every mission has a time limit from activation (7-30 minutes). Completing in time is the bonus (the reward); missing it fails the mission, takes a small penalty (a few tens of a resource, never more than the player has) and the mission may be activated again. Two pairs of crowns exclude each other (industrial giant / collectivisation, hold the line / export plan).
* **West, Initiatives and Doctrines:** no time limits; at each fork one path closes the other for good (credit expansion / fixed investments, armour / infantry doctrine, strike force / defensive doctrine, merchant fleet / protectorate).
* Objective types: `build`, `own` (measured: how many the player owns now), `train`, `gather_total`, `capture_village`, `trade_profit`, `kill`, `hold_zone` (seconds with at least 3 of the player's army in the zone and no enemy soldier there), `survive` (seconds), `research`. A `target` is an id, a role, an armour class, a building category or `any`.
* Rewards: `resources`, `unlock` (a technology granted for free: it works as if researched), `modifiers` (permanent: `hp_bonus`, `damage_bonus`, `gather_rate` like the technology effects, and `trade_bonus`: more pay for caravan deliveries). They are added to the technology effects in `Rules.Effect`.
* Events come from the host only (`MissionSystem`): a building finishes (`BuildingEntity.AddConstruction`), a unit is trained, goods are delivered or produced, a research ends, a village is paid, a caravan is home with a profit, a unit or building is destroyed (credit to the killer's owner). Each event counts for the player it belongs to, once; completed missions count no more.
* Network: three `NetworkArray<int>` per player on `PlayerAgent` (status, progress, activation time) written by the host; commands `ActivateMission` and `ClaimMission` (`A` = the mission's index in the player's own tree) through the `CommandProcessor`. The tree is shown at the Party Committee / Press Office and opens with **G** or the MISSIONS button.
* **Fog:** the AI snapshot contains only the player's own tree (`missions`), the tool `get_mission_status` returns only that, the knowledge chunks of the other bloc's missions are never returned, and the screen reads only `PlayerAgent.Local`. (Honest limit: like the stockpile, the arrays are replicated state of the player object, so a modified client could read the opponent's; hiding them completely would need private RPC state.)

## Five-Year Plans (Eastern Bloc)

Plans with a quota and a time limit: finish in time and claim the reward, miss it and pay a small penalty (you may try again). Four branches; the two crowns of each pair exclude each other.

| Branch | Mission | Goal | Time | Needs | Excludes | Reward | Penalty |
|---|---|---|---|---|---|---|---|
| Industry | **Foundations of the Plan** (`e_ind_1`) | Build 3 x Kommunalka Housing Block | 8 min | - | - | 100 steel; 100 coal | 40 coal |
| Industry | **The Steel Quota** (`e_ind_2`) | Gather 1500 steel | 12 min | Foundations of the Plan | - | 150 coal; 30 currency | 50 steel |
| Industry | **Heavy Industry** (`e_ind_3`) | Build 1 x Heavy Factory | 12 min | The Steel Quota | - | 200 steel; 80 oil | 60 steel |
| Industry | **Black Gold** (`e_ind_4`) | Gather 600 oil | 15 min | Heavy Industry | - | Stakhanovite Movement (free technology) | 40 oil |
| Industry | **The Industrial Giant** (`e_ind_5`) | Gather 300 rare metals | 20 min | Black Gold | Collectivise the Countryside | 60 currency; 150 steel; +10% gathering speed of Trudovik | 20 rare metals |
| Army | **The Call-up** (`e_arm_1`) | Train 8 x Red Guard | 10 min | Foundations of the Plan | - | 100 steel; 100 grain | 40 grain |
| Army | **Armour for the Motherland** (`e_arm_2`) | Research Five-Year Plan | 12 min | The Call-up | - | 60 currency | 20 currency |
| Army | **The Armoured Spearhead** (`e_arm_3`) | Train 4 x medium tank | 15 min | Armour for the Motherland, Heavy Industry | - | 100 oil; +10% hit points to medium tank, heavy tank | 40 oil |
| Army | **Bleed the Aggressor** (`e_arm_4`) | Destroy 15 enemy units or buildings | 20 min | The Armoured Spearhead | - | 250 steel; 100 oil | 50 steel |
| Army | **Hold the Line** (`e_arm_5`) | Hold Central Rail Junction with your army for 180 seconds | 25 min | Bleed the Aggressor | The Export Plan | 80 currency; +10% damage of infantry, at infantry | 50 coal |
| Collectivisation | **Collective Farms** (`e_col_1`) | Build 2 x Kolkhoz | 7 min | - | - | 150 grain | 40 grain |
| Collectivisation | **The Grain Quota** (`e_col_2`) | Gather 1500 grain | 12 min | Collective Farms | - | 40 currency; 100 grain | 50 grain |
| Collectivisation | **Win Over the Villages** (`e_col_3`) | Take 1 village(s) by paying the tribute | 15 min | The Grain Quota | - | 80 currency | 20 currency |
| Collectivisation | **Collectivise the Countryside** (`e_col_4`) | Own 3 villages at once | 25 min | Win Over the Villages | The Industrial Giant | 100 currency; 200 grain; +10% gathering speed of Trudovik | 60 grain |
| Foreign Trade | **Controlled Exchange** (`e_trd_1`) | Build 2 x Railway Depot | 9 min | Collective Farms | - | 80 steel | 30 steel |
| Foreign Trade | **The First Convoy** (`e_trd_2`) | Train 1 x Supply Truck | 10 min | Controlled Exchange | - | 40 currency | 15 currency |
| Foreign Trade | **State Trade** (`e_trd_3`) | Earn 150 of profit from caravan trips | 20 min | The First Convoy | - | 100 currency; +10% pay for caravan deliveries | 30 currency |
| Foreign Trade | **The Export Plan** (`e_trd_4`) | Earn 500 of profit from caravan trips | 30 min | State Trade | Hold the Line | 200 currency; +15% pay for caravan deliveries | 40 currency |

## Initiatives and Doctrines (Western Bloc)

Open-ended initiatives: no time limits, and at every fork you choose one path - the other is closed for good. Four branches.

| Branch | Mission | Goal | Time | Needs | Excludes | Reward | Penalty |
|---|---|---|---|---|---|---|---|
| Economy and Exchange | **Open for Business** (`w_ecn_1`) | Build 1 x Stock Exchange | - | - | - | 60 currency | - |
| Economy and Exchange | **Credit Expansion** (`w_ecn_2a`) | Build 3 x Suburban Housing | - | Open for Business | Fixed Investments | 40 currency; +10% gathering speed of Laborer | - |
| Economy and Exchange | **Fixed Investments** (`w_ecn_2b`) | Build 1 x Trade Station | - | Open for Business | Credit Expansion | 120 currency; 150 steel | - |
| Economy and Exchange | **The Steel Boom** (`w_ecn_3a`) | Gather 2000 steel | - | Credit Expansion | - | 60 currency; Free Enterprise (free technology) | - |
| Economy and Exchange | **Dividends** (`w_ecn_3b`) | Earn 200 of profit from caravan trips | - | Fixed Investments | - | 150 currency | - |
| Technology | **The Laboratory** (`w_tec_1`) | Build 1 x Research Laboratory | - | - | - | 40 currency | - |
| Technology | **Doctrine of Armour** (`w_tec_2a`) | Research Armored Doctrine | - | The Laboratory | Doctrine of Infantry | 60 currency | - |
| Technology | **Doctrine of Infantry** (`w_tec_2b`) | Research Shaped Charges | - | The Laboratory | Doctrine of Armour | 60 currency | - |
| Technology | **Sherman Line** (`w_tec_3a`) | Train 4 x medium tank | - | Doctrine of Armour | - | 100 oil; +10% hit points to medium tank, heavy tank | - |
| Technology | **Bazooka Brigades** (`w_tec_3b`) | Train 8 x Bazooka Team | - | Doctrine of Infantry | - | 100 steel; 100 coal; +10% damage of at infantry | - |
| Mobile Army | **The Motor Pool** (`w_mob_1`) | Build 1 x Motor Pool | - | - | - | 60 oil | - |
| Mobile Army | **Fast Response** (`w_mob_2`) | Train 2 x Jeep | - | The Motor Pool | - | 100 steel | - |
| Mobile Army | **Mobile Reserve** (`w_mob_3`) | Have an army of 12 units | - | Fast Response | - | 60 currency; 80 oil | - |
| Mobile Army | **Strike Force** (`w_mob_4a`) | Destroy 15 enemy units or buildings | - | Mobile Reserve | Defensive Doctrine | 100 currency; +10% damage of infantry, at infantry, light vehicle | - |
| Mobile Army | **Defensive Doctrine** (`w_mob_4b`) | Hold Central Rail Junction with your army for 150 seconds | - | Mobile Reserve | Strike Force | 100 currency; +15% hit points to infantry, at infantry | - |
| Diplomacy and Trade | **Trade Partners** (`w_dip_1`) | Train 1 x Trade Convoy | - | - | - | 40 currency | - |
| Diplomacy and Trade | **Village Diplomacy** (`w_dip_2`) | Take 1 village(s) by paying the tribute | - | Trade Partners | - | 80 currency | - |
| Diplomacy and Trade | **The Merchant Fleet** (`w_dip_3a`) | Earn 300 of profit from caravan trips | - | Village Diplomacy | The Protectorate | 100 currency; +15% pay for caravan deliveries | - |
| Diplomacy and Trade | **The Protectorate** (`w_dip_3b`) | Own 3 villages at once | - | Village Diplomacy | The Merchant Fleet | 100 currency; +10% gathering speed of Laborer | - |

The rewards are a first guess; their balance is tuned in phase 12.
