"""Design-time helper for docs/design/rosters.md (phase 8a). NOT game data: nothing in the game reads this file.

It holds the proposed rosters of both blocs, derives the numbers the design document quotes (price value, damage per
second, strengths/weaknesses from the counter matrix, power per price and per population) and prints the markdown tables.

    python tools/design/roster_balance.py            # print the tables
    python tools/design/roster_balance.py --check    # exit 1 when a design rule below is broken

Phase 8b/8c turn the approved tables into JSON. If the design changes, change it here first and regenerate the document.
"""
import math
import sys

RES = ["steel", "coal", "oil", "grain", "rare_metals", "currency"]
SHORT = {"steel": "S", "coal": "C", "oil": "O", "grain": "G", "rare_metals": "R", "currency": "M"}
# What one unit of each resource is worth, from how fast a ten-minute economy produces it (docs/design/economy.md):
# steel/coal/grain flow at 300-430 a minute, oil at ~130, rare metals at ~36. Currency flows at only ~21 a minute for the East, but the West
# earns three times that from its Stock Exchange and Trade Station, so it is priced at 3 for both (a fair middle).
VALUE = {"steel": 1.0, "coal": 1.0, "grain": 1.0, "oil": 2.5, "rare_metals": 9.0, "currency": 3.0}

CLASSES = ["infantry", "at_infantry", "light_vehicle", "medium_tank", "heavy_tank", "artillery", "building"]
# damage multiplier of a weapon type against an armour class
MATRIX = {
    #               inf  at_inf lveh  mtank htank art   bld
    "rifle":       [1.0, 1.6,   0.6,  0.2,  0.1,  1.3,  0.3],
    "at_weapon":   [0.5, 0.5,   2.0,  2.5,  1.6,  1.0,  0.5],
    "mg":          [1.2, 1.0,   0.5,  0.1,  0.05, 0.8,  0.2],
    "tank_gun":    [1.6, 1.4,   1.3,  1.0,  0.7,  1.3,  0.8],
    "td_gun":      [0.6, 0.6,   1.6,  2.0,  1.8,  1.0,  0.6],
    "heavy_gun":   [1.5, 1.4,   1.4,  1.3,  1.2,  1.4,  1.4],
    "artillery":   [1.5, 1.5,   0.8,  0.5,  0.35, 1.0,  3.0],
    "demolition":  [0.4, 0.4,   1.0,  1.0,  0.8,  1.0,  4.0],
    "none":        [1.0, 1.0, 1.0, 1.0, 1.0, 1.0, 1.0],      # unarmed (the trade caravans): no bonus against anything
}

def U(id, name, bloc, cost, hp, dmg, cd, rng, spd, pop, role, cls, weapon, at, tech, train, ability="", sight=8):
    return dict(id=id, name=name, bloc=bloc, cost=cost, hp=hp, dmg=dmg, cd=cd, rng=rng, spd=spd, pop=pop, role=role, cls=cls,
                weapon=weapon, at=at, tech=tech, train=train, ability=ability, sight=sight)

