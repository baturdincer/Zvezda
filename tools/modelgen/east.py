"""Eastern Bloc models of phase 8b: brutalist concrete, olive green, red (team) accents. Same conventions as the other files:
Unity axes, facing/entrance +z, origin on the ground at the centre, alpha-255 parts are team-tinted.

Silhouettes are meant to be told apart from the RTS camera: the Opolchenets has no helmet and a bayonet; the Bronebóyshchik carries a
rifle longer than himself; the Sapper wears a steel bib and carries a satchel charge; the Commissar is tall in a long coat and a peaked
cap. The SU-100 has no turret, the IS-2 a huge round one. Buildings: a bunker-like Enlistment Office, a barn with a silo, a track with a
wagon, a tiered Party Committee with a red banner, a lattice mast and a sandbagged gun position."""
import math

from meshkit import Mesh, R, S, T
from palette import *
from infantry import body
from buildings import windows, flag

REDDISH = (0.55, 0.12, 0.10)
GLASS_BLUE = (0.28, 0.44, 0.60)


# ------------------------------------------------------------------------------------------- infantry
def opolchenets():
    m = Mesh(seed=41)
    gx = 0.2
    body(m, PLASTER, OVERALL, hand_l=(-0.05, 0.90, 0.30), hand_r=(gx, 0.80, 0.02), sleeve=WOOD_DARK)        # civilian coat and trousers
    m.cyl(T(0, 1.17, -0.01), 0.115, 0.05, WHITE, team=True, seg=10, jitter=0)                                # flat cap = team
    m.box(T(0, 1.17, 0.11), (0.16, 0.018, 0.09), TEAM_DARK, team=True, jitter=0)
    m.box(T(0, 0.58, -0.15), (0.22, 0.22, 0.10), LEATHER)                                                    # canvas bag
    m.box(T(0, 0.86, 0.098), (0.33, 0.06, 0.02), WHITE, team=True, jitter=0)                                  # red armband band on the chest
    m.beam((gx, 0.76, -0.30), (gx, 0.84, 0.35), 0.022, WOOD)                                                 # old Mosin rifle
    m.beam((gx, 0.84, 0.35), (gx, 0.86, 1.05), 0.014, GUNMETAL)
    m.beam((gx, 0.86, 1.05), (gx, 0.86, 1.30), 0.007, STEEL)                                                 # fixed bayonet
    m.weather(0.12, 0.5)
    return m


def bronebojshchik():
    m = Mesh(seed=42)
    body(m, KHAKI, KHAKI, hand_l=(-0.18, 1.00, 0.32), hand_r=(-0.20, 0.82, -0.05))
    m.sphere(T(0, 1.15, 0.0), 0.125, WHITE, team=True, seg=10, rings=6, squash=0.82, jitter=0)               # steel helmet = team
    for s in (-1, 1):
        m.box(T(s * 0.18, 0.975, 0), (0.12, 0.022, 0.14), WHITE, team=True, jitter=0)
    m.box(T(0.0, 0.60, -0.16), (0.24, 0.30, 0.12), OLIVE_DARK)                                               # knapsack
    m.box(T(0.17, 0.30, 0.08), (0.12, 0.16, 0.20), OLIVE)                                                    # ammunition box for the 14.5 mm rounds
    # PTRS-41: carried at the shoulder, taller than the soldier, with a muzzle brake and a long box magazine
    m.beam((-0.20, 0.80, -0.35), (-0.19, 1.05, 0.30), 0.028, WOOD)
    m.beam((-0.19, 1.05, 0.30), (-0.16, 1.45, 1.55), 0.015, GUNMETAL)
    m.box(T(-0.16, 1.40, 1.60), (0.07, 0.06, 0.12), DARK_STEEL)
    m.box(T(-0.19, 0.96, 0.12), (0.06, 0.07, 0.30), DARK_STEEL)
    for s in (-1, 1):
        m.beam((-0.17, 1.28, 0.90), (-0.17 + s * 0.08, 1.12, 1.12), 0.008, DARK_STEEL)                       # bipod
    m.weather(0.12, 0.4)
    return m


