"""Vehicle models. All face +z; the origin is on the ground under the centre."""
from meshkit import Mesh, R, S, T
from palette import *


def wheel(m, x, y, z, r, w, side, tyre=RUBBER, hub=STEEL, seg=12):
    """Wheel with its axle along x. `side` (+1 / -1) is the outward direction for the hub cap."""
    m.cyl(T(x - w / 2, y, z) @ R(0, 0, -90), r, w, tyre, seg=seg)
    m.cyl(T(x + side * w / 2 - (0 if side > 0 else 0.02), y, z) @ R(0, 0, -90), r * 0.55, 0.02, hub, seg=8)


def t34():
    m = Mesh(seed=34)
    # --- running gear -------------------------------------------------------------------------
    profile = [(-1.27, 0.24), (-1.08, 0.02), (1.02, 0.02), (1.30, 0.26), (1.22, 0.44), (-1.20, 0.44)]   # (z, y)
    for s in (-1, 1):
        x0, x1 = s * 0.47, s * 0.75
        m.loft([(x0, y, z) for z, y in profile], [(x1, y, z) for z, y in profile], RUBBER, jitter=0.15)
        for i in range(5):                                             # large Christie road wheels
            z = -0.86 + i * 0.43
            m.cyl(T(s * 0.75 - (0.03 if s > 0 else 0), 0.23, z) @ R(0, 0, -90), 0.2, 0.03, OLIVE_DARK, seg=12)
            m.cyl(T(s * 0.78 - (0.02 if s > 0 else 0), 0.23, z) @ R(0, 0, -90), 0.07, 0.02, DARK_STEEL, seg=8)
        m.cyl(T(s * 0.75 - (0.03 if s > 0 else 0), 0.27, 1.14) @ R(0, 0, -90), 0.15, 0.03, DARK_STEEL, seg=10)   # idler
        m.cyl(T(s * 0.75 - (0.03 if s > 0 else 0), 0.27, -1.12) @ R(0, 0, -90), 0.16, 0.03, DARK_STEEL, seg=10)  # sprocket
        m.box(T(s * 0.62, 0.44, 0.0), (0.34, 0.03, 2.5), OLIVE)                                         # fender
        # external fuel drums on the rear hull side
        m.cyl(T(s * 0.60, 0.60, -1.0) @ R(90, 0, 0), 0.085, 0.42, OLIVE_DARK, seg=10)
        m.cyl(T(s * 0.60, 0.60, -0.5) @ R(90, 0, 0), 0.085, 0.42, OLIVE_DARK, seg=10)
    # --- hull ---------------------------------------------------------------------------------
    m.box(T(0, 0.18, 0), (0.95, 0.28, 2.35), OLIVE_DARK)
    m.box(T(0, 0.44, -0.03), (1.42, 0.30, 2.5), OLIVE, top=(0.70, 0.60), top_offset=(0, -0.22))        # sloped armour
    m.box(T(0, 0.745, -0.72), (0.80, 0.03, 0.55), GUNMETAL)                                           # engine grille
    m.box(T(0, 0.775, -0.72), (0.86, 0.012, 0.16), WHITE, team=True)                                  # recognition stripe
    for s in (-1, 1):
        m.cyl(T(s * 0.25, 0.60, -1.30) @ R(70, 0, 0), 0.045, 0.2, RUST, seg=8)                           # exhausts
    m.box(T(0.0, 0.52, 1.02) @ R(-38, 0, 0), (0.5, 0.05, 0.14), DARK_STEEL)                             # spare track links
    m.cyl(T(-0.42, 0.60, 0.82) @ R(60, 0, 0), 0.06, 0.07, STEEL, seg=8)                                 # headlight
    m.box(T(0.30, 0.58, 0.78) @ R(-38, 0, 0), (0.22, 0.04, 0.2), OLIVE_DARK)                            # driver's hatch
    # --- turret -------------------------------------------------------------------------------
    m.cyl(T(0, 0.74, 0.02) @ S(1.0, 1.0, 1.22), 0.47, 0.31, OLIVE, seg=8, r_top=0.36, smooth=False)
    m.cyl(T(0, 1.05, 0.02) @ S(1.0, 1.0, 1.22), 0.34, 0.02, WHITE, team=True, seg=8, smooth=False, jitter=0)  # roof = team
    m.cyl(T(-0.02, 1.07, -0.10), 0.13, 0.05, OLIVE_DARK, seg=10)                                       # hatch
    m.box(T(0.17, 1.07, 0.2), (0.07, 0.06, 0.07), DARK_STEEL)                                          # periscope
    m.box(T(0, 0.80, 0.50), (0.34, 0.2, 0.2), OLIVE_DARK, top=(0.8, 0.8))                               # mantlet
    m.cyl(T(0, 0.90, 0.58) @ R(90, 0, 0), 0.05, 1.12, GUNMETAL, seg=10)                                # 76 mm gun
    m.cyl(T(0, 0.90, 1.66) @ R(90, 0, 0), 0.062, 0.08, GUNMETAL, seg=10)
    for s in (-1, 1):                                                                                 # stars on the turret sides
        m.star(T(s * 0.445, 0.90, 0.0) @ R(0, 90, 0) @ R(-14 * s, 0, 0), 0.10, 0.042, 0.02, WHITE, team=True)
    m.weather(0.42, 0.45)
    return m


