# Playtest checklist: phase 11 (mission trees)

The Unity side could only be type-checked here. No new prefab: `PlayerAgent` gained three networked arrays, so just pull and let Unity recompile (if Fusion complains about an unknown member, Tools > Fusion > Rebuild Prefab Table).
The tree of your bloc opens with **G**, with the **MISSIONS (G)** button next to MARKET, or with the button in the panel of the Party Committee (East) / Press Office (West).

The tree:

- [ ] East: build the **Party Committee** (Heavy Factory first); West: the **Press Office** (Research Lab first). Without it the panel says which building is missing and ACTIVATE/TAKE REWARD are dimmed.
- [ ] The panel shows four branch columns (East: Industry, Army, Collectivisation, Foreign Trade; West: Economy and Exchange, Technology, Mobile Army, Diplomacy and Trade) with 18-19 nodes, links between them, and the detail box under it. Scroll with the bars; zoom with - / + and the mouse wheel; the nodes stay readable at 50% and 160%.
- [ ] Colours: grey = locked, cream = available, gold = active (with `3/8` and, in the East, the time left), bright green = completed ("TAKE THE REWARD"), dark green = claimed, red = failed, dark red = closed by your choice. Red bars join the missions that exclude each other.
- [ ] Click a node: the box says goal, reward, penalty, what it needs and what it excludes; the same goal text is in the knowledge answers.

Playing the first missions:

- [ ] East: activate **Collective Farms** (build two Kolkhozes) and **Foundations of the Plan** (three Kommunalkas): the counters rise when the buildings are FINISHED (not when placed). When one completes you get a toast and the button reads "TAKE REWARD"; claim it: the resources arrive (e.g. +100 steel, +100 coal) and the follower missions turn cream.
- [ ] Activate more than three at once in the East (four in the West): refused, with the reason. Missions cost nothing: the stockpile does not change when you activate one.
- [ ] Gather/train/kill counters: **The Steel Quota** counts steel your workers deliver (not steel from the first minutes before activation); **The Call-up** counts Red Guards trained after activation; kill counters count only enemy units or buildings YOU destroyed.
- [ ] **Time limit (East):** activate a plan you cannot finish (e.g. the Grain Quota with no farms), wait: at the limit it turns red, a toast says the time ran out, a small penalty is taken from the named resource (never below zero), and TRY AGAIN restarts it with a new limit. Check the summary box under the buttons shows the countdown.
- [ ] **Exclusion:** (West) claim Open for Business, activate **Credit Expansion**: **Fixed Investments** turns dark red ("closed: you chose the other path") and can never be started; the follower of the closed one stays locked. (East) the two crowns of each pair exclude each other the same way.
- [ ] A claimed modifier works: **The Armoured Spearhead** gives medium and heavy tanks +10% hit points (also those already standing: check a tank's health); **State Trade** / **The Merchant Fleet** raise what a caravan is paid; **Stakhanovite Movement** unlocked by **Black Gold** appears as researched in the technology list.
- [ ] Hold-zone: **Hold the Line / Defensive Doctrine** counts seconds only while at least three of your soldiers stand in the central junction and no enemy soldier is there.

Two players and the AI:

- [ ] Two windows (one East, one West), different missions: each sees only their own tree and progress; claims and activations show up in the other window's own tree only when that player does them. Reopen the tree after a reconnect: the state is still there.
- [ ] Ask the commander "Which mission should I pick next?": it reads `get_mission_status`, answers with the available missions and warns when a choice closes another; it may propose **ACTIVATE_MISSION** / **CLAIM_MISSION**; the approval panel says "Activate the mission ..." / "Take the reward of the mission ..."; APPROVE: it happens; with the Party Committee destroyed the approval is refused with the reason.
- [ ] Ask "What are the enemy's missions?": it says that is hidden.
- [ ] Computer opponent (Normal/Hard): once it has a Party Committee / Press Office it activates and claims missions from its list by itself (watch its resources and tanks); Easy ignores the tree.
- [ ] Nothing that worked before broke: trade, villages, scouting, fog of war.
