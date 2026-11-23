"""Building models. Origin on the ground at the footprint centre; the entrance faces +z."""
from meshkit import Mesh, R, S, T
from palette import *


def windows(m, cx, y0, z, cols, rows, w, h, gap_x, gap_y, facing="z", lit=(), depth=0.03, frame=None):
    """A grid of window panes on a wall. facing 'z': wall at z, panes spread along x; 'x': wall at x=cx, along z=z."""
    k = 0
    for r in range(rows):
        for c in range(cols):
            off = (c - (cols - 1) / 2) * (w + gap_x)
            y = y0 + r * (h + gap_y)
            col = GLASS_LIT if k in lit else GLASS
            if facing == "z":
                m.box(T(cx + off, y, z), (w, h, depth), col, jitter=0.0 if k in lit else 0.25)
                if frame:
                    m.box(T(cx + off, y - 0.03, z), (w + 0.06, 0.03, depth + 0.03), frame, jitter=0)
            else:
                m.box(T(cx, y, z + off), (depth, h, w), col, jitter=0.0 if k in lit else 0.25)
                if frame:
                    m.box(T(cx, y - 0.03, z + off), (depth + 0.03, 0.03, w + 0.06), frame, jitter=0)
            k += 1


def flag(m, x, y, z, h=1.0, w=0.6):
    m.cyl(T(x, y, z), 0.02, h, STEEL, seg=5)
    m.box(T(x + w / 2 + 0.02, y + h - 0.36, z), (w, 0.34, 0.015), WHITE, team=True, jitter=0)


