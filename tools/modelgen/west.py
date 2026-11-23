"""Western Bloc models of phase 8c: light plaster and glass, navy / khaki / white, tidy lines. Same conventions as the other files: Unity axes,
facing/entrance +z, origin on the ground at the centre, alpha-255 parts are team-tinted.

Silhouettes: the Laborer wears denim and a brimmed cap, the GI a rounded helmet and a long rifle at port arms, the Bazooka Team a tube longer than
a man on the shoulder, the Engineer a big wrench and a toolbox, the Medic a white helmet with a red cross and a bag, the Captain a peaked cap and
binoculars. Jeep: open body with a mounted gun. Sherman: rounded cast turret; Hellcat: low open turret, long gun; Pershing: wide, long gun with a
brake; Priest: open fighting compartment with a howitzer. Buildings: a white domed Capitol, houses with gables, a red barn, a Quonset hut, a garage
hall, a glass laboratory, a columned Exchange, a crane at the Trade Station, a radar dish, a pillbox and a press office with a banner."""
import math

from meshkit import Mesh, R, S, T
from palette import *
from infantry import body
from buildings import windows, flag
from east import tracks

NAVY = (0.11, 0.16, 0.29)
NAVY_LIGHT = (0.22, 0.30, 0.46)
OD = (0.30, 0.33, 0.21)              # US olive drab
OD_DARK = (0.20, 0.23, 0.14)
TAN = (0.52, 0.46, 0.32)
CREAM = (0.86, 0.83, 0.74)
STUCCO = (0.80, 0.78, 0.70)
BLUE_GLASS = (0.28, 0.44, 0.60)
DENIM = (0.20, 0.27, 0.42)
CROSS_RED = (0.78, 0.10, 0.10)
BARN_RED = (0.52, 0.16, 0.12)
ASPHALT = (0.20, 0.20, 0.21)


# ------------------------------------------------------------------------------------------- infantry
def laborer():
    m = Mesh(seed=61)
    body(m, CREAM, DENIM, hand_l=(-0.25, 0.52, 0.04), hand_r=(0.25, 0.60, 0.24), sleeve=CREAM)
    m.box(T(0, 0.52, 0.0), (0.325, 0.30, 0.2), DENIM, jitter=0)                                               # denim bib overalls
    m.box(T(0, 0.80, 0.0), (0.335, 0.08, 0.2), WHITE, team=True, jitter=0)                                    # team vest band
    m.cyl(T(0, 1.17, -0.01), 0.115, 0.05, WHITE, team=True, seg=10, jitter=0)                                 # cap = team
    m.box(T(0, 1.17, 0.12), (0.2, 0.018, 0.12), TEAM_DARK, team=True, jitter=0)                               # long brim
    m.box(T(-0.25, 0.30, 0.04), (0.12, 0.12, 0.2), STEEL)                                                     # lunch box / toolbox
    m.beam((0.25, 0.60, 0.24), (0.27, 1.05, -0.22), 0.02, WOOD)                                               # pick handle on the shoulder
    m.box(T(0.27, 1.05, -0.26), (0.05, 0.05, 0.28), DARK_STEEL)
    m.weather(0.12, 0.3)
    return m


def gi_rifleman():
    m = Mesh(seed=62)
    stock, muzzle = (0.25, 0.46, 0.14), (-0.28, 1.28, 0.20)

    def on(t): return tuple(stock[i] + (muzzle[i] - stock[i]) * t for i in range(3))
    body(m, OD, OD, hand_l=on(0.55), hand_r=on(0.20))
    m.box(T(0, 0.50, 0.098), (0.30, 0.05, 0.012), TAN, jitter=0)                                              # webbing belt
    m.sphere(T(0, 1.15, 0.0), 0.128, WHITE, team=True, seg=10, rings=6, squash=0.80, jitter=0)               # M1 helmet = team
    m.cyl(T(0, 1.10, 0.0), 0.15, 0.02, TEAM_DARK, team=True, seg=10, jitter=0)                                # helmet rim
    for s in (-1, 1):
        m.box(T(s * 0.18, 0.975, 0), (0.12, 0.022, 0.14), WHITE, team=True, jitter=0)
    m.box(T(0, 0.58, -0.15), (0.24, 0.26, 0.11), OD_DARK)                                                     # pack
    m.beam((0.22, 0.44, 0.05), (0.22, 0.30, 0.12), 0.02, LEATHER)
    m.weather(0.14, 0.4)
    return m