def sapper():
    m = Mesh(seed=43)
    body(m, OLIVE, OLIVE_DARK, hand_l=(-0.28, 0.55, 0.12), hand_r=(0.26, 0.72, 0.20))
    m.box(T(0, 0.70, 0.105), (0.26, 0.26, 0.03), DARK_STEEL)                                                 # SN-42 steel breastplate
    m.box(T(0, 0.55, 0.115), (0.22, 0.14, 0.03), STEEL)
    m.sphere(T(0, 1.15, 0.0), 0.128, DARK_STEEL, seg=10, rings=6, squash=0.82)
    m.cyl(T(0, 1.115, 0.0), 0.138, 0.02, WHITE, team=True, seg=10, jitter=0)                                 # helmet rim = team
    m.box(T(0, 0.86, -0.13), (0.34, 0.07, 0.10), WHITE, team=True, jitter=0)                                  # team strap across the back
    m.box(T(0.0, 0.50, -0.19), (0.34, 0.32, 0.16), WOOD)                                                      # satchel charge
    m.box(T(0.0, 0.62, -0.28), (0.36, 0.05, 0.05), REDDISH)
    m.beam((-0.25, 0.46, 0.20), (-0.25, 0.64, 0.95), 0.016, WOOD)                                             # shovel
    m.box(T(-0.25, 0.60, 1.00), (0.15, 0.03, 0.20), STEEL)
    m.weather(0.14, 0.45)
    return m


def commissar():
    m = Mesh(seed=44)
    coat = (0.20, 0.22, 0.27)
    body(m, coat, coat, hand_l=(-0.25, 0.52, 0.04), hand_r=(0.20, 1.05, 0.45), skirt=coat)                   # right arm raised, pointing the way
    m.box(T(0, 0.12, 0.0), (0.40, 0.26, 0.26), coat, top=(0.9, 0.9))                                         # long coat to the boots
    for s in (-1, 1):
        m.box(T(s * 0.18, 0.975, 0), (0.13, 0.022, 0.15), WHITE, team=True, jitter=0)
    m.box(T(0, 0.82, 0.098), (0.31, 0.07, 0.012), WHITE, team=True, jitter=0)                                # sash = team
    m.cyl(T(0, 1.18, 0.0), 0.14, 0.07, WHITE, team=True, seg=10, jitter=0)                                  # peaked cap crown = team
    m.box(T(0, 1.17, 0.14), (0.20, 0.02, 0.12), LEATHER, jitter=0)                                           # cap peak
    m.box(T(0.0, 0.60, 0.10), (0.04, 0.04, 0.03), GOLD, jitter=0)
    m.beam((0.20, 1.05, 0.45), (0.22, 1.08, 0.72), 0.018, GUNMETAL)                                          # pistol
    m.star(T(0, 1.26, 0.13), 0.04, 0.017, 0.015, GOLD)                                                       # cap badge
    m.weather(0.1, 0.3)
    return m


# ------------------------------------------------------------------------------------------- vehicles
def tracks(m, length=2.5, track_y=0.44, wheels=5, half=0.72):
    """Running gear shared by the tracked East vehicles."""
    z0 = -length / 2 + 0.2
    gap = (length - 0.7) / (wheels - 1)
    for s in (-1, 1):
        profile = [(-length / 2, 0.24), (-length / 2 + 0.2, 0.02), (length / 2 - 0.2, 0.02), (length / 2, 0.26), (length / 2 - 0.08, track_y), (-length / 2 + 0.07, track_y)]
        m.loft([(s * (half - 0.28), y, z) for z, y in profile], [(s * half, y, z) for z, y in profile], RUBBER, jitter=0.15)
        for i in range(wheels):
            m.cyl(T(s * half - (0.03 if s > 0 else 0), 0.23, z0 + 0.15 + i * gap) @ R(0, 0, -90), 0.2, 0.03, OLIVE_DARK, seg=12)
        m.box(T(s * (half - 0.12), track_y, 0.0), (0.34, 0.03, length), OLIVE)                                  # fender