UNITS = [
    # ---------------------------------------------------------------- East: cheap, many, heavy armour and artillery
    U("trudovik", "Trudovik", "east", dict(grain=40), 40, 3, 1.0, 1.5, 3.5, 1, "worker", "infantry", "rifle", "assembly", "", 9),
    U("opolchenets", "Opolchenets (conscript)", "east", dict(steel=5, grain=25), 45, 5, 1.0, 4.0, 3.3, 1, "militia", "infantry", "rifle", "enlistment_office", "", 7),
    U("red_guard", "Red Guard", "east", dict(steel=20, coal=25, grain=25), 70, 8, 1.0, 5.0, 3.2, 1, "line_infantry", "infantry", "rifle", "enlistment_office", "", 12),
    U("bronebojshchik", "Bronebóyshchik", "east", dict(steel=30, coal=20, grain=25), 55, 9, 1.6, 6.0, 3.0, 1, "anti_armor", "at_infantry", "at_weapon", "enlistment_office", "", 14),
    U("sapper", "Sapper", "east", dict(steel=30, coal=20, grain=30), 60, 6, 1.2, 1.5, 3.2, 1, "engineer", "infantry", "demolition", "enlistment_office", "", 14, "repair (buildings only) 6 hp/s"),
    U("commissar", "Commissar", "east", dict(steel=25, coal=20, grain=30, currency=15), 60, 6, 1.2, 4.0, 3.2, 1, "support", "infantry", "rifle", "party_committee", "", 16, "aura: +15% damage to infantry within 7"),
    U("scout_moto", "Scout Motorcycle", "east", dict(steel=35, oil=25), 45, 4, 1.0, 4.0, 7.0, 1, "scout", "light_vehicle", "mg", "heavy_foundry", "", 8, sight=14),
    U("t34", "T-34", "east", dict(steel=100, oil=60, rare_metals=10), 230, 16, 1.4, 6.5, 5.0, 2, "armor", "medium_tank", "tank_gun", "heavy_foundry", "five_year_plan", 22, sight=9),
    U("su100", "SU-100", "east", dict(steel=110, oil=70, rare_metals=14), 190, 38, 3.0, 8.5, 4.0, 2, "tank_destroyer", "medium_tank", "td_gun", "heavy_foundry", "second_five_year_plan", 24, ability="fixed gun: slow to turn", sight=9),
    U("is2", "IS-2", "east", dict(steel=220, oil=130, rare_metals=35), 500, 55, 2.6, 7.0, 3.2, 4, "heavy_armor", "heavy_tank", "heavy_gun", "heavy_foundry", "second_five_year_plan", 34, sight=9),
    U("supply_truck", "Supply Truck", "east", dict(steel=40, oil=30), 90, 0, 1.0, 0.0, 5.0, 1, "trader", "light_vehicle", "none", "railway_depot", "", 14, "trade caravan: carries 80 units to a trade colony"),
    U("katyusha", "Katyusha", "east", dict(steel=100, oil=110, rare_metals=20), 80, 30, 4.0, 11.0, 2.6, 2, "siege", "artillery", "artillery", "heavy_foundry", "five_year_plan", 28),
    # ---------------------------------------------------------------- West: few, expensive, repair, healing, trade
    U("laborer", "Laborer", "west", dict(grain=50), 45, 3, 1.0, 1.5, 3.7, 1, "worker", "infantry", "rifle", "capitol", "", 10),
    U("gi_rifleman", "GI Rifleman", "west", dict(steel=25, coal=20, grain=30, currency=10), 80, 9, 1.0, 5.5, 3.4, 1, "line_infantry", "infantry", "rifle", "barracks", "", 13),
    U("bazooka_team", "Bazooka Team", "west", dict(steel=40, coal=15, grain=30, currency=10), 60, 11, 1.6, 6.5, 3.2, 1, "anti_armor", "at_infantry", "at_weapon", "barracks", "", 15),
    U("engineer", "Engineer", "west", dict(steel=30, coal=20, grain=30, currency=15), 60, 4, 1.2, 4.0, 3.4, 1, "engineer", "infantry", "rifle", "barracks", "", 16, "repair (buildings + vehicles) 10 hp/s; capture 4 pts/s"),
    U("medic", "Medic", "west", dict(steel=10, grain=40, currency=20), 50, 2, 1.5, 3.0, 3.5, 1, "healer", "infantry", "rifle", "barracks", "", 14, "heal (infantry) 6 hp/s"),
    U("captain", "Captain", "west", dict(steel=30, coal=20, grain=30, currency=25), 70, 7, 1.2, 5.0, 3.4, 1, "support", "infantry", "rifle", "barracks", "field_command", 18, "aura: +10% speed to all friends within 8"),
    U("jeep", "Jeep", "west", dict(steel=40, oil=25, currency=10), 55, 5, 1.0, 4.5, 8.0, 1, "scout", "light_vehicle", "mg", "motor_pool", "", 8, sight=14),
    U("sherman", "M4 Sherman", "west", dict(steel=120, oil=80, rare_metals=12, currency=15), 215, 17, 1.3, 6.5, 5.2, 2, "armor", "medium_tank", "tank_gun", "motor_pool", "armored_doctrine", 22, sight=9),
    U("hellcat", "M18 Hellcat", "west", dict(steel=100, oil=70, rare_metals=14, currency=20), 150, 38, 2.6, 8.0, 7.0, 2, "tank_destroyer", "light_vehicle", "td_gun", "motor_pool", "advanced_armor", 22, sight=9),
    U("pershing", "M26 Pershing", "west", dict(steel=230, oil=140, rare_metals=38, currency=40), 470, 52, 2.4, 7.0, 3.5, 4, "heavy_armor", "heavy_tank", "heavy_gun", "motor_pool", "advanced_armor", 34, sight=9),
    U("trade_convoy", "Trade Convoy", "west", dict(steel=50, oil=30, currency=20), 110, 0, 1.0, 0.0, 5.4, 1, "trader", "light_vehicle", "none", "trade_station", "", 16, "trade caravan: carries 100 units to a trade colony"),
    U("priest", "M7 Priest", "west", dict(steel=100, oil=100, rare_metals=22, currency=25), 90, 32, 4.0, 11.5, 2.8, 2, "siege", "artillery", "artillery", "motor_pool", "armored_doctrine", 28),
]