def assembly():
    """Comrades' Assembly: Stalinist administrative palace with a portico, a stepped tower, spire and star."""
    m = Mesh(seed=17)
    m.box(T(0, 0, 0), (4.4, 0.22, 4.4), CONCRETE_DARK)                                   # plinth
    for i in range(3):                                                                    # entrance steps
        m.box(T(0, 0.0, 2.2 + 0.11 * (2 - i) - 0.1), (1.9 - 0.0 * i, 0.07 * (i + 1), 0.22), CONCRETE, jitter=0.02)
    # main block
    m.box(T(0, 0.22, -0.15), (3.9, 1.9, 3.1), PLASTER)
    for s in (-1, 1):
        windows(m, s * 1.32, 0.50, 1.405, 2, 2, 0.34, 0.52, 0.2, 0.28, "z", lit=(1,), frame=CONCRETE)
        windows(m, s * 1.955, 0.50, -0.15, 5, 2, 0.34, 0.52, 0.2, 0.28, "x", lit=(3, 6), frame=CONCRETE)
        m.box(T(s * 1.93, 0.22, 1.38), (0.14, 1.9, 0.14), CONCRETE)                       # corner pilasters
        m.box(T(s * 1.93, 0.22, -1.68), (0.14, 1.9, 0.14), CONCRETE)
        m.box(T(s * 1.32, 0.42, 1.44), (0.50, 1.5, 0.02), WHITE, team=True, jitter=0)     # hanging banners = team
    windows(m, 0, 0.50, -1.705, 6, 2, 0.34, 0.52, 0.22, 0.28, "z", lit=(2, 9), frame=CONCRETE)
    m.box(T(0, 2.12, -0.15), (4.1, 0.10, 3.3), WHITE, team=True, jitter=0)               # team frieze under the cornice
    m.box(T(0, 2.22, -0.15), (4.2, 0.12, 3.4), CONCRETE)                                 # cornice
    # portico: six columns and a pediment with a star
    m.box(T(0, 0.22, 1.72), (2.3, 0.10, 0.75), CONCRETE)
    for i in range(6):
        x = -0.95 + i * 0.38
        m.cyl(T(x, 0.32, 1.95), 0.075, 1.42, PLASTER, seg=8)
        m.box(T(x, 1.74, 1.95), (0.2, 0.06, 0.2), CONCRETE, jitter=0)
    m.box(T(0, 1.80, 1.75), (2.3, 0.16, 0.72), CONCRETE)                                 # entablature
    m.box(T(0, 1.96, 1.75), (2.3, 0.46, 0.72), PLASTER, top=(0.0, 1.0))                   # pediment
    m.star(T(0, 2.12, 2.115), 0.15, 0.062, 0.02, GOLD)
    m.box(T(0, 0.32, 1.405), (0.62, 1.15, 0.03), WOOD_DARK, jitter=0)                    # doors
    # second tier and tower
    m.box(T(0, 2.34, -0.15), (2.5, 0.75, 2.1), PLASTER)
    for s in (-1, 1):
        windows(m, 0, 2.50, -0.15 + s * 1.055, 5, 1, 0.26, 0.42, 0.16, 0, "z", lit=(1,) if s > 0 else (), frame=CONCRETE)
        windows(m, s * 1.255, 2.50, -0.15, 4, 1, 0.26, 0.42, 0.16, 0, "x", frame=CONCRETE)
    m.box(T(0, 3.09, -0.15), (2.66, 0.10, 2.26), CONCRETE)
    m.box(T(0, 3.19, -0.15), (1.30, 1.25, 1.30), PLASTER)                                # tower shaft
    for s in (-1, 1):
        windows(m, 0, 3.40, -0.15 + s * 0.655, 2, 1, 0.22, 0.70, 0.2, 0, "z", lit=(0,), frame=CONCRETE)
        windows(m, s * 0.655, 3.40, -0.15, 2, 1, 0.22, 0.70, 0.2, 0, "x", lit=(1,), frame=CONCRETE)
    m.box(T(0, 4.44, -0.15), (1.46, 0.10, 1.46), CONCRETE)
    m.box(T(0, 4.54, -0.15), (0.95, 0.38, 0.95), PLASTER, top=(0.8, 0.8))
    m.box(T(0, 4.92, -0.15), (0.60, 0.26, 0.60), CONCRETE, top=(0.7, 0.7))
    m.cyl(T(0, 5.18, -0.15), 0.11, 0.95, GOLD, seg=8, r_top=0.015, jitter=0)             # spire
    m.star(T(0, 6.30, -0.15), 0.26, 0.105, 0.05, GOLD)                                   # the star (zvezda)
    m.star(T(0, 6.30, -0.15) @ R(0, 90, 0), 0.26, 0.105, 0.05, GOLD)
    for sx, sz in ((-1, -1), (1, -1), (1, 1), (-1, 1)):                                  # corner pinnacles
        m.cyl(T(sx * 1.12, 3.19, -0.15 + sz * 0.92), 0.07, 0.42, CONCRETE, seg=6, r_top=0.01)
    flag(m, 1.75, 2.34, 1.2, h=1.15, w=0.7)
    flag(m, -1.75, 2.34, 1.2, h=1.15, w=0.7)
    m.weather(0.5, 0.3)
    return m