def bazooka_team():
    m = Mesh(seed=63)
    body(m, OD, OD, hand_l=(-0.22, 0.98, 0.45), hand_r=(0.20, 0.92, -0.05))
    m.sphere(T(0, 1.15, 0.0), 0.128, WHITE, team=True, seg=10, rings=6, squash=0.80, jitter=0)
    for s in (-1, 1):
        m.box(T(s * 0.18, 0.975, 0), (0.12, 0.022, 0.14), WHITE, team=True, jitter=0)
    # M1 bazooka: a tube longer than the soldier resting on the shoulder, flared at the back
    m.beam((-0.22, 1.08, -0.62), (-0.22, 1.12, 0.95), 0.05, OD_DARK)
    m.cyl(T(-0.22, 1.08, -0.62) @ R(90, 0, 0), 0.085, 0.12, DARK_STEEL, seg=8, r_top=0.05)
    m.box(T(-0.22, 1.04, 0.35), (0.07, 0.18, 0.20), DARK_STEEL)                                               # grip and trigger group
    m.box(T(-0.22, 1.18, 0.95), (0.05, 0.06, 0.20), DARK_STEEL)                                               # sight
    m.box(T(0.0, 0.40, -0.16), (0.30, 0.26, 0.14), OD_DARK)                                                   # rocket bag
    for i in range(3):
        m.beam((0.05 + i * 0.07, 0.28, -0.24), (0.05 + i * 0.07, 0.44, -0.24), 0.018, GOLD)                    # rockets in the bag
    m.weather(0.14, 0.4)
    return m


def engineer():
    m = Mesh(seed=64)
    body(m, TAN, OD_DARK, hand_l=(-0.28, 0.50, 0.15), hand_r=(0.24, 0.72, 0.30))
    m.sphere(T(0, 1.15, 0.0), 0.128, OD, seg=10, rings=6, squash=0.80)
    m.cyl(T(0, 1.10, 0.0), 0.15, 0.025, WHITE, team=True, seg=10, jitter=0)                                   # helmet rim = team
    m.box(T(0, 0.86, -0.13), (0.34, 0.08, 0.10), WHITE, team=True, jitter=0)
    m.box(T(0, 0.46, 0.0), (0.325, 0.07, 0.22), LEATHER, jitter=0)                                            # tool belt
    for s in (-1, 1):
        m.box(T(s * 0.15, 0.30, 0.05), (0.07, 0.14, 0.10), STEEL)
    m.beam((0.24, 0.72, 0.30), (0.34, 1.12, 0.70), 0.025, STEEL)                                              # a big wrench held up
    m.box(T(0.34, 1.14, 0.74), (0.12, 0.10, 0.04), STEEL)
    m.box(T(-0.28, 0.12, 0.15), (0.26, 0.16, 0.14), WOOD)                                                     # toolbox
    m.cyl(T(0.0, 0.62, -0.26) @ R(0, 0, 90), 0.09, 0.30, OD, seg=8)                                           # coil of cable on the back
    m.weather(0.14, 0.4)
    return m


def medic():
    m = Mesh(seed=65)
    body(m, OD, OD, hand_l=(-0.26, 0.62, 0.18), hand_r=(0.24, 0.50, 0.05))
    m.sphere(T(0, 1.15, 0.0), 0.128, WHITE, seg=10, rings=6, squash=0.80, jitter=0)                           # white helmet
    m.box(T(0, 1.20, 0.125), (0.10, 0.03, 0.01), CROSS_RED, jitter=0)
    m.box(T(0, 1.20, 0.125), (0.03, 0.10, 0.01), CROSS_RED, jitter=0)
    m.box(T(0, 0.82, 0.098), (0.33, 0.09, 0.012), WHITE, team=True, jitter=0)                                 # armband band = team
    m.box(T(0, 0.58, -0.17), (0.30, 0.30, 0.16), WHITE, jitter=0.02)                                          # medical backpack
    m.box(T(0, 0.70, -0.255), (0.14, 0.04, 0.01), CROSS_RED, jitter=0)
    m.box(T(0, 0.64, -0.255), (0.04, 0.14, 0.01), CROSS_RED, jitter=0)
    m.box(T(-0.26, 0.40, 0.18), (0.16, 0.14, 0.10), WHITE, jitter=0.02)                                       # field bag in hand
    m.weather(0.1, 0.25)
    return m