def katyusha():
    m = Mesh(seed=13)
    # --- chassis and wheels (ZIS-6, three axles) ------------------------------------------------
    m.box(T(0, 0.30, -0.10), (0.46, 0.10, 2.6), DARK_STEEL)
    for s in (-1, 1):
        wheel(m, s * 0.50, 0.22, 0.92, 0.22, 0.13, s)
        for z in (-0.52, -1.02):
            wheel(m, s * 0.50, 0.22, z, 0.22, 0.24, s)
        m.box(T(s * 0.50, 0.44, 0.92), (0.2, 0.04, 0.62), OLIVE_DARK, top=(1.0, 0.75))                 # front mudguard
        m.cyl(T(s * 0.30, 0.62, 1.27) @ R(90, 0, 0), 0.06, 0.07, STEEL, seg=8)                           # headlights
        m.box(T(s * 0.52, 0.47, -0.77), (0.2, 0.03, 1.1), OLIVE_DARK)                                   # rear mudguard
    # --- bonnet and cab -------------------------------------------------------------------------
    m.box(T(0, 0.40, 0.98), (0.56, 0.34, 0.62), OLIVE, top=(0.8, 1.0))
    m.box(T(0, 0.42, 1.30), (0.44, 0.30, 0.03), GUNMETAL)                                              # radiator
    m.box(T(0, 0.40, 0.42), (0.92, 0.36, 0.52), OLIVE)                                                 # cab lower
    m.box(T(0, 0.76, 0.40), (0.92, 0.30, 0.48), OLIVE, top=(0.92, 0.9))                                 # cab upper
    m.box(T(0, 0.80, 0.645), (0.76, 0.22, 0.02), GLASS, jitter=0)                                       # windscreen
    for s in (-1, 1):
        m.box(T(s * 0.462, 0.80, 0.40), (0.02, 0.2, 0.3), GLASS, jitter=0)                              # side windows
        m.box(T(s * 0.467, 0.44, 0.42), (0.02, 0.30, 0.44), WHITE, team=True, jitter=0)                 # doors = team
    m.box(T(0, 1.06, 0.40), (0.86, 0.025, 0.44), WHITE, team=True, jitter=0)                            # roof = team
    # --- flat bed -------------------------------------------------------------------------------
    m.box(T(0, 0.40, -0.72), (1.02, 0.08, 1.5), WOOD_DARK)
    # --- BM-13 launcher: 8 I-beam rails on a tilted frame, rockets above ----------------------------
    rack = T(0, 0.86, -0.42) @ R(-27, 0, 0)
    for i in range(8):
        x = -0.44 + i * (0.88 / 7)
        m.box(rack @ T(x, 0, 0.0), (0.035, 0.045, 2.15), STEEL, base=False)
        m.cyl(rack @ T(x, 0.065, -0.70) @ R(90, 0, 0), 0.036, 0.72, OLIVE_DARK, seg=6)                   # rocket body
        m.cyl(rack @ T(x, 0.065, 0.02) @ R(90, 0, 0), 0.036, 0.14, GUNMETAL, seg=6, r_top=0.004)         # warhead
    for z in (-0.95, -0.2, 0.75):
        m.box(rack @ T(0, -0.045, z), (1.0, 0.04, 0.05), DARK_STEEL, base=False)                        # cross beams
    for s in (-1, 1):
        m.box(T(s * 0.36, 0.48, -0.42), (0.05, 0.42, 0.05), DARK_STEEL)                                 # trunnion posts
        m.box(T(s * 0.36, 0.48, 0.12) @ R(-38, 0, 0), (0.04, 0.72, 0.04), DARK_STEEL)                    # elevation struts
    m.weather(0.40, 0.45)
    return m