def B(id, name, bloc, cost, hp, bt, size, pop, role, trains="", researches="", requires="", extra=""):
    return dict(id=id, name=name, bloc=bloc, cost=cost, hp=hp, bt=bt, size=size, pop=pop, role=role, trains=trains, researches=researches, requires=requires, extra=extra)

BUILDINGS = [
    B("assembly", "Assembly (Meclis)", "east", dict(steel=400, coal=200), 1500, 60, 5, 10, "headquarters", "trudovik", extra="start building; drop-off"),
    B("kommunalka", "Kommunalka", "east", dict(steel=50), 400, 12, 3, 10, "housing", extra="+10 population (cheap)"),
    B("kolkhoz", "Kolkhoz (collective farm)", "east", dict(steel=60, coal=30), 350, 14, 3, 0, "farm", extra="grain: 24/min + 48/min per worker, up to 5 workers"),
    B("enlistment_office", "Enlistment Office", "east", dict(steel=90, coal=30), 600, 20, 4, 0, "infantry production", "opolchenets, red_guard, bronebojshchik, sapper", requires="assembly"),
    B("heavy_foundry", "Heavy Factory", "east", dict(steel=150, coal=50), 800, 25, 4, 0, "vehicle production (all vehicles)", "scout_moto, t34, su100, is2, katyusha", requires="assembly"),
    B("design_bureau", "Design Bureau", "east", dict(steel=120, coal=80), 600, 25, 4, 0, "technology", researches="five_year_plan, second_five_year_plan, stakhanovite_movement, sloped_armor, ap_rounds", requires="heavy_foundry"),
    B("railway_depot", "Railway Depot", "east", dict(steel=60, coal=20), 450, 15, 3, 0, "drop-off (cheap)", trains="supply_truck", extra="drop-off; the cheap way to reach far veins"),
    B("party_committee", "Party Committee", "east", dict(steel=120, coal=70, grain=40), 500, 22, 3, 0, "treasury + political", "commissar", extra="currency 24/min with nobody working", requires="heavy_foundry"),
    B("radio_tower", "Radio Tower", "east", dict(steel=50, coal=30), 300, 14, 2, 0, "vision", extra="sight 18", requires="assembly"),
    B("gun_emplacement", "Fortified Gun Emplacement", "east", dict(steel=90, coal=40), 700, 18, 3, 0, "defence", extra="attacks: 14 dmg every 1.4 s, range 8.5, tank-gun weapon", requires="enlistment_office"),
    B("capitol", "Capitol (City Hall)", "west", dict(steel=400, coal=200), 1500, 60, 5, 10, "headquarters", "laborer", extra="start building; drop-off"),
    B("suburban_housing", "Suburban Housing", "west", dict(steel=70, coal=20), 450, 14, 3, 8, "housing", extra="+8 population"),
    B("farm", "Farm", "west", dict(steel=60, coal=30), 350, 14, 3, 0, "farm", extra="grain: 24/min + 72/min per worker, up to 3 workers"),
    B("barracks", "Barracks", "west", dict(steel=100, coal=40), 600, 20, 4, 0, "infantry production", "gi_rifleman, bazooka_team, engineer, medic, captain", requires="capitol"),
    B("motor_pool", "Motor Pool", "west", dict(steel=150, coal=60), 800, 25, 4, 0, "vehicle production (all vehicles)", "jeep, sherman, hellcat, pershing, priest", requires="capitol"),
    B("research_lab", "Research Laboratory", "west", dict(steel=120, coal=80, currency=30), 600, 25, 4, 0, "technology", researches="armored_doctrine, advanced_armor, field_command, free_enterprise, shaped_charges", requires="motor_pool"),
    B("stock_exchange", "Stock Exchange", "west", dict(steel=150, coal=80, currency=50), 500, 25, 3, 0, "trade income", extra="currency 36/min with nobody working", requires="motor_pool"),
    B("trade_station", "Trade Station", "west", dict(steel=90, coal=40), 450, 17, 3, 0, "drop-off + trade", trains="trade_convoy", extra="drop-off; currency 12/min with nobody working", requires="capitol"),
    B("radar_station", "Radar Station", "west", dict(steel=60, coal=30, currency=20), 300, 15, 2, 0, "vision", extra="sight 20", requires="capitol"),
    B("bunker", "Bunker", "west", dict(steel=80, coal=40), 700, 18, 3, 0, "defence", extra="attacks: 10 dmg every 1.0 s, range 7, machine-gun weapon (strong against infantry, harmless to tanks)", requires="barracks"),
    B("press_office", "Press Office (Congress)", "west", dict(steel=100, coal=60, currency=40), 500, 22, 3, 0, "political centre", extra="doctrine techs (open question 4)", requires="research_lab"),
]