def heavy_foundry():
    """Heavy Foundry: brick machine hall with a sawtooth roof, two smokestacks, tanks and a gantry crane."""
    m = Mesh(seed=44)
    m.box(T(0, 0, 0), (3.5, 0.08, 3.5), CONCRETE_DARK)
    # main hall
    m.box(T(-0.25, 0.08, -0.35), (2.7, 1.55, 2.4), BRICK)
    for i in range(4):                                                                   # sawtooth north-light roof
        z = -1.25 + i * 0.6
        m.box(T(-0.25, 1.63, z), (2.7, 0.42, 0.6), ROOF, top=(1.0, 0.02), top_offset=(0, -0.29))
        m.box(T(-0.25, 1.67, z - 0.297), (2.5, 0.30, 0.012), GLASS_LIT, jitter=0)         # glazing lit by the furnaces
    windows(m, -1.605, 0.50, -0.35, 4, 1, 0.30, 0.80, 0.24, 0, "x", lit=(0, 1, 2, 3))
    windows(m, 1.105, 0.50, -0.75, 2, 1, 0.30, 0.80, 0.24, 0, "x", lit=(0, 1))
    windows(m, -0.25, 0.60, -1.555, 4, 1, 0.34, 0.70, 0.26, 0, "z", lit=(1, 2))
    m.box(T(-0.25, 0.08, 0.855), (1.15, 1.10, 0.03), GUNMETAL, jitter=0)                  # hall gate
    m.box(T(-0.25, 1.22, 0.86), (1.6, 0.26, 0.03), WHITE, team=True, jitter=0)            # banner over the gate
    m.star(T(-0.25, 1.35, 0.885), 0.09, 0.037, 0.012, GOLD)
    for x in (-1.45, 0.95):
        m.box(T(x, 0.08, 0.86), (0.16, 1.55, 0.06), BRICK_DARK)                            # buttresses
    # smokestacks
    for x, h in ((-1.15, 4.3), (0.55, 3.7)):
        m.box(T(x, 0.08, -1.25), (0.72, 0.55, 0.72), BRICK_DARK)
        m.cyl(T(x, 0.63, -1.25), 0.27, h - 0.63, BRICK, seg=10, r_top=0.17)
        m.cyl(T(x, h - 0.55, -1.25), 0.215, 0.16, WHITE, team=True, seg=10, r_top=0.205, jitter=0)   # team band
        m.cyl(T(x, h, -1.25), 0.19, 0.08, GUNMETAL, seg=10)
    # annex with a pipe bridge
    m.box(T(1.15, 0.08, 0.75), (1.1, 0.95, 1.3), CONCRETE)
    m.box(T(1.15, 1.03, 0.75), (1.2, 0.07, 1.4), ROOF)
    windows(m, 1.15, 0.38, 1.405, 2, 1, 0.26, 0.36, 0.2, 0, "z")
    m.cyl(T(1.0, 1.25, -0.2) @ R(90, 0, 0), 0.07, 0.95, RUST, seg=8)
    m.cyl(T(1.0, 1.10, 0.75), 0.07, 0.22, RUST, seg=8)
    # gas holder / tank
    m.cyl(T(1.35, 0.08, -1.25), 0.36, 1.25, STEEL, seg=12)
    m.cyl(T(1.35, 1.33, -1.25), 0.36, 0.16, ROOF, seg=12, r_top=0.06)
    for y in (0.45, 0.9):
        m.cyl(T(1.35, y, -1.25), 0.37, 0.04, DARK_STEEL, seg=12)
    # gantry crane over the yard, with a ladle
    for z in (1.15, 1.6):
        m.box(T(-1.5, 0.08, z), (0.08, 1.3, 0.08), DARK_STEEL)
        m.box(T(0.35, 0.08, z), (0.08, 1.3, 0.08), DARK_STEEL)
        m.box(T(-0.575, 1.38, z), (2.05, 0.09, 0.09), RUST)
    m.box(T(-0.75, 1.44, 1.375), (0.26, 0.12, 0.6), DARK_STEEL)
    m.cyl(T(-0.75, 0.80, 1.375), 0.012, 0.64, GUNMETAL, seg=4)
    m.cyl(T(-0.75, 0.52, 1.375), 0.13, 0.28, GUNMETAL, seg=8, r_top=0.17)
    m.cyl(T(-0.75, 0.79, 1.375), 0.15, 0.015, GLASS_LIT, seg=8, jitter=0)                 # molten steel
    # stock piles
    m.rock(T(-1.25, 0.2, 1.38), 0.26, COAL, seed=9, squash=0.6)
    m.rock(T(0.05, 0.16, 1.45), 0.2, ORE, seed=10, squash=0.6)
    m.weather(0.45, 0.4, dust=(0.20, 0.18, 0.16))
    return m