def captain():
    m = Mesh(seed=66)
    coat = (0.45, 0.40, 0.28)
    body(m, coat, TAN, hand_l=(-0.20, 0.95, 0.30), hand_r=(0.28, 0.98, 0.25), skirt=coat)
    m.box(T(0, 0.12, 0.0), (0.38, 0.26, 0.26), coat, top=(0.92, 0.9))
    for s in (-1, 1):
        m.box(T(s * 0.18, 0.975, 0), (0.13, 0.022, 0.15), WHITE, team=True, jitter=0)
    m.box(T(0, 0.72, 0.098), (0.30, 0.06, 0.012), WHITE, team=True, jitter=0)                                 # sash = team
    m.cyl(T(0, 1.18, 0.0), 0.14, 0.07, WHITE, team=True, seg=10, jitter=0)                                    # peaked cap = team
    m.box(T(0, 1.17, 0.14), (0.20, 0.02, 0.12), LEATHER, jitter=0)
    m.box(T(-0.20, 0.99, 0.40), (0.12, 0.08, 0.20), GUNMETAL)                                                 # binoculars
    m.box(T(0.10, 0.62, 0.11), (0.05, 0.05, 0.04), GOLD, jitter=0)
    m.star(T(0, 1.26, 0.13), 0.04, 0.017, 0.015, GOLD)
    m.weather(0.1, 0.3)
    return m


# ------------------------------------------------------------------------------------------- vehicles
def jeep():
    m = Mesh(seed=67)
    m.box(T(0, 0.36, 0), (0.95, 0.30, 1.9), OD)                                                               # body tub
    m.box(T(0, 0.66, 0.62), (0.95, 0.22, 0.65), OD, top=(0.9, 0.8))                                           # hood
    m.box(T(0, 0.82, 0.50), (0.60, 0.03, 0.30), WHITE, team=True, jitter=0)                                   # white star plate on the hood = team
    m.box(T(0, 0.86, 0.12), (0.88, 0.40, 0.04), BLUE_GLASS)                                                   # windscreen
    for s in (-1, 1):
        m.cyl(T(s * 0.52, 0.22, 0.66) @ R(0, 0, 90), 0.22, 0.12, RUBBER, seg=10)
        m.cyl(T(s * 0.52, 0.22, -0.66) @ R(0, 0, 90), 0.22, 0.12, RUBBER, seg=10)
        m.box(T(s * 0.25, 0.66, -0.40), (0.30, 0.20, 0.55), OD_DARK)                                          # rear seats
    m.cyl(T(0, 0.52, -0.97) @ R(90, 0, 0), 0.20, 0.10, RUBBER, seg=10)                                        # spare wheel
    m.cyl(T(0, 0.70, -0.10), 0.03, 0.55, STEEL, seg=6)                                                        # gun pintle
    m.beam((0, 1.24, -0.10), (0, 1.26, 0.55), 0.03, GUNMETAL)                                                 # .30 cal
    m.cyl(T(0.3, 0.86, 0.96), 0.03, 0.40, STEEL, seg=5)                                                       # whip antenna
    m.weather(0.3, 0.4)
    return m


def sherman():
    m = Mesh(seed=68)
    tracks(m, length=2.45, track_y=0.50, wheels=6, half=0.74)
    m.box(T(0, 0.18, 0), (1.0, 0.30, 2.3), OD_DARK)
    m.box(T(0, 0.46, 0.0), (1.50, 0.34, 2.4), OD, top=(0.86, 0.6), top_offset=(0, 0.3))                       # cast sloped front
    m.box(T(0, 0.80, -0.75), (0.9, 0.03, 0.7), GUNMETAL)
    m.box(T(0, 0.83, -0.75), (0.96, 0.012, 0.16), WHITE, team=True, jitter=0)
    m.cyl(T(0, 0.80, 0.05) @ S(1.0, 1.0, 1.15), 0.52, 0.34, OD, seg=10, r_top=0.40, smooth=True)             # rounded cast turret
    m.cyl(T(0, 1.14, 0.05) @ S(1.0, 1.0, 1.15), 0.38, 0.02, WHITE, team=True, seg=10, jitter=0)
    m.box(T(0.20, 1.16, -0.10), (0.20, 0.05, 0.20), OD_DARK)
    m.cyl(T(0, 0.96, 0.52) @ R(90, 0, 0), 0.055, 1.05, GUNMETAL, seg=10)                                      # 75 mm gun
    m.box(T(0, 0.95, -0.50), (0.46, 0.30, 0.26), OD_DARK)                                                     # turret bustle
    m.cyl(T(-0.18, 1.20, -0.02) @ R(0, 0, 0), 0.03, 0.12, STEEL, seg=5)
    for s in (-1, 1):
        m.star(T(s * 0.50, 0.92, 0.05) @ R(0, 90, 0), 0.10, 0.042, 0.02, WHITE, team=True)
    m.weather(0.4, 0.4)
    return m