# Technologies (docs/design/rosters.md section 2): id -> (bloc, researched at, needs, cost, effect type, effect target, value)
TECHS = {
    "five_year_plan": ("east", "design_bureau", "", dict(steel=200, coal=150, oil=100, currency=50), "unlock_units", "t34,katyusha", 0),
    "second_five_year_plan": ("east", "design_bureau", "five_year_plan", dict(steel=250, oil=150, rare_metals=30, currency=80), "unlock_units", "su100,is2", 0),
    "stakhanovite_movement": ("east", "design_bureau", "", dict(coal=100, grain=80), "gather_rate", "trudovik", 0.25),
    "sloped_armor": ("east", "design_bureau", "five_year_plan", dict(steel=150, oil=100, rare_metals=30), "hp_bonus", "medium_tank,heavy_tank", 0.2),
    "ap_rounds": ("east", "design_bureau", "", dict(steel=100, coal=100, rare_metals=20), "damage_bonus", "bronebojshchik", 0.25),
    "armored_doctrine": ("west", "research_lab", "", dict(steel=200, coal=150, oil=100, currency=80), "unlock_units", "sherman,priest", 0),
    "advanced_armor": ("west", "research_lab", "armored_doctrine", dict(steel=250, oil=150, rare_metals=30, currency=100), "unlock_units", "hellcat,pershing", 0),
    "field_command": ("west", "research_lab", "", dict(steel=100, coal=60, currency=60), "unlock_units", "captain", 0),
    "free_enterprise": ("west", "research_lab", "", dict(coal=80, grain=60, currency=60), "gather_rate", "laborer", 0.20),
    "shaped_charges": ("west", "research_lab", "", dict(steel=100, coal=100, rare_metals=20, currency=40), "damage_bonus", "bazooka_team", 0.25),
}