def scout_moto():
    m = Mesh(seed=72)
    bx = -0.20                                                    # motorcycle centre line
    # --- motorcycle -------------------------------------------------------------------------------
    wheel(m, bx, 0.25, 0.52, 0.25, 0.08, -1, seg=14)
    wheel(m, bx, 0.25, -0.50, 0.25, 0.08, -1, seg=14)
    m.box(T(bx, 0.24, 0.0), (0.07, 0.10, 0.95), DARK_STEEL)                                            # frame
    m.box(T(bx, 0.18, 0.02), (0.22, 0.20, 0.26), GUNMETAL)                                             # boxer engine
    m.box(T(bx, 0.50, 0.08), (0.17, 0.13, 0.40), OLIVE, top=(0.8, 0.9))                                 # fuel tank
    m.box(T(bx, 0.50, -0.28), (0.18, 0.06, 0.30), LEATHER)                                             # saddle
    m.box(T(bx, 0.50, -0.52), (0.12, 0.02, 0.36), OLIVE_DARK)                                          # rear mudguard
    m.box(T(bx, 0.25, 0.52) @ R(-22, 0, 0), (0.05, 0.56, 0.05), DARK_STEEL)                             # front fork
    m.box(T(bx, 0.76, 0.33), (0.54, 0.03, 0.03), DARK_STEEL)                                           # handlebar
    m.cyl(T(bx, 0.62, 0.40) @ R(90, 0, 0), 0.07, 0.08, STEEL, seg=8)                                    # headlight
    m.cyl(T(bx - 0.13, 0.16, -0.62) @ R(90, 0, 0), 0.03, 0.62, RUST, seg=6)                             # exhaust
    # --- rider ------------------------------------------------------------------------------------
    m.box(T(bx, 0.55, -0.26) @ R(14, 0, 0), (0.26, 0.40, 0.17), KHAKI)                                  # torso, leaning forward
    m.sphere(T(bx, 1.02, -0.13), 0.095, SKIN, seg=8, rings=5)
    m.sphere(T(bx, 1.05, -0.14), 0.105, WHITE, team=True, seg=8, rings=4, squash=0.75)                  # helmet = team
    for s in (-1, 1):
        m.box(T(bx + s * 0.17, 0.90, -0.16) @ R(106, 0, 0), (0.07, 0.50, 0.07), KHAKI)                   # arms to the bars
        m.box(T(bx + s * 0.13, 0.54, -0.26) @ R(158, 0, 0), (0.09, 0.36, 0.10), GREATCOAT)               # legs
    # --- sidecar ----------------------------------------------------------------------------------
    sx = 0.30
    m.box(T(sx, 0.20, -0.08), (0.44, 0.28, 0.86), OLIVE, top=(0.92, 0.95))
    m.box(T(sx, 0.20, 0.50), (0.44, 0.24, 0.32), OLIVE, top=(0.5, 0.25), top_offset=(0, -0.10))         # rounded nose
    m.box(T(sx, 0.485, -0.12), (0.30, 0.01, 0.42), GUNMETAL, jitter=0)                                  # cockpit opening
    m.box(T(sx + 0.225, 0.30, -0.05), (0.012, 0.10, 0.80), WHITE, team=True, jitter=0)                  # team stripe
    m.box(T(sx - 0.225, 0.30, -0.05), (0.012, 0.10, 0.80), WHITE, team=True, jitter=0)
    wheel(m, sx + 0.33, 0.24, -0.12, 0.24, 0.08, 1, seg=14)
    m.box(T(sx + 0.33, 0.48, -0.12), (0.11, 0.02, 0.5), OLIVE_DARK)                                     # mudguard
    m.cyl(T(sx, 0.34, -0.60) @ R(100, 0, 0), 0.20, 0.07, RUBBER, seg=12)                                # spare wheel
    m.cyl(T(sx, 0.56, 0.18) @ R(90, 0, 0), 0.018, 0.62, GUNMETAL, seg=6)                                # DP machine gun
    m.cyl(T(sx, 0.585, 0.28), 0.075, 0.02, GUNMETAL, seg=10)                                           # pan magazine
    m.box(T(sx, 0.48, 0.30), (0.03, 0.09, 0.03), DARK_STEEL)                                           # pintle
    m.box(T(0.05, 0.22, 0.05), (0.26, 0.04, 0.04), DARK_STEEL)                                         # sidecar struts
    m.box(T(0.05, 0.22, -0.35), (0.26, 0.04, 0.04), DARK_STEEL)
    m.weather(0.30, 0.4)
    return m