def hellcat():
    m = Mesh(seed=69)
    tracks(m, length=2.5, track_y=0.44, wheels=5, half=0.72)
    m.box(T(0, 0.18, 0), (0.95, 0.28, 2.3), OD_DARK)
    m.box(T(0, 0.44, 0.0), (1.40, 0.26, 2.45), OD, top=(0.8, 0.7), top_offset=(0, 0.2))
    m.box(T(0, 0.70, -0.20), (1.05, 0.34, 1.35), OD, top=(0.9, 0.9))                                          # low open turret (no roof)
    m.box(T(0, 0.74, -0.20), (0.82, 0.30, 1.12), OD_DARK)                                                     # fighting compartment hollow look
    m.box(T(0, 1.04, -0.20), (1.1, 0.04, 1.4), WHITE, team=True, jitter=0)                                    # rim = team
    m.box(T(0, 0.80, 0.50), (0.38, 0.28, 0.24), OD_DARK, top=(0.85, 0.85))
    m.cyl(T(0, 0.90, 0.58) @ R(90, 0, 0), 0.05, 1.55, GUNMETAL, seg=10)                                       # long 76 mm gun
    m.cyl(T(0, 0.90, 2.10) @ R(90, 0, 0), 0.065, 0.10, GUNMETAL, seg=10)
    m.box(T(0, 0.50, -1.30), (0.40, 0.36, 0.3), OD_DARK)                                                      # engine deck hump
    m.weather(0.35, 0.4)
    return m


def pershing():
    m = Mesh(seed=70)
    tracks(m, length=2.8, track_y=0.52, wheels=6, half=0.86)
    m.box(T(0, 0.20, 0), (1.15, 0.30, 2.6), OD_DARK)
    m.box(T(0, 0.50, 0.0), (1.62, 0.36, 2.7), OD, top=(0.84, 0.55), top_offset=(0, 0.35))
    m.box(T(0, 0.86, -0.78), (1.0, 0.03, 0.7), GUNMETAL)
    m.box(T(0, 0.89, -0.78), (1.06, 0.012, 0.18), WHITE, team=True, jitter=0)
    m.box(T(0, 0.86, 0.12), (1.38, 0.34, 1.7), OD, top=(0.78, 0.78))                                          # wide flat turret
    m.box(T(0, 1.18, 0.12), (1.10, 0.03, 1.32), WHITE, team=True, jitter=0)
    m.cyl(T(0.30, 1.20, -0.2), 0.12, 0.10, OD_DARK, seg=8)
    m.cyl(T(0, 1.02, 0.95) @ R(90, 0, 0), 0.07, 1.80, GUNMETAL, seg=10)                                       # 90 mm gun
    m.box(T(0, 1.02, 2.72), (0.16, 0.14, 0.26), GUNMETAL)                                                     # muzzle brake
    m.box(T(0, 0.98, -0.78), (0.80, 0.26, 0.30), OD_DARK)                                                     # turret bustle
    for s in (-1, 1):
        m.star(T(s * 0.70, 0.98, 0.12) @ R(0, 90, 0), 0.12, 0.05, 0.02, WHITE, team=True)
    m.weather(0.5, 0.4)
    return m


def priest():
    m = Mesh(seed=71)
    tracks(m, length=2.45, track_y=0.50, wheels=6, half=0.74)
    m.box(T(0, 0.18, 0), (1.0, 0.30, 2.3), OD_DARK)
    m.box(T(0, 0.46, 0.0), (1.50, 0.34, 2.4), OD, top=(0.86, 0.6), top_offset=(0, 0.3))
    m.box(T(0, 0.80, -0.30), (1.40, 0.50, 1.3), OD, top=(0.95, 0.95))                                         # open fighting compartment
    m.box(T(0, 1.28, -0.30), (1.5, 0.04, 1.4), WHITE, team=True, jitter=0)                                    # coaming = team
    m.box(T(0, 0.86, 0.45), (0.5, 0.36, 0.5), OD_DARK, top=(0.8, 0.8))
    m.cyl(T(0, 1.02, 0.58) @ R(70, 0, 0), 0.10, 1.35, GUNMETAL, seg=10)                                       # 105 mm howitzer, raised
    m.cyl(T(0.5, 1.26, 0.05) @ R(0, 0, 0), 0.13, 0.12, OD_DARK, seg=8)                                        # ring-mount "pulpit" MG
    m.beam((0.5, 1.40, 0.05), (0.5, 1.42, 0.50), 0.025, GUNMETAL)
    m.weather(0.4, 0.4)
    return m