def su100():
    m = Mesh(seed=45)
    tracks(m, length=2.6)
    m.box(T(0, 0.18, 0), (0.95, 0.28, 2.4), OLIVE_DARK)
    m.box(T(0, 0.44, -0.1), (1.42, 0.26, 2.5), OLIVE, top=(0.8, 0.9), top_offset=(0, -0.15))                 # hull
    m.box(T(0, 0.70, 0.12), (1.30, 0.62, 1.50), OLIVE, top=(0.78, 0.68), top_offset=(0, -0.05))             # fixed casemate: no turret
    m.box(T(0, 1.32, 0.10), (1.00, 0.03, 0.95), WHITE, team=True, jitter=0)                                  # roof = team
    m.cyl(T(0.30, 1.34, -0.05), 0.12, 0.10, OLIVE_DARK, seg=8)                                              # commander cupola
    m.box(T(0, 0.92, 0.88), (0.34, 0.26, 0.22), OLIVE_DARK, top=(0.8, 0.8))                                  # gun mantlet in the front plate
    m.cyl(T(0, 0.98, 0.95) @ R(90, 0, 0), 0.058, 2.0, GUNMETAL, seg=10)                                      # 100 mm gun, fixed forward
    m.cyl(T(0, 0.98, 2.95) @ R(90, 0, 0), 0.075, 0.12, GUNMETAL, seg=10)
    for s in (-1, 1):
        m.cyl(T(s * 0.28, 0.62, -1.28) @ R(70, 0, 0), 0.045, 0.2, RUST, seg=8)
        m.box(T(s * 0.70, 0.78, 0.15), (0.03, 0.30, 0.8), OLIVE_DARK)                                       # side armour skirts
    m.weather(0.42, 0.45)
    return m


def is2():
    m = Mesh(seed=46)
    tracks(m, length=2.9, track_y=0.52, wheels=6, half=0.86)
    m.box(T(0, 0.20, 0), (1.15, 0.30, 2.7), OLIVE_DARK)
    m.box(T(0, 0.50, -0.05), (1.62, 0.34, 2.8), OLIVE, top=(0.78, 0.55), top_offset=(0, 0.42))              # pike-nose hull
    m.box(T(0, 0.84, -0.80), (1.0, 0.03, 0.7), GUNMETAL)                                                     # engine deck
    m.box(T(0, 0.87, -0.80), (1.06, 0.012, 0.18), WHITE, team=True, jitter=0)
    m.cyl(T(0, 0.84, 0.15) @ S(1.0, 1.0, 1.15), 0.60, 0.42, OLIVE, seg=10, r_top=0.46, smooth=False)       # big round cast turret
    m.cyl(T(0, 1.26, 0.15) @ S(1.0, 1.0, 1.15), 0.44, 0.02, WHITE, team=True, seg=10, smooth=False, jitter=0)
    m.cyl(T(0.22, 1.28, -0.05), 0.12, 0.10, OLIVE_DARK, seg=8)
    m.cyl(T(-0.25, 1.28, 0.30), 0.07, 0.06, DARK_STEEL, seg=8)
    m.box(T(0, 1.00, 0.74), (0.46, 0.34, 0.26), OLIVE_DARK, top=(0.85, 0.85))                                # mantlet
    m.cyl(T(0, 1.08, 0.82) @ R(90, 0, 0), 0.075, 1.75, GUNMETAL, seg=10)                                     # 122 mm gun
    m.box(T(0, 1.08, 2.62), (0.20, 0.17, 0.30), GUNMETAL)                                                    # double-baffle muzzle brake
    m.cyl(T(0.0, 1.14, -0.55) @ R(90, 0, 0), 0.05, 0.4, DARK_STEEL, seg=8)                                   # DShK on the cupola mount
    for s in (-1, 1):
        m.cyl(T(s * 0.60, 0.88, -1.25), 0.1, 0.34, OLIVE_DARK, seg=8)                                        # fuel tanks on the deck
        m.star(T(s * 0.605, 1.00, 0.15) @ R(0, 90, 0), 0.12, 0.05, 0.02, WHITE, team=True)
    m.weather(0.5, 0.45)
    return m


