"""Neutral settlements of phase 9: the village and the trade colony. A mixed rural look (Soviet and Western) so that they belong to neither bloc:
wooden cottages with pitched roofs, a brick house, a chapel with a small dome, a silo, a well; a harbour halt with a quay, a warehouse, a gantry
crane, a water tower and a short length of railway. Team-tinted parts (alpha 255) are the flag and the roof ridges: grey while nobody owns the village,
the owner's colour afterwards. Same conventions as the other files: Unity axes, +z forward, origin on the ground at the centre."""
from meshkit import Mesh, R, S, T
from palette import *
from buildings import windows


def cottage(m, x, z, w, d, wall, roof, yaw=0.0, team_ridge=True):
    """A small house with a pitched roof; `yaw` degrees about y."""
    xf = T(x, 0, z) @ R(0, yaw, 0)
    m.box(xf, (w, 0.55, d), wall)
    m.box(xf @ T(0, 0.55, 0), (w + 0.12, 0.34, d + 0.12), roof, top=(0.12, 1.0))
    if team_ridge:
        m.box(xf @ T(0, 0.86, 0), (0.1, 0.06, d + 0.16), WHITE, team=True, jitter=0)
    m.box(xf @ T(0, 0, d / 2 - 0.01), (0.2, 0.34, 0.04), WOOD_DARK)                                   # door
    m.box(xf @ T(w * 0.28, 0.25, d / 2 - 0.01), (0.16, 0.16, 0.04), GLASS_LIT, jitter=0)               # a lit window
    m.box(xf @ T(w * 0.34, 0.8, -d * 0.2), (0.12, 0.28, 0.12), BRICK)                                  # chimney


def village():
    """Four cottages, a brick house, a small chapel, a silo, a well and a flagpole on trodden ground."""
    m = Mesh(seed=91)
    m.box(T(0, 0, 0), (3.0, 0.04, 3.0), DIRT)
    cottage(m, -0.8, 0.5, 0.85, 0.7, WOOD, ROOF_RUST, 8)
    cottage(m, 0.6, 0.7, 0.8, 0.65, PLASTER, ROOF, -10)
    cottage(m, -0.7, -0.7, 0.9, 0.7, WOOD, ROOF, 20)
    cottage(m, 0.9, -0.5, 0.75, 0.6, PLASTER, ROOF_RUST, -25)
    m.box(T(0.0, 0, -1.2), (0.9, 0.7, 0.6), BRICK)                                                      # a brick house
    m.box(T(0.0, 0.7, -1.2), (1.0, 0.3, 0.7), ROOF, top=(0.15, 1.0))
    m.box(T(0.0, 0.98, -1.2), (0.1, 0.05, 0.76), WHITE, team=True, jitter=0)
    m.box(T(0.1, 0, 0.05), (0.5, 0.55, 0.5), PLASTER)                         # the chapel nave
    m.box(T(0.1, 0.55, 0.05), (0.56, 0.26, 0.56), ROOF, top=(0.2, 1.0))
    m.cyl(T(0.1, 0.8, 0.05), 0.12, 0.18, GOLD, seg=8, r_top=0.03)                                        # a small dome on top
    m.cyl(T(1.35, 0, 1.2), 0.2, 0.95, CONCRETE, seg=8)                                                   # silo
    m.cyl(T(1.35, 0.95, 1.2), 0.2, 0.14, ROOF_RUST, seg=8, r_top=0.03)
    m.cyl(T(-1.3, 0, 1.2), 0.13, 0.2, STEEL, seg=8)                                                      # a well
    m.cyl(T(-1.3, 0.2, 1.2), 0.03, 0.4, WOOD_DARK, seg=5)
    m.cyl(T(-0.15, 0, 1.4), 0.02, 1.5, STEEL, seg=5)                                                     # flagpole
    m.box(T(0.1, 1.1, 1.4), (0.5, 0.3, 0.015), WHITE, team=True, jitter=0)                               # flag = owner (grey while neutral)
    for i in range(6):                                                                                    # a low fence along the front
        m.box(T(-1.4 + i * 0.28, 0, 1.45), (0.04, 0.2, 0.04), WOOD)
    m.box(T(-0.7, 0.14, 1.45), (1.5, 0.03, 0.03), WOOD)
    m.weather(0.2, 0.2)
    return m


def trade_colony():
    """A harbour halt: a stone quay with a warehouse, a gantry crane, a water tower, a pier with a boat and a short length of railway."""
    m = Mesh(seed=92)
    m.box(T(0, 0, 0), (3.0, 0.05, 3.0), CONCRETE_DARK)
    m.box(T(0, 0.05, 0.9), (3.0, 0.1, 1.2), CONCRETE)                                                    # the quay
    m.box(T(-0.7, 0.05, -0.5), (1.4, 0.8, 0.9), PLASTER)                                                 # warehouse
    m.box(T(-0.7, 0.85, -0.5), (1.5, 0.28, 1.0), ROOF, top=(0.2, 1.0))
    m.box(T(-0.7, 1.08, -0.5), (0.1, 0.06, 1.06), WHITE, team=True, jitter=0)
    for x in (-1.05, -0.35):
        m.box(T(x, 0.05, -0.04), (0.4, 0.5, 0.04), DARK_STEEL)                                           # doors on the quay side
    for s in (-1, 1):                                                                                      # gantry crane
        m.beam((s * 0.5 + 0.9, 0.05, 0.9), (s * 0.5 + 0.9, 1.35, 0.9), 0.035, STEEL)
    m.beam((0.35, 1.35, 0.9), (1.95 - 0.3, 1.35, 0.9), 0.045, STEEL)
    m.box(T(1.1, 1.18, 0.9), (0.2, 0.18, 0.2), DARK_STEEL)
    m.cyl(T(1.2, 0.05, -0.7), 0.26, 0.8, CONCRETE, seg=8)                                                # water tower
    m.cyl(T(1.2, 0.85, -0.7), 0.4, 0.4, WOOD, seg=8, r_top=0.36)
    m.cyl(T(1.2, 1.25, -0.7), 0.4, 0.18, ROOF, seg=8, r_top=0.04)
    m.box(T(1.2, 0.5, -0.45), (0.5, 0.04, 0.04), STEEL)
    for i in range(4):                                                                                    # sleepers and rails of a siding
        m.box(T(-1.4 + i * 0.35, 0.05, 0.25), (0.14, 0.04, 0.5), WOOD_DARK, jitter=0.1)
    for dz in (0.1, 0.4):
        m.box(T(-0.7, 0.09, dz + 0.0), (1.5, 0.04, 0.04), STEEL)
    m.box(T(0.3, 0.05, 1.6), (0.35, 0.1, 1.3), WOOD)                                                     # a pier into the water
    m.box(T(0.3, 0.12, 2.3), (0.5, 0.18, 0.28), WHITE, jitter=0)                                       # a boat
    m.box(T(0.3, 0.3, 2.3), (0.2, 0.22, 0.14), PLASTER)
    m.cyl(T(-1.25, 0.05, 1.05), 0.08, 0.45, DARK_STEEL, seg=8)                                           # bollards and crates
    for x, z in ((0.1, 0.5), (0.45, 0.6)):
        m.box(T(x, 0.05, z), (0.3, 0.28, 0.3), WOOD, jitter=0.08)
    m.box(T(1.3, 0.05, 0.55), (0.4, 0.3, 0.6), WHITE, team=True, jitter=0)                               # a container in the owner-less grey
    m.weather(0.25, 0.25)
    return m