# ------------------------------------------------------------------------------------------- buildings
def capitol():
    """White domed city hall with a colonnaded portico and two wings."""
    m = Mesh(seed=72)
    m.box(T(0, 0, 0), (4.5, 0.15, 4.5), CONCRETE_DARK)
    for s in (-1, 1):
        m.box(T(s * 1.45, 0.15, -0.2), (1.5, 1.2, 2.8), CREAM)                                                 # wings
        m.box(T(s * 1.45, 1.35, -0.2), (1.6, 0.08, 2.9), WHITE, team=True, jitter=0)                           # team cornice
        windows(m, s * 1.45, 0.45, 1.22, 2, 1, 0.3, 0.45, 0.2, 0.1, "z", lit=(1,), frame=WHITE)
    m.box(T(0, 0.15, -0.1), (1.7, 1.55, 2.6), STUCCO)                                                          # centre block
    m.box(T(0, 1.70, -0.1), (1.8, 0.08, 2.7), WHITE)
    for i in range(6):
        m.cyl(T(-0.80 + i * 0.32, 0.15, 1.45), 0.09, 1.45, WHITE, seg=8)                                       # portico columns
    m.box(T(0, 1.60, 1.45), (1.9, 0.14, 0.45), WHITE)
    m.box(T(0, 1.74, 1.45), (1.5, 0.28, 0.40), WHITE, top=(0.2, 1.0))                                          # pediment
    m.cyl(T(0, 1.78, -0.1), 0.78, 0.30, CREAM, seg=12)                                                         # drum
    m.sphere(T(0, 2.08, -0.1), 0.78, WHITE, seg=12, rings=6, squash=0.7)                                       # dome
    m.cyl(T(0, 2.60, -0.1), 0.03, 0.55, STEEL, seg=5)
    m.box(T(0.30, 2.90, -0.1), (0.52, 0.30, 0.02), WHITE, team=True, jitter=0)                                 # flag
    for i in range(3):
        m.box(T(0, 0.0 + 0.05 * (2 - i), 2.05 + 0.12 * i), (1.6, 0.05 * (i + 1), 0.18), CONCRETE, jitter=0.02)  # steps
    m.weather(0.3, 0.25)
    return m


def suburban_housing():
    m = Mesh(seed=73)
    m.box(T(0, 0, 0), (3.2, 0.08, 3.2), FIELD_GREEN)
    m.box(T(-0.3, 0.08, -0.2), (2.2, 1.0, 1.7), CREAM)
    m.box(T(-0.3, 1.08, -0.2), (2.4, 0.5, 1.9), NAVY, top=(0.12, 0.95))                                        # gable roof
    m.box(T(-0.3, 1.52, -0.2), (2.4, 0.06, 0.2), WHITE, team=True, jitter=0)                                   # ridge = team
    m.box(T(0.55, 1.3, -0.6), (0.2, 0.45, 0.2), BRICK)                                                         # chimney
    windows(m, -0.3, 0.45, 0.66, 3, 1, 0.3, 0.38, 0.28, 0.1, "z", lit=(1,), frame=WHITE)
    m.box(T(-0.3, 0.08, 0.68), (0.4, 0.62, 0.04), NAVY_LIGHT)                                                  # front door
    m.box(T(1.25, 0.08, 0.1), (0.9, 0.7, 1.2), STUCCO)                                                         # garage
    m.box(T(1.25, 0.78, 0.1), (1.0, 0.18, 1.3), NAVY, top=(0.5, 0.9))
    m.box(T(1.25, 0.08, 0.72), (0.7, 0.5, 0.03), WHITE)
    for i in range(8):
        m.box(T(-1.4 + i * 0.4, 0.08, 1.35), (0.05, 0.3, 0.05), WHITE)                                         # picket fence
    m.box(T(0, 0.30, 1.35), (3.0, 0.04, 0.04), WHITE)
    m.weather(0.25, 0.2)
    return m


def farm():
    """A red barn with white trim, a silo and corn rows behind a fence."""
    m = Mesh(seed=74)
    m.box(T(0, 0, 0), (3.0, 0.05, 3.0), SOIL)
    for i in range(4):
        m.box(T(-1.15 + i * 0.7, 0.05, 1.05), (0.40, 0.20 + 0.03 * (i % 2), 0.95), FIELD_GREEN if i % 2 == 0 else WHEAT, jitter=0.1)
    m.box(T(-0.25, 0.05, -0.5), (1.9, 0.75, 1.2), BARN_RED)
    m.box(T(-0.25, 0.80, -0.5), (2.0, 0.40, 1.3), ROOF, top=(0.10, 0.95))
    m.box(T(-0.25, 1.15, -0.5), (2.0, 0.06, 0.18), WHITE, team=True, jitter=0)                                 # ridge = team
    m.box(T(-0.25, 0.05, 0.12), (0.8, 0.6, 0.04), WHITE)
    m.box(T(-0.25, 0.05, 0.13), (0.7, 0.5, 0.03), BARN_RED)
    m.cyl(T(1.05, 0.05, -0.6), 0.30, 1.30, CONCRETE, seg=10)
    m.sphere(T(1.05, 1.35, -0.6), 0.30, STEEL, seg=8, rings=4, squash=0.6)                                     # dome-topped silo
    for i in range(5):
        m.box(T(-1.3 + i * 0.6, 0.05, 1.5), (0.05, 0.3, 0.05), WOOD)
    m.box(T(0, 0.28, 1.5), (2.5, 0.03, 0.03), WOOD)
    m.weather(0.25, 0.25)
    return m