# ------------------------------------------------------------------------------------------- buildings
def enlistment_office():
    """Low brutalist block: a fortified recruiting post with a banner, a drill yard fence and sandbags."""
    m = Mesh(seed=47)
    m.box(T(0, 0, 0), (3.9, 0.12, 3.9), CONCRETE_DARK)
    m.box(T(0, 0.12, -0.4), (3.3, 1.15, 2.4), CONCRETE)
    m.box(T(0, 1.27, -0.4), (3.5, 0.14, 2.6), CONCRETE_DARK)                                                  # slab roof
    m.box(T(0, 1.41, -0.4), (3.5, 0.10, 2.6), WHITE, team=True, jitter=0)                                     # team parapet band
    windows(m, 0, 0.55, 0.81, 4, 1, 0.38, 0.22, 0.28, 0.1, "z", lit=(1,), frame=CONCRETE_DARK)               # slit windows
    m.box(T(0, 0.12, 0.84), (0.80, 0.80, 0.05), DARK_STEEL)                                                   # steel door
    m.box(T(0, 0.92, 0.86), (1.1, 0.16, 0.06), CONCRETE_DARK)
    m.star(T(0, 1.05, 0.9), 0.17, 0.07, 0.04, GOLD)
    for s in (-1, 1):
        m.box(T(s * 1.55, 0.12, 1.15), (0.9, 0.40, 0.30), OLIVE_DARK, jitter=0.1)                             # sandbag wall
        m.box(T(s * 1.55, 0.52, 1.15), (0.8, 0.22, 0.26), OLIVE, jitter=0.1)
        m.box(T(s * 0.95, 1.55, -0.2), (0.6, 0.9, 0.04), WHITE, team=True, jitter=0)                          # recruitment banners on the roof
    for i in range(7):                                                                                         # drill-yard fence
        m.box(T(-1.5 + i * 0.5, 0.12, 1.75), (0.05, 0.55, 0.05), STEEL)
    m.box(T(0, 0.55, 1.75), (3.1, 0.04, 0.04), STEEL)
    flag(m, 1.55, 0.12, -1.55, h=2.1)
    m.weather(0.35, 0.35)
    return m


def kolkhoz():
    """Collective farm: a long barn, a silo and haystacks beside strips of ripe grain."""
    m = Mesh(seed=48)
    m.box(T(0, 0, 0), (3.0, 0.05, 3.0), SOIL)
    for i in range(4):
        m.box(T(-1.15 + i * 0.7, 0.05, 1.05), (0.45, 0.14 + 0.02 * (i % 2), 0.95), WHEAT if i % 2 == 0 else WHEAT_DARK, jitter=0.1)
    m.box(T(-0.25, 0.05, -0.55), (1.9, 0.70, 1.1), WOOD)                                                       # barn
    m.box(T(-0.25, 0.75, -0.55), (2.0, 0.34, 1.2), ROOF_RUST, top=(0.15, 0.95))                                # gabled roof
    m.box(T(-0.25, 1.05, -0.55), (2.0, 0.06, 0.18), WHITE, team=True, jitter=0)                                # ridge = team
    m.box(T(-0.25, 0.05, 0.03), (0.7, 0.58, 0.04), WOOD_DARK)                                                  # barn door
    m.cyl(T(1.0, 0.05, -0.7), 0.34, 1.25, CONCRETE, seg=10)                                                    # silo
    m.cyl(T(1.0, 1.30, -0.7), 0.34, 0.2, WHITE, team=True, seg=10, r_top=0.05, jitter=0)
    for x, z, r in ((-1.2, 0.25, 0.28), (-0.95, -0.2, 0.22)):
        m.sphere(T(x, 0.05 + r * 0.85, z), r, WHEAT, seg=8, rings=4, squash=0.85)                                         # haystacks
    m.weather(0.3, 0.3)
    return m