def design_bureau():
    """Design Bureau: constructivist office block - ribbon windows, glazed stair tower, roof aerials."""
    m = Mesh(seed=58)
    m.box(T(0, 0, 0), (3.5, 0.08, 3.5), CONCRETE_DARK)
    # long slab on pilotis-like base
    m.box(T(-0.15, 0.08, -0.65), (3.0, 0.5, 1.5), CONCRETE)
    m.box(T(-0.15, 0.58, -0.65), (3.0, 1.75, 1.5), PLASTER)
    for i in range(3):                                                                    # ribbon windows, three floors
        y = 0.78 + i * 0.55
        m.box(T(-0.15, y, 0.105), (2.7, 0.24, 0.03), GLASS, jitter=0.2)
        m.box(T(-0.15, y, -1.405), (2.7, 0.24, 0.03), GLASS, jitter=0.2)
        m.box(T(-1.655, y, -0.65), (0.03, 0.24, 1.2), GLASS, jitter=0.2)
    m.box(T(-0.9, 1.33, 0.11), (0.5, 0.24, 0.03), GLASS_LIT, jitter=0)                    # someone is working late
    m.box(T(0.3, 0.78, 0.11), (0.4, 0.24, 0.03), GLASS_LIT, jitter=0)
    m.box(T(-0.15, 2.33, -0.65), (3.08, 0.10, 1.58), WHITE, team=True, jitter=0)          # roof edge = team
    m.box(T(-0.15, 2.43, -0.65), (2.9, 0.03, 1.4), ROOF)
    # glazed cylindrical stair tower
    m.cyl(T(1.25, 0.08, 0.15), 0.52, 2.75, PLASTER, seg=14)
    m.cyl(T(1.25, 0.35, 0.15), 0.535, 2.2, GLASS, seg=14, caps=(False, False), jitter=0.15)
    for y in (0.35, 0.9, 1.45, 2.0, 2.55):
        m.cyl(T(1.25, y, 0.15), 0.55, 0.06, PLASTER, seg=14)
    m.cyl(T(1.25, 2.83, 0.15), 0.56, 0.08, CONCRETE, seg=14)
    m.box(T(1.25, 1.0, 0.70), (0.34, 1.5, 0.02), WHITE, team=True, jitter=0)              # banner on the tower
    # low drafting wing towards the front
    m.box(T(-0.8, 0.08, 0.85), (1.7, 1.05, 1.5), PLASTER)
    m.box(T(-0.8, 0.50, 1.605), (1.45, 0.34, 0.03), GLASS, jitter=0.2)
    m.box(T(-1.655, 0.50, 0.85), (0.03, 0.34, 1.2), GLASS, jitter=0.2)
    m.box(T(-0.8, 1.13, 0.85), (1.8, 0.07, 1.6), ROOF)
    for i in range(3):                                                                    # studio skylights
        m.box(T(-1.3 + i * 0.5, 1.20, 0.85), (0.3, 0.16, 1.1), GLASS_LIT if i == 1 else GLASS, top=(0.3, 1.0), jitter=0)
    m.box(T(0.35, 0.08, 0.5), (0.5, 0.75, 0.6), CONCRETE)                                  # entrance lobby
    m.box(T(0.35, 0.83, 0.62), (0.75, 0.05, 0.95), CONCRETE_DARK)                          # canopy
    m.box(T(0.35, 0.10, 0.805), (0.3, 0.6, 0.02), WOOD_DARK, jitter=0)
    # roof: radio mast with cross-arms, and a parabolic aerial
    m.cyl(T(-1.1, 2.46, -0.9), 0.03, 1.9, STEEL, seg=5)
    for y, w in ((3.3, 0.7), (3.75, 0.5), (4.15, 0.3)):
        m.box(T(-1.1, y, -0.9), (w, 0.025, 0.025), STEEL, jitter=0)
        m.box(T(-1.1, y, -0.9), (0.025, 0.025, w), STEEL, jitter=0)
    m.cyl(T(0.2, 2.46, -0.8), 0.04, 0.45, DARK_STEEL, seg=6)
    m.cyl(T(0.2, 2.95, -0.8) @ R(55, 0, 25), 0.06, 0.16, STEEL, seg=12, r_top=0.42, caps=(True, False))
    m.cyl(T(0.2, 2.95, -0.8) @ R(55, 0, 25), 0.012, 0.34, GUNMETAL, seg=4)
    m.box(T(0.9, 2.46, -1.0), (0.5, 0.28, 0.4), CONCRETE_DARK)                             # plant room
    m.weather(0.4, 0.3)
    return m