# Buildings that shoot (phase 8b): damage, cooldown, range and weapon type (a row of MATRIX)
STATIC_ATTACK = {"gun_emplacement": dict(dmg=14, cd=1.4, rng=8.5, weapon="tank_gun"), "bunker": dict(dmg=10, cd=1.0, rng=7.0, weapon="mg")}

def value(cost): return sum(VALUE[r] * a for r, a in cost.items())
def cost_str(cost): return " ".join(f"{SHORT[r]}{cost[r]}" if r in cost else "" for r in RES).split() and " ".join(f"{SHORT[r]}{cost[r]}" for r in RES if r in cost)
def dps(u): return u["dmg"] / u["cd"]
def mult(u, cls): return MATRIX[u["weapon"]][CLASSES.index(cls)]
def strong(u):
    if u["role"] in ("worker", "healer"): return "-"
    return ", ".join(c for c in CLASSES if mult(u, c) >= 1.3) or "-"
def weak(u):
    out = []
    for c in CLASSES:
        if c == "building": continue
        threats = [w for w in MATRIX if w != "none" and MATRIX[w][CLASSES.index(u["cls"])] >= 1.6]
        out = threats
    return ", ".join(out) or "-"
def power(u): return math.sqrt(u["hp"] * dps(u) * (1 + u["rng"] / 20.0))        # hp x damage rate, a little extra for reach

def row(u):
    return (f"| {u['name']} | `{u['id']}` | {cost_str(u['cost'])} | {value(u['cost']):.0f} | {u['hp']} | {u['dmg']} | {dps(u):.1f} | {u['rng']} | {u['spd']} | {u['pop']} | {u['role']} | {u['cls']} | {u['weapon']} | "
            f"{strong(u)} | {weak(u)} | `{u['at']}` | {u['train']} | {'`' + u['tech'] + '`' if u['tech'] else '-'} | {u['ability'] or '-'} |")

def tables():
    out = []
    for bloc, title in (("east", "East"), ("west", "West")):
        out.append(f"\n#### {title}: units\n")
        out.append("| Unit | id | Cost | Worth | HP | Dmg | DPS | Range | Speed | Pop | Role | Armour | Weapon | Strong vs | Weak to | Trained at | Train s | Needs tech | Ability |")
        out.append("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|")
        for u in UNITS:
            if u["bloc"] == bloc: out.append(row(u))
        out.append(f"\n#### {title}: buildings\n")
        out.append("| Building | id | Cost | Worth | HP | Build s | Size | Pop | Role | Trains / researches | Needs building | Notes |")
        out.append("|---|---|---|---|---|---|---|---|---|---|---|---|")
        for b in BUILDINGS:
            if b["bloc"] == bloc:
                tr = b["trains"] or b["researches"] or "-"
                out.append(f"| {b['name']} | `{b['id']}` | {cost_str(b['cost'])} | {value(b['cost']):.0f} | {b['hp']} | {b['bt']} | {b['size']} | {b['pop'] or '-'} | {b['role']} | {tr} | {b['requires'] or '-'} | {b['extra'] or '-'} |")
    return "\n".join(out)

def matrix_table():
    out = ["| Weapon \\ target | " + " | ".join(CLASSES) + " |", "|---|" + "---|" * len(CLASSES)]
    for w, vals in MATRIX.items():
        if w == "none": continue
        out.append(f"| `{w}` | " + " | ".join(f"{v:g}" for v in vals) + " |")
    return "\n".join(out)

def mirror_table():
    by = {u["id"]: u for u in UNITS}
    out = ["| East | West | Worth E / W | Pop E / W | HP x DPS E / W | East wins at equal worth by | East wins at equal population by |", "|---|---|---|---|---|---|---|"]
    for e, w in MIRRORS:
        x, y = by[e], by[w]
        out.append(f"| {x['name']} | {y['name']} | {value(x['cost']):.0f} / {value(y['cost']):.0f} | {x['pop']} / {y['pop']} | {x['hp']*dps(x):.0f} / {y['hp']*dps(y):.0f} | x{lanchester(x, y, 'value'):.2f} | x{lanchester(x, y, 'pop'):.2f} |")
    return "\n".join(out)