def barracks():
    """A khaki Quonset hut (half cylinder) with a flagpole and sandbags."""
    m = Mesh(seed=75)
    m.box(T(0, 0, 0), (3.9, 0.10, 3.9), DIRT)
    r = 1.15
    arc = [(r * math.cos(t), r * math.sin(t)) for t in [math.pi * k / 9 for k in range(10)]]
    for z0 in (-1.3,):
        m.loft([(x, y + 0.10, z0) for x, y in arc], [(x, y + 0.10, z0 + 2.6) for x, y in arc], TAN, jitter=0.04)
    m.box(T(0, 0.10, 1.31), (2.1, 0.9, 0.04), KHAKI)                                                           # front wall
    m.box(T(0, 0.10, 1.34), (0.5, 0.65, 0.03), DARK_STEEL)                                                     # door
    windows(m, 0, 0.5, 1.34, 2, 1, 0.3, 0.3, 0.9, 0.1, "z", lit=(0,), frame=WHITE)
    m.box(T(0, 1.15, 0.0), (0.16, 0.10, 2.65), WHITE, team=True, jitter=0)                                     # ridge stripe = team
    m.box(T(1.6, 0.10, 1.4), (0.8, 0.28, 0.30), OD_DARK, jitter=0.1)
    m.box(T(1.6, 0.38, 1.4), (0.7, 0.2, 0.26), OD, jitter=0.1)
    for s in (-1, 1):
        m.cyl(T(s * 1.25, 0.10, -1.4), 0.2, 0.34, OD_DARK, seg=8)                                              # fuel drums
    flag(m, -1.65, 0.10, 1.5, h=2.2)
    m.weather(0.3, 0.3)
    return m


def motor_pool():
    """A garage hall with roller doors, a raised roof light and parked vehicles."""
    m = Mesh(seed=76)
    m.box(T(0, 0, 0), (3.9, 0.10, 3.9), ASPHALT)
    m.box(T(0, 0.10, -0.5), (3.5, 1.15, 2.3), STUCCO)
    m.box(T(0, 1.25, -0.5), (3.7, 0.12, 2.5), CONCRETE_DARK)
    m.box(T(0, 1.37, -0.5), (3.7, 0.08, 2.5), WHITE, team=True, jitter=0)                                      # team roof edge
    m.box(T(0, 1.45, -0.5), (2.2, 0.26, 1.2), BLUE_GLASS, top=(0.9, 0.85))                                     # roof light
    for x in (-1.0, 0.0, 1.0):
        m.box(T(x, 0.10, 0.66), (0.80, 0.95, 0.04), DARK_STEEL)
        for k in range(4):
            m.box(T(x, 0.35 + k * 0.2, 0.69), (0.74, 0.02, 0.01), STEEL, jitter=0)                               # roller-door slats
    m.box(T(0, 1.18, 0.70), (3.5, 0.12, 0.06), NAVY)
    m.box(T(1.4, 0.10, 1.4), (0.6, 0.3, 0.9), OD, jitter=0.05)                                                 # parked jeep
    for s in (-1, 1):
        m.cyl(T(s * 1.65, 0.10, 1.65), 0.2, 0.4, DARK_STEEL, seg=8)
    m.weather(0.3, 0.3)
    return m


def research_lab():
    """A glass-fronted modernist block with an antenna and a dish."""
    m = Mesh(seed=77)
    m.box(T(0, 0, 0), (3.8, 0.12, 3.8), CONCRETE)
    m.box(T(-0.6, 0.12, -0.4), (2.2, 1.4, 2.2), WHITE)
    m.box(T(-0.6, 1.52, -0.4), (2.3, 0.08, 2.3), WHITE, team=True, jitter=0)
    m.box(T(1.1, 0.12, 0.1), (1.2, 0.9, 1.8), BLUE_GLASS)                                                      # glass wing
    for k in range(4):
        m.box(T(1.1, 0.12, -0.75 + k * 0.5 + 0.45), (1.22, 0.9, 0.03), WHITE, jitter=0)                          # mullions
    m.box(T(1.1, 1.02, 0.1), (1.3, 0.08, 1.9), WHITE)
    windows(m, -0.6, 0.45, 0.71, 3, 2, 0.4, 0.34, 0.2, 0.12, "z", lit=(1, 4), frame=CONCRETE)
    m.cyl(T(-1.2, 1.60, -1.0), 0.03, 1.1, STEEL, seg=5)
    m.sphere(T(-0.1, 1.90, -0.8), 0.28, STEEL, seg=8, rings=4, squash=0.45)
    m.cyl(T(-0.1, 1.60, -0.8), 0.04, 0.30, STEEL, seg=5)
    m.weather(0.2, 0.15)
    return m