def railway_depot():
    """Cheapest drop-off: a short length of track with a freight wagon and a loading shed."""
    m = Mesh(seed=49)
    m.box(T(0, 0, 0), (3.0, 0.05, 3.0), DIRT)
    for i in range(8):
        m.box(T(-1.3 + i * 0.37, 0.05, 0.9), (0.14, 0.06, 1.0), WOOD_DARK)                                     # sleepers along x
    for dz in (0.65, 1.15):
        m.box(T(0, 0.11, dz), (3.0, 0.05, 0.05), STEEL)                                                        # rails
    m.box(T(-0.25, 0.20, 0.9), (1.8, 0.62, 0.78), OLIVE)                                                       # wagon
    m.box(T(-0.25, 0.82, 0.9), (1.86, 0.06, 0.84), WHITE, team=True, jitter=0)
    for x in (-0.9, 0.4):
        for dz in (0.6, 1.2):
            m.cyl(T(x, 0.17, dz) @ R(0, 0, 90), 0.1, 0.03, DARK_STEEL, seg=8)
    m.box(T(-0.3, 0.05, -0.6), (2.2, 0.80, 0.9), CONCRETE)                                                     # loading shed
    m.box(T(-0.3, 0.85, -0.6), (2.4, 0.12, 1.1), ROOF)
    m.box(T(-0.3, 0.97, -0.6), (2.4, 0.05, 1.1), WHITE, team=True, jitter=0)
    for x in (-1.05, 0.45):
        m.box(T(x, 0.05, -0.12), (0.4, 0.55, 0.04), DARK_STEEL)
    for x, z in ((1.05, -0.7), (1.25, -0.5)):
        m.box(T(x, 0.05, z), (0.32, 0.28, 0.32), WOOD, jitter=0.08)                                            # crates
    m.weather(0.3, 0.3)
    return m


def party_committee():
    """Tiered building with a colonnaded front, a big red banner and a tall flag."""
    m = Mesh(seed=50)
    m.box(T(0, 0, 0), (3.0, 0.12, 3.0), CONCRETE_DARK)
    m.box(T(0, 0.12, -0.2), (2.5, 1.10, 2.2), PLASTER)
    m.box(T(0, 1.22, -0.2), (1.9, 0.80, 1.7), PLASTER)                                                         # second tier
    m.box(T(0, 2.02, -0.2), (2.0, 0.10, 1.8), CONCRETE)
    m.box(T(0, 1.22, -0.2), (1.95, 0.08, 1.75), WHITE, team=True, jitter=0)                                    # team frieze
    for i in range(5):
        m.box(T(-0.9 + i * 0.45, 0.12, 1.05), (0.16, 1.05, 0.16), CONCRETE)                                    # colonnade
    m.box(T(0, 1.17, 1.05), (2.2, 0.10, 0.4), CONCRETE_DARK)
    m.star(T(0, 1.72, 0.68), 0.20, 0.08, 0.04, GOLD)
    windows(m, 0, 1.38, 0.66, 4, 1, 0.26, 0.40, 0.22, 0.1, "z", lit=(1, 2), frame=CONCRETE)
    m.box(T(-1.05, 0.20, 1.18), (0.12, 2.2, 0.03), WHITE, team=True, jitter=0)                                 # long hanging banner = team
    m.cyl(T(1.2, 0.12, -1.05), 0.03, 3.0, STEEL, seg=5)
    m.box(T(1.62, 2.55, -1.05), (0.8, 0.46, 0.02), WHITE, team=True, jitter=0)                                 # tall flag
    m.weather(0.3, 0.3)
    return m


def radio_tower():
    """A lattice mast on a concrete base with a small hut and a dish."""
    m = Mesh(seed=51)
    m.box(T(0, 0, 0), (1.9, 0.12, 1.9), CONCRETE_DARK)
    m.box(T(0.5, 0.12, 0.5), (0.7, 0.55, 0.6), CONCRETE)
    m.box(T(0.5, 0.67, 0.5), (0.76, 0.06, 0.66), WHITE, team=True, jitter=0)
    h = 3.9
    legs = [(-0.32, -0.32), (0.32, -0.32), (0.32, 0.32), (-0.32, 0.32)]
    for (x, z) in legs:
        m.beam((x, 0.12, z), (x * 0.25, h, z * 0.25), 0.03, STEEL)
    for k in range(1, 6):                                                                                     # cross bracing, tapering up
        t0, t1 = (k - 1) / 5.0, k / 5.0
        for i in range(4):
            (xa, za), (xb, zb) = legs[i], legs[(i + 1) % 4]
            a = (xa * (1 - 0.75 * t0), 0.12 + (h - 0.12) * t0, za * (1 - 0.75 * t0))
            b = (xb * (1 - 0.75 * t1), 0.12 + (h - 0.12) * t1, zb * (1 - 0.75 * t1))
            m.beam(a, b, 0.012, DARK_STEEL)
        for j in range(4):
            c = 0.12 + (h - 0.12) * t1
            m.box(T(0, c, 0), (0.7 * (1 - 0.75 * t1) + 0.05, 0.04, 0.7 * (1 - 0.75 * t1) + 0.05), WHITE if k % 2 else REDDISH, team=bool(k % 2), jitter=0)
            break
    m.cyl(T(0, h, 0), 0.03, 0.55, STEEL, seg=5)
    m.sphere(T(0.0, h * 0.72, 0.22), 0.20, STEEL, seg=8, rings=4, squash=0.4)                                   # dish
    m.weather(0.3, 0.3)
    return m