def dps_vs(a, b):
    return dps(a) * mult(a, b["cls"])

def lanchester(a, b, basis="value"):
    """Who wins when both sides field the same amount of `basis` (price worth, or population)? > 1: a wins by that factor in 'strength'.
    Square law: strength = n^2 x damage rate against the other x hit points."""
    na = (1.0 / (value(a["cost"]) if basis == "value" else a["pop"]))
    nb = (1.0 / (value(b["cost"]) if basis == "value" else b["pop"]))
    sa = na * na * dps_vs(a, b) * a["hp"]
    sb = nb * nb * dps_vs(b, a) * b["hp"]
    return float("inf") if sb == 0 else sa / sb

FIGHTERS = ["red_guard", "bronebojshchik", "t34", "su100", "is2", "katyusha", "gi_rifleman", "bazooka_team", "sherman", "hellcat", "pershing", "priest"]

def duel_table(basis="value"):
    by = {u["id"]: u for u in UNITS}
    out = [f"Square-law strength of the row's army against the column's army when both field the same {'price worth' if basis == 'value' else 'population'} (above 1.0 the row wins):\n",
           "| row vs column | " + " | ".join(FIGHTERS) + " |", "|---|" + "---|" * len(FIGHTERS)]
    for a in FIGHTERS:
        out.append(f"| `{a}` | " + " | ".join("-" if a == b else f"{min(lanchester(by[a], by[b], basis), 99):.1f}" for b in FIGHTERS) + " |")
    return "\n".join(out)

COUNTERS = [("bronebojshchik", "t34"), ("bazooka_team", "sherman"), ("su100", "t34"), ("hellcat", "sherman"), ("bronebojshchik", "is2"), ("bazooka_team", "pershing"),
            ("red_guard", "bronebojshchik"), ("gi_rifleman", "bazooka_team"), ("t34", "red_guard"), ("sherman", "gi_rifleman"), ("su100", "is2"), ("hellcat", "pershing")]
MIRRORS = [("red_guard", "gi_rifleman"), ("bronebojshchik", "bazooka_team"), ("t34", "sherman"), ("su100", "hellcat"), ("is2", "pershing"), ("katyusha", "priest")]

def check():
    problems = []
    by = {u["id"]: u for u in UNITS}
    for x in UNITS + BUILDINGS:
        if len(x["cost"]) > 4: problems.append(f"{x['id']}: more than four resources")
    for bloc in ("east", "west"):
        if sum(u["bloc"] == bloc for u in UNITS) < 10: problems.append(f"{bloc}: fewer than 10 units")
        if sum(b["bloc"] == bloc for b in BUILDINGS) < 10: problems.append(f"{bloc}: fewer than 10 buildings")
    for a, b in COUNTERS:
        r = lanchester(by[a], by[b])
        if r < 1.25: problems.append(f"counter {a} vs {b} (equal worth): only {r:.2f}")
    for e, w in MIRRORS:
        rv, rp = lanchester(by[e], by[w], "value"), lanchester(by[e], by[w], "pop")
        if not 1.0 <= rv <= 2.2: problems.append(f"mirror {e} vs {w} at equal worth: {rv:.2f} (East should be ahead, but not by more than 2.2x)")
        if not 0.45 <= rp <= 1.05: problems.append(f"mirror {e} vs {w} at equal population: {rp:.2f} (West should be ahead or level)")
    return problems

if __name__ == "__main__":
    if "--check" in sys.argv:
        p = check()
        print("\n".join(p) if p else "roster design rules hold")
        sys.exit(1 if p else 0)
    print(tables()); print(); print(matrix_table()); print(); print(mirror_table()); print(); print(duel_table("value")); print(); print(duel_table("pop")); print(); print(check())