def stock_exchange():
    """Classical bank: steps, six columns, a pediment, a ticker band and a gilded coin."""
    m = Mesh(seed=78)
    m.box(T(0, 0, 0), (3.4, 0.10, 3.4), CONCRETE)
    for i in range(3):
        m.box(T(0, 0.10 + 0.07 * (2 - i), 1.35 + 0.1 * i), (2.5, 0.07 * (i + 1), 0.2), CONCRETE, jitter=0.02)
    m.box(T(0, 0.10, -0.2), (2.4, 1.4, 2.4), STUCCO)
    m.box(T(0, 1.20, -0.2), (2.5, 0.08, 2.5), WHITE, team=True, jitter=0)                                      # ticker band = team
    m.box(T(0, 1.50, -0.2), (2.6, 0.12, 2.6), WHITE)
    for i in range(6):
        m.cyl(T(-1.0 + i * 0.4, 0.10, 1.2), 0.10, 1.3, WHITE, seg=8)
    m.box(T(0, 1.40, 1.2), (2.4, 0.10, 0.4), WHITE)
    m.box(T(0, 1.50, 1.2), (2.2, 0.35, 0.36), WHITE, top=(0.12, 1.0))
    m.cyl(T(0, 1.62, 1.45) @ R(90, 0, 0), 0.20, 0.05, GOLD, seg=14)                                            # gilded coin in the pediment
    windows(m, 0, 0.45, 0.99, 3, 1, 0.3, 0.55, 0.3, 0.1, "z", frame=WHITE)
    m.weather(0.2, 0.15)
    return m


def trade_station():
    """Warehouse, a gantry crane and stacked containers: the drop-off that also trades."""
    m = Mesh(seed=79)
    m.box(T(0, 0, 0), (3.2, 0.08, 3.2), ASPHALT)
    m.box(T(-0.5, 0.08, -0.7), (1.9, 0.9, 1.2), STUCCO)
    m.box(T(-0.5, 0.98, -0.7), (2.0, 0.14, 1.3), NAVY, top=(0.6, 0.9))
    m.box(T(-0.5, 1.1, -0.7), (2.0, 0.05, 0.18), WHITE, team=True, jitter=0)
    for x in (-0.9, -0.1):
        m.box(T(x, 0.08, -0.08), (0.5, 0.62, 0.04), DARK_STEEL)
    for s in (-1, 1):                                                                                          # gantry crane
        m.beam((s * 0.9 + 0.5, 0.08, 0.9), (s * 0.9 + 0.5, 1.55, 0.9), 0.04, NAVY)
    m.beam((-0.4, 1.55, 0.9), (1.4, 1.55, 0.9), 0.05, NAVY)
    m.box(T(0.5, 1.30, 0.9), (0.22, 0.20, 0.22), STEEL)
    for i, (x, z, c) in enumerate(((0.7, 1.0, BARN_RED), (1.25, 1.0, NAVY_LIGHT), (0.95, 1.0, OD), (0.7, 0.45, TAN))):
        m.box(T(x, 0.08, z), (0.5, 0.30, 0.95 if i < 3 else 0.5), c, jitter=0.06)
    m.box(T(0.95, 0.38, 1.0), (0.48, 0.28, 0.9), WHITE, team=True, jitter=0)                                   # team container on top
    m.weather(0.25, 0.25)
    return m


def radar_station():
    m = Mesh(seed=80)
    m.box(T(0, 0, 0), (1.9, 0.12, 1.9), CONCRETE_DARK)
    m.box(T(0.4, 0.12, 0.4), (0.8, 0.6, 0.7), STUCCO)
    m.box(T(0.4, 0.72, 0.4), (0.86, 0.06, 0.76), WHITE, team=True, jitter=0)
    m.box(T(-0.2, 0.12, -0.2), (0.5, 2.2, 0.5), STEEL, top=(0.5, 0.5))                                         # mast
    m.box(T(-0.2, 2.32, -0.2), (0.7, 0.12, 0.7), NAVY)
    m.box(T(-0.2, 2.44, -0.2), (1.7, 0.7, 0.10), STEEL, top=(1.0, 1.0))                                        # big rotating antenna
    for k in range(4):
        m.box(T(-0.2 - 0.6 + k * 0.4, 2.46, -0.15), (0.03, 0.66, 0.04), DARK_STEEL, jitter=0)
    m.box(T(-0.2, 3.20, -0.2), (0.06, 0.06, 0.06), WHITE, team=True, jitter=0)
    m.cyl(T(-0.2, 3.14, -0.2), 0.02, 0.4, STEEL, seg=5)
    m.weather(0.2, 0.2)
    return m


