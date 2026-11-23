# Playtest checklist: phase 8c (Western roster)

The Unity side could only be type-checked here. No new networked field was added, so **Zvezda > Setup Project does not have to be run again**
(run it anyway if Unity complains). There are 22 new models (`Resources/Models/*.bytes`; Unity imports them itself) and some old ones were removed.
Nothing is shared between the blocs any more: **both blocs have their own headquarters, worker, units, buildings and technologies.** Play both.

Start-up:

- [ ] No compile errors. Pick WEST in the lobby: you start with a **Capitol** and four **Laborers**; EAST with the Assembly and four Trudoviks. Victory/defeat text names the right headquarters.

Western build menu (select a Laborer):

- [ ] Eight buttons at the start: Suburban Housing, Farm, Barracks, Motor Pool, Trade Station, Radar Station, Bunker (needs a Barracks), plus Research Laboratory / Stock Exchange / Press Office after their prerequisites (Motor Pool, then Research Laboratory). Nothing overflows (also at 1024x600; press **F9**). No Eastern building appears.
- [ ] Costs read well: `70 steel, 20 coal` (Suburban Housing), `100 steel, 40 coal` (Barracks), `150 steel, 80 coal, 50 Dollar` (Stock Exchange).

Production:

- [ ] Capitol trains Laborers (50 grain). Barracks: GI Rifleman, Bazooka Team, Engineer, Medic, Captain (Captain needs Field Command). Motor Pool: Jeep, M4 Sherman and M7 Priest (need Armored Doctrine), M18 Hellcat and M26 Pershing (need Advanced Armor). Research Laboratory: Armored Doctrine, Advanced Armor, Field Command, Free Enterprise, Shaped Charges.
- [ ] Most units cost some **Dollars** (GI 10, Sherman 15, Pershing 40): the top-bar currency chip reads USD and falls as you train. Eastern players see RUB.
- [ ] All 22 Western models look right and distinguishable (Laborer in denim, GI with a rifle, Bazooka Team with a tube longer than a man, Engineer with a wrench, Medic with a red cross, Captain with binoculars; Jeep, Sherman, Hellcat (open turret), Pershing, Priest; the white domed Capitol, houses, red barn, Quonset hut, garage hall, glass laboratory, columned Exchange, crane at the Trade Station, radar dish, pillbox, press office).

Western mechanics:

- [ ] **Stock Exchange** makes about 36 Dollars a minute with nobody working, **Trade Station** about 12 and workers return to it as a drop-off. **Farm**: three Laborers fit (about 24 grain alone, 240 with three).
- [ ] **Medic**: right click a wounded infantryman: he heals for free until full. **Engineer**: right click a damaged building or Sherman: repaired for a share of the price; right click an enemy building below half health: captured (the panel shows the capture percentage). **Captain**: panel shows the aura line; friends nearby walk visibly faster.
- [ ] **Bunker** shoots enemy infantry in range (tracer), harmless to tanks; its panel shows the gun line.
- [ ] **Free Enterprise** speeds Laborers up (more income), **Shaped Charges** raises Bazooka damage.

Computer opponent (single player, Western bot):

- [ ] The bot builds Farm, Barracks, then Motor Pool (one of each), Stock Exchange, Research Laboratory, Trade Station. It does not spend all its Dollars on riflemen before the Stock Exchange stands. Its army contains riflemen, bazookas, Medics, Engineers, Shermans, and later Hellcats, Pershings and Priests. Console: `Zvezda bot command rejected` stays rare.
- [ ] East against West: both bots play on the same map; neither builds the other bloc's content.

AI commander (needs the gateway running; play as WEST):

- [ ] "Enemy tanks are attacking. Which units should I train?" names Bazooka Teams or Hellcats and the directive is accepted. "What does the Medic do?" quotes 6 hp/s healing (no live tools). "Which technology unlocks the Pershing?" answers Advanced Armor (after Armored Doctrine). "Is my Dollar income enough?" mentions the Stock Exchange.
- [ ] The commander of an Eastern player never proposes a Western building (and vice versa): such a plan is sent back with "Not available to your bloc".