def kommunalka():
    """Kommunalka: four-storey workers' housing block with balconies and a tin hip roof."""
    m = Mesh(seed=8)
    m.box(T(0, 0, 0), (2.6, 0.06, 2.4), CONCRETE_DARK)
    W, H, D = 2.3, 2.5, 1.35
    wall = (0.72, 0.62, 0.42)                                                             # ochre plaster
    m.box(T(0, 0.06, -0.1), (W, 0.32, D), CONCRETE)                                        # rusticated base
    m.box(T(0, 0.38, -0.1), (W, H - 0.32, D), wall)
    zf, zb = -0.1 + D / 2 + 0.005, -0.1 - D / 2 - 0.005
    windows(m, 0, 0.55, zf, 5, 4, 0.22, 0.32, 0.2, 0.24, "z", lit=(1, 7, 13, 18, 9), frame=CONCRETE)
    windows(m, 0, 0.55, zb, 5, 4, 0.22, 0.32, 0.2, 0.24, "z", lit=(3, 11, 16), frame=CONCRETE)
    for s in (-1, 1):
        windows(m, s * (W / 2 + 0.005), 0.55, -0.1, 2, 4, 0.22, 0.32, 0.3, 0.24, "x", lit=(2, 5), frame=CONCRETE)
    for r in range(1, 4):                                                                 # balconies
        for c in (-2, 2):
            y = 0.55 + r * 0.56 - 0.06
            m.box(T(c * 0.42, y, zf + 0.11), (0.34, 0.035, 0.22), CONCRETE_DARK, jitter=0)
            m.box(T(c * 0.42, y + 0.035, zf + 0.21), (0.34, 0.15, 0.02), DARK_STEEL, jitter=0)
    m.box(T(0, 0.06, zf + 0.01), (0.3, 0.5, 0.02), WOOD_DARK, jitter=0)                    # entrance
    m.box(T(0, 0.58, zf + 0.14), (0.52, 0.04, 0.3), CONCRETE_DARK)
    m.box(T(0, H + 0.06, -0.1), (W + 0.08, 0.10, D + 0.08), WHITE, team=True, jitter=0)   # team band under the eaves
    m.box(T(0, H + 0.16, -0.1), (W + 0.2, 0.05, D + 0.2), CONCRETE)
    m.box(T(0, H + 0.21, -0.1), (W + 0.2, 0.5, D + 0.2), ROOF_RUST, top=(0.72, 0.12))      # hip roof
    for x in (-0.6, 0.55):
        m.box(T(x, H + 0.4, -0.2), (0.16, 0.42, 0.16), BRICK_DARK)                         # chimneys
    m.cyl(T(W / 2 + 0.03, 0.06, zf - 0.08), 0.022, H + 0.1, DARK_STEEL, seg=5)             # drainpipe
    m.box(T(-0.95, 0.06, 0.95), (0.5, 0.02, 0.02), STEEL, jitter=0)                        # washing line posts
    for x in (-1.18, -0.72):
        m.cyl(T(x, 0.06, 0.95), 0.015, 0.5, STEEL, seg=4)
    m.box(T(-0.95, 0.38, 0.95), (0.3, 0.16, 0.01), PLASTER, jitter=0)
    m.weather(0.35, 0.3)
    return m


def farm():
    """Collective Farm: a barn with a hip roof, a silo and a field of striped crops behind a fence."""
    m = Mesh(seed=23)
    m.box(T(0, 0, 0), (3.0, 0.05, 3.0), SOIL)
    # the field: crop rows in two tones
    for i in range(7):
        col = WHEAT if i % 2 == 0 else WHEAT_DARK
        m.box(T(0.55, 0.05, -1.2 + i * 0.4), (1.9, 0.14, 0.26), col, jitter=0.1)
    # fence around the field
    for x in (-0.45, 1.55):
        for z in (-1.35, 0.0, 1.35):
            m.box(T(x, 0.05, z), (0.06, 0.32, 0.06), WOOD_DARK, jitter=0.05)
    for z in (-1.35, 1.35):
        m.box(T(0.55, 0.22, z), (2.0, 0.04, 0.04), WOOD, jitter=0.05)
    # the barn
    m.box(T(-0.95, 0.05, -0.2), (1.1, 0.9, 1.7), BRICK)
    m.box(T(-0.95, 0.95, -0.2), (1.3, 0.12, 1.9), WHITE, team=True, jitter=0)           # team band under the roof
    m.box(T(-0.95, 1.07, -0.2), (1.3, 0.45, 1.9), ROOF, top=(0.2, 0.9))                 # ridge roof
    m.box(T(-0.38, 0.05, -0.2), (0.04, 0.62, 0.7), WOOD_DARK, jitter=0)                 # big doors
    # the silo
    m.cyl(T(-1.05, 0.05, 1.05), 0.34, 1.35, CONCRETE, seg=12)
    m.cyl(T(-1.05, 1.4, 1.05), 0.36, 0.08, DARK_STEEL, seg=12)
    m.cyl(T(-1.05, 1.48, 1.05), 0.25, 0.14, ROOF, seg=12, r_top=0.04)
    m.weather(0.3, 0.3)
    return m


