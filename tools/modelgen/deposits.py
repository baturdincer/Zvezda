"""Resource deposits. Footprint about 2 x 2 units, neutral (no team colour)."""
from meshkit import Mesh, R, S, T
from palette import *


def steel():
    m = Mesh(seed=26)
    m.cyl(T(0, 0, 0), 1.25, 0.03, DIRT, seg=14, jitter=0.08)
    rocks = [(-0.45, 0.30, 0.25, 0.62, ORE), (0.40, 0.24, 0.45, 0.50, RUST), (0.15, 0.36, -0.40, 0.66, ORE),
             (-0.65, 0.16, -0.50, 0.36, RUST), (0.75, 0.14, -0.15, 0.32, ORE_BRIGHT), (-0.05, 0.62, 0.02, 0.36, ORE_BRIGHT),
             (-0.2, 0.12, 0.85, 0.28, ORE_BRIGHT)]
    for i, (x, y, z, r, c) in enumerate(rocks):
        m.rock(T(x, y, z) @ R(0, 37 * i, 0), r, c, seed=100 + i, squash=0.8)
    # ore cart on a stub of narrow-gauge track
    track = T(0.55, 0.0, 0.95) @ R(0, 65, 0)
    for s in (-1, 1):
        m.box(track @ T(s * 0.16, 0.03, 0), (0.035, 0.04, 1.1), STEEL)
    for i in range(5):
        m.box(track @ T(0, 0.0, -0.44 + i * 0.22), (0.5, 0.03, 0.08), WOOD_DARK)
    m.box(track @ T(0, 0.16, 0.05), (0.36, 0.22, 0.5), DARK_STEEL, top=(1.25, 1.15))
    m.rock(track @ T(0, 0.40, 0.05), 0.2, ORE_BRIGHT, seed=77, squash=0.6)
    for s in (-1, 1):
        for z in (-0.12, 0.22):
            m.cyl(track @ T(s * 0.16 - 0.02, 0.10, z) @ R(0, 0, -90), 0.08, 0.04, GUNMETAL, seg=8)
    return m


def coal():
    m = Mesh(seed=6)
    m.cyl(T(0, 0, 0), 1.25, 0.03, (0.12, 0.11, 0.10), seg=14, jitter=0.08)
    rocks = [(-0.35, 0.30, 0.10, 0.66), (0.42, 0.26, 0.30, 0.56), (0.10, 0.30, -0.50, 0.60), (-0.70, 0.15, -0.45, 0.34),
             (0.78, 0.14, -0.30, 0.32), (0.0, 0.66, -0.05, 0.38), (-0.5, 0.12, 0.78, 0.28), (0.25, 0.1, 0.9, 0.22)]
    for i, (x, y, z, r) in enumerate(rocks):
        m.rock(T(x, y, z) @ R(0, 53 * i, 0), r, COAL_SHINE if i % 2 == 0 else COAL, seed=300 + i, squash=0.72, jitter=0.35)
    # timber pit-head frame
    for s in (-1, 1):
        m.box(T(-0.95, 0, s * 0.42), (0.1, 1.15, 0.1), WOOD)
    m.box(T(-0.95, 1.15, 0), (0.12, 0.1, 1.05), WOOD_DARK)
    m.box(T(-0.95, 0.5, 0) @ R(42, 0, 0), (0.06, 0.06, 1.1), WOOD_DARK, base=False)
    return m


def oil():
    m = Mesh(seed=11)
    m.cyl(T(0, 0, 0), 1.2, 0.025, OIL, seg=16, jitter=0.2)
    m.box(T(0, 0.02, 0), (1.3, 0.08, 1.3), CONCRETE_DARK)
    # lattice derrick: four tapering legs, three girder rings and diagonal bracing
    H, B, TOP = 3.3, 0.55, 0.13
    corner = [(-1, -1), (1, -1), (1, 1), (-1, 1)]

    def at(k, i):
        w = B + (TOP - B) * k
        return (corner[i][0] * w, 0.1 + H * k, corner[i][1] * w)
    for i in range(4):
        b, t = at(0, i), at(1, i)
        d = 0.035
        m.loft([(b[0] - d, b[1], b[2] - d), (b[0] + d, b[1], b[2] - d), (b[0] + d, b[1], b[2] + d), (b[0] - d, b[1], b[2] + d)],
               [(t[0] - d, t[1], t[2] - d), (t[0] + d, t[1], t[2] - d), (t[0] + d, t[1], t[2] + d), (t[0] - d, t[1], t[2] + d)], STEEL)
    levels = (0.0, 0.25, 0.5, 0.75, 1.0)
    for li, k in enumerate(levels):
        for i in range(4):
            a, b = at(k, i), at(k, (i + 1) % 4)
            m.beam(a, b, 0.022, DARK_STEEL)
            if li < len(levels) - 1:
                c = at(levels[li + 1], (i + 1) % 4) if li % 2 == 0 else at(levels[li + 1], i)
                m.beam(a if li % 2 == 0 else b, c, 0.016, DARK_STEEL)
    m.box(T(0, 0.1 + H, 0), (0.36, 0.14, 0.36), RUST)                      # crown block
    m.cyl(T(0, 0.1, 0), 0.05, H, GUNMETAL, seg=6)                          # drill string
    # storage tank and barrels
    m.cyl(T(0.85, 0.02, -0.75), 0.36, 0.6, RUST, seg=12)
    m.cyl(T(0.85, 0.62, -0.75), 0.36, 0.1, ROOF, seg=12, r_top=0.05)
    for x, z in ((-0.95, 0.75), (-0.7, 0.95), (-1.0, 0.45)):
        m.cyl(T(x, 0.02, z), 0.13, 0.34, OLIVE_DARK, seg=8)
    return m



def rare_metals():
    """A rare-metal vein: a cluster of cold blue crystals standing out of dark rock, with a small prospector's hut."""
    m = Mesh(seed=37)
    m.cyl(T(0, 0, 0), 1.2, 0.03, (0.10, 0.10, 0.12), seg=14, jitter=0.1)
    rocks = [(-0.45, 0.2, 0.1, 0.5), (0.5, 0.18, 0.25, 0.42), (0.1, 0.2, -0.55, 0.46), (-0.7, 0.1, -0.4, 0.28)]
    for i, (x, y, z, r) in enumerate(rocks):
        m.rock(T(x, y, z) @ R(0, 61 * i, 0), r, ORE if i % 2 else COAL_SHINE, seed=400 + i, squash=0.7, jitter=0.3)
    crystals = [(0.0, 0.0, 0.0, 1.15, 0.2), (0.38, -0.2, 0.15, 0.8, 0.14), (-0.35, 0.15, 0.2, 0.7, 0.13), (0.15, 0.3, -0.25, 0.6, 0.11),
                (-0.15, -0.3, -0.1, 0.9, 0.15), (0.55, 0.3, -0.3, 0.45, 0.1)]
    for i, (x, z, rot, h, r) in enumerate(crystals):
        m.cyl(T(x, 0.2, z) @ R(8 * (i % 3) - 8, 40 * i, 6 * (i % 2)), r, h, RARE_BRIGHT if i % 2 == 0 else RARE, seg=6, r_top=r * 0.15, jitter=0.12)
    m.box(T(-1.0, 0, 0.9), (0.55, 0.4, 0.5), WOOD_DARK)                                 # prospector's hut
    m.box(T(-1.0, 0.4, 0.9), (0.65, 0.08, 0.6), ROOF_RUST)
    return m