def bunker():
    m = Mesh(seed=81)
    m.box(T(0, 0, 0), (3.0, 0.10, 3.0), DIRT)
    m.box(T(0, 0.10, -0.1), (2.2, 0.80, 1.8), CONCRETE, top=(0.9, 0.8))
    m.box(T(0, 0.90, -0.1), (2.3, 0.14, 1.9), CONCRETE_DARK)
    m.box(T(0, 1.04, -0.1), (2.3, 0.05, 1.9), WHITE, team=True, jitter=0)                                      # roof = team
    m.box(T(0, 0.50, 0.80), (1.0, 0.18, 0.06), GUNMETAL)                                                       # firing slit
    m.beam((0, 0.58, 0.60), (0, 0.60, 1.55), 0.03, GUNMETAL)                                                   # machine gun
    for s in (-1, 1):
        m.box(T(s * 1.0, 0.10, 0.95), (0.7, 0.28, 0.35), OD_DARK, jitter=0.1)
        m.box(T(s * 1.0, 0.38, 0.95), (0.6, 0.2, 0.30), OD, jitter=0.1)
    m.box(T(0.0, 1.10, -0.6), (1.4, 0.04, 0.7), OD, jitter=0.2)                                                # camouflage net
    m.weather(0.3, 0.3)
    return m


def press_office():
    """A two-tier white building with a big banner, a satellite dish and a camera mast."""
    m = Mesh(seed=82)
    m.box(T(0, 0, 0), (3.1, 0.12, 3.1), CONCRETE)
    m.box(T(0, 0.12, -0.2), (2.5, 1.0, 2.2), WHITE)
    m.box(T(0, 1.12, -0.3), (1.8, 0.8, 1.7), STUCCO)
    m.box(T(0, 1.92, -0.3), (1.9, 0.08, 1.8), WHITE, team=True, jitter=0)
    windows(m, 0, 0.35, 0.91, 4, 1, 0.34, 0.5, 0.2, 0.1, "z", lit=(1, 2), frame=NAVY)
    windows(m, 0, 1.30, 0.56, 3, 1, 0.3, 0.42, 0.2, 0.1, "z", lit=(0,), frame=NAVY)
    m.box(T(-1.05, 0.12, 1.12), (0.08, 1.9, 0.04), NAVY)                                                       # banner on poles
    m.box(T(-0.80, 1.20, 1.14), (0.5, 0.8, 0.02), WHITE, team=True, jitter=0)
    m.cyl(T(1.0, 1.92, -0.6), 0.04, 0.9, STEEL, seg=5)
    m.sphere(T(1.0, 2.8, -0.55), 0.26, STEEL, seg=8, rings=4, squash=0.45)                                     # dish
    m.box(T(-0.9, 1.92, -0.8), (0.3, 0.2, 0.3), GUNMETAL)                                                      # camera on the roof
    m.beam((-0.9, 2.1, -0.8), (-0.78, 2.15, -0.5), 0.04, STEEL)
    m.weather(0.2, 0.15)
    return m


# ------------------------------------------------------------------------------------------- phase 10: trade
def trade_convoy():
    """A civilian-looking Western freight truck with a box body and a white star plate: the Western trade caravan."""
    m = Mesh(seed=69)
    m.box(T(0, 0.34, 0), (1.05, 0.14, 2.8), DARK_STEEL)                                                       # chassis
    m.box(T(0, 0.76, 1.00), (1.00, 0.70, 0.85), OD, top=(0.9, 0.8))                                           # cab
    m.box(T(0, 0.90, 1.43), (0.84, 0.32, 0.04), BLUE_GLASS)                                                   # windscreen
    m.box(T(0, 0.54, 1.60), (0.92, 0.30, 0.40), OD_DARK, top=(0.9, 0.8))                                      # hood
    m.box(T(0, 0.98, -0.45), (1.15, 0.95, 1.80), PLASTER)                                                     # cargo box
    m.box(T(0, 1.30, -0.45), (1.17, 0.10, 1.82), WHITE, team=True, jitter=0)                                  # team roof band
    m.box(T(0.59, 1.0, -0.45), (0.02, 0.35, 0.60), WHITE, team=True, jitter=0)                                # star plate = team
    m.box(T(-0.59, 1.0, -0.45), (0.02, 0.35, 0.60), WHITE, team=True, jitter=0)
    for s in (-1, 1):
        for z in (1.05, -0.25, -1.05):
            m.cyl(T(s * 0.58, 0.26, z) @ R(0, 0, 90), 0.27, 0.15, RUBBER, seg=10)
    m.weather(0.20, 0.3)
    return m