def gun_emplacement():
    """A sandbagged concrete casemate with an embrasure and a gun barrel: static defence."""
    m = Mesh(seed=52)
    m.box(T(0, 0, 0), (3.0, 0.10, 3.0), DIRT)
    m.cyl(T(0, 0.10, 0), 1.35, 0.28, CONCRETE_DARK, seg=12, jitter=0.1)                                       # sandbag ring base
    m.cyl(T(0, 0.38, 0), 1.25, 0.20, OLIVE_DARK, seg=12, jitter=0.12)
    m.box(T(0, 0.10, -0.15), (1.7, 0.95, 1.5), CONCRETE, top=(0.9, 0.8), top_offset=(0, 0.05))                # casemate
    m.box(T(0, 1.05, -0.15), (1.8, 0.12, 1.6), CONCRETE_DARK)
    m.box(T(0, 1.17, -0.15), (1.8, 0.05, 1.6), WHITE, team=True, jitter=0)
    m.box(T(0, 0.45, 0.62), (0.80, 0.30, 0.08), GUNMETAL)                                                      # embrasure
    m.cyl(T(0, 0.60, 0.40) @ R(90, 0, 0), 0.07, 1.25, GUNMETAL, seg=10)                                       # 85 mm gun
    m.cyl(T(0, 0.60, 1.62) @ R(90, 0, 0), 0.09, 0.10, GUNMETAL, seg=10)
    for s in (-1, 1):
        m.box(T(s * 1.0, 0.10, 0.9), (0.6, 0.3, 0.35), OLIVE_DARK, jitter=0.1)
        m.box(T(s * 1.0, 0.40, 0.9), (0.5, 0.2, 0.30), OLIVE, jitter=0.1)
    m.weather(0.3, 0.35)
    return m


# ------------------------------------------------------------------------------------------- phase 10: trade
def supply_truck():
    """A Soviet flatbed lorry (ZIS-5 style) with a canvas-covered load and a red team stripe: the Eastern trade caravan."""
    m = Mesh(seed=47)
    m.box(T(0, 0.34, 0), (1.05, 0.14, 2.7), DARK_STEEL)                                                       # chassis
    m.box(T(0, 0.70, 0.95), (0.95, 0.60, 0.80), OLIVE, top=(0.92, 0.8))                                       # cab
    m.box(T(0, 0.98, 0.60), (0.85, 0.04, 0.50), WHITE, team=True, jitter=0)                                   # roof stripe = team
    m.box(T(0, 0.82, 1.36), (0.80, 0.30, 0.04), GLASS_BLUE)                                                   # windscreen
    m.box(T(0, 0.52, 1.50), (0.90, 0.30, 0.45), OLIVE_DARK, top=(0.9, 0.8))                                   # bonnet
    m.box(T(0, 0.70, -0.55), (1.10, 0.50, 1.55), PLASTER, top=(0.9, 0.9))                                     # canvas load
    m.box(T(0, 0.45, -0.55), (1.12, 0.06, 1.60), WOOD_DARK)                                                   # flatbed
    m.box(T(0, 0.74, -0.55), (1.12, 0.14, 0.14), WHITE, team=True, jitter=0)                                  # team band on the load
    for s in (-1, 1):
        for z in (1.0, -0.2, -1.0):
            m.cyl(T(s * 0.58, 0.26, z) @ R(0, 0, 90), 0.26, 0.14, RUBBER, seg=10)
    m.weather(0.30, 0.4)
    return m