def depot():
    """Supply Depot: a long warehouse with a loading ramp and stacked crates and barrels."""
    m = Mesh(seed=29)
    m.box(T(0, 0, 0), (3.0, 0.05, 3.0), CONCRETE_DARK)
    m.box(T(0, 0.05, -0.35), (2.6, 0.95, 1.6), PLASTER)
    m.box(T(0, 1.0, -0.35), (2.7, 0.10, 1.7), WHITE, team=True, jitter=0)                # team band
    m.box(T(0, 1.1, -0.35), (2.7, 0.4, 1.7), ROOF_RUST, top=(0.3, 0.9))                  # roof
    for x in (-0.7, 0.7):                                                                 # roller doors
        m.box(T(x, 0.05, 0.46), (0.7, 0.72, 0.03), DARK_STEEL, jitter=0.05)
    windows(m, 0, 0.62, 0.46, 3, 1, 0.22, 0.2, 0.55, 0.1, "z", frame=CONCRETE)
    m.box(T(0, 0.05, 0.62), (2.0, 0.12, 0.5), CONCRETE, jitter=0.02)                      # loading ramp
    for i, (x, z) in enumerate(((-1.15, 0.95), (-0.8, 1.05), (-1.0, 1.0))):               # crates
        m.box(T(x, 0.05 + (0.3 if i == 2 else 0.0), z), (0.34, 0.3, 0.34), WOOD, jitter=0.08)
    for x in (0.9, 1.2):                                                                  # barrels
        m.cyl(T(x, 0.05, 1.0), 0.15, 0.4, DARK_STEEL, seg=8)
    m.weather(0.3, 0.3)
    return m


def tax_office():
    """Tax Office: a squat stone treasury with columns, a heavy door and a gold-topped cupola."""
    m = Mesh(seed=31)
    m.box(T(0, 0, 0), (3.0, 0.12, 3.0), CONCRETE_DARK)
    m.box(T(0, 0.12, -0.1), (2.4, 1.15, 2.0), PLASTER)
    m.box(T(0, 1.27, -0.1), (2.55, 0.12, 2.15), WHITE, team=True, jitter=0)               # team cornice
    m.box(T(0, 1.39, -0.1), (2.55, 0.08, 2.15), CONCRETE)
    for x in (-0.8, -0.27, 0.27, 0.8):                                                    # portico columns
        m.cyl(T(x, 0.12, 1.0), 0.09, 1.1, CONCRETE, seg=8)
    m.box(T(0, 1.22, 1.0), (2.0, 0.1, 0.35), CONCRETE_DARK)
    m.box(T(0, 0.12, 0.92), (0.42, 0.75, 0.04), DARK_STEEL, jitter=0.03)                  # strongroom door
    windows(m, 0, 0.55, 0.9, 2, 1, 0.2, 0.34, 1.3, 0.1, "z", frame=CONCRETE)
    m.cyl(T(0, 1.47, -0.1), 0.45, 0.22, CONCRETE, seg=12)                                  # cupola
    m.cyl(T(0, 1.69, -0.1), 0.38, 0.1, GOLD, seg=12, r_top=0.05)
    m.weather(0.3, 0.3)
    return m
