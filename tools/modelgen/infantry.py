"""Infantry models (about 1.3 units tall - exaggerated so they read from the RTS camera). Facing +z."""
from meshkit import Mesh, R, S, T
from palette import *

L_SHOULDER, R_SHOULDER = (-0.215, 0.94, 0.0), (0.215, 0.94, 0.0)


def body(m, coat, trousers, hand_l, hand_r, boots=LEATHER, skirt=None, sleeve=None):
    """Legs, torso, head and two arms that reach from the shoulders to the given hand positions."""
    sleeve = sleeve or coat
    for s in (-1, 1):
        m.box(T(s * 0.085, 0.10, 0.0), (0.12, 0.44, 0.14), trousers)
        m.box(T(s * 0.085, 0.0, 0.025), (0.13, 0.13, 0.21), boots)
    if skirt:                                                         # long coat below the belt
        m.box(T(0, 0.30, 0), (0.36, 0.26, 0.24), skirt, top=(0.88, 0.85))
    m.box(T(0, 0.52, 0), (0.30, 0.46, 0.19), coat, top=(1.18, 1.0))    # torso, wider at the shoulders
    m.box(T(0, 0.535, 0), (0.315, 0.045, 0.2), LEATHER, jitter=0)      # belt
    for shoulder, hand in ((L_SHOULDER, hand_l), (R_SHOULDER, hand_r)):
        m.beam(shoulder, hand, 0.045, sleeve)
        m.sphere(T(*hand), 0.05, SKIN, seg=6, rings=4)
    m.cyl(T(0, 0.97, 0), 0.05, 0.07, SKIN, seg=6)                      # neck
    m.sphere(T(0, 1.12, 0.005), 0.10, SKIN, seg=8, rings=6)


def trudovik():
    m = Mesh(seed=1)
    body(m, OVERALL, OVERALL, hand_l=(-0.25, 0.52, 0.04), hand_r=(0.25, 0.86, 0.24), sleeve=PLASTER)
    m.box(T(0, 0.70, 0.098), (0.2, 0.22, 0.012), DARK_STEEL, jitter=0)          # leather apron bib
    m.box(T(0, 0.80, 0.0), (0.335, 0.10, 0.2), WHITE, team=True, jitter=0)      # team vest band across the chest
    m.cyl(T(0, 1.18, -0.01), 0.115, 0.045, WHITE, team=True, seg=10, jitter=0)  # flat cap = team
    m.box(T(0, 1.18, 0.11), (0.16, 0.018, 0.09), TEAM_DARK, team=True, jitter=0)  # cap peak
    # pickaxe resting on the right shoulder
    m.beam((0.25, 0.84, 0.28), (0.25, 1.20, -0.42), 0.017, WOOD)
    m.beam((0.02, 1.13, -0.40), (0.25, 1.22, -0.43), 0.02, DARK_STEEL)
    m.beam((0.25, 1.22, -0.43), (0.48, 1.13, -0.40), 0.02, DARK_STEEL)
    m.weather(0.14, 0.4)
    return m


def red_guard():
    m = Mesh(seed=2)
    stock, muzzle = (0.27, 0.46, 0.16), (-0.30, 1.30, 0.16)                      # rifle at port arms

    def on_rifle(t):
        return tuple(stock[i] + (muzzle[i] - stock[i]) * t for i in range(3))
    body(m, GREATCOAT, GREATCOAT, hand_l=on_rifle(0.55), hand_r=on_rifle(0.20), skirt=GREATCOAT)
    for s in (-1, 1):                                                           # shoulder boards + collar tabs = team
        m.box(T(s * 0.18, 0.975, 0), (0.13, 0.022, 0.15), WHITE, team=True, jitter=0)
        m.box(T(s * 0.06, 0.93, 0.097), (0.06, 0.045, 0.012), WHITE, team=True, jitter=0)
    m.beam((0.17, 0.55, -0.11), (-0.20, 0.98, -0.11), 0.045, KHAKI)             # rolled blanket across the back
    # budenovka: pointed cloth helmet with a star, in the team colour
    m.cyl(T(0, 1.165, 0.0), 0.112, 0.08, WHITE, team=True, seg=10, r_top=0.085, jitter=0)
    m.cyl(T(0, 1.245, 0.0), 0.085, 0.13, WHITE, team=True, seg=10, r_top=0.012, jitter=0)
    m.box(T(0, 1.13, 0.10), (0.15, 0.03, 0.06), TEAM_DARK, team=True, jitter=0)          # peak
    m.star(T(0, 1.21, 0.103), 0.04, 0.017, 0.012, GOLD)
    # Mosin rifle: wooden stock, steel barrel, spike bayonet
    m.beam(stock, on_rifle(0.62), 0.024, WOOD)
    m.beam(on_rifle(0.55), muzzle, 0.013, GUNMETAL)
    m.beam(muzzle, on_rifle(1.28), 0.006, STEEL, jitter=0)
    m.weather(0.14, 0.4)
    return m


def at_rifleman():
    m = Mesh(seed=3)
    gy, gx = 0.74, 0.19                                                          # the rifle is carried level at the hip
    body(m, KHAKI, KHAKI, hand_l=(0.13, gy - 0.02, 0.30), hand_r=(gx + 0.02, gy - 0.02, -0.02))
    m.box(T(0, 0.60, -0.16), (0.26, 0.30, 0.12), OLIVE_DARK)                    # knapsack
    m.cyl(T(-0.14, 0.92, -0.16) @ R(0, 0, -90), 0.05, 0.28, GREATCOAT, seg=7)   # rolled groundsheet on top
    m.box(T(-0.17, 0.42, 0.04), (0.07, 0.16, 0.14), OLIVE_DARK)                  # ammunition pouch
    # SSh-40 steel helmet in the team colour
    m.sphere(T(0, 1.15, 0.0), 0.125, WHITE, team=True, seg=10, rings=6, squash=0.82, jitter=0)
    m.cyl(T(0, 1.115, 0.0), 0.135, 0.02, TEAM_DARK, team=True, seg=10, jitter=0)
    for s in (-1, 1):
        m.box(T(s * 0.18, 0.975, 0), (0.12, 0.022, 0.14), WHITE, team=True, jitter=0)
    # PTRD-41 anti-tank rifle: two metres long
    m.beam((gx, gy - 0.02, -0.40), (gx, gy, -0.08), 0.03, WOOD)                  # shoulder stock
    m.beam((gx, gy, -0.08), (gx, gy, 0.20), 0.032, GUNMETAL)                     # receiver
    m.beam((gx, gy + 0.01, 0.20), (gx, gy + 0.01, 1.28), 0.016, GUNMETAL)        # barrel
    m.box(T(gx, gy - 0.02, 1.32), (0.075, 0.055, 0.10), DARK_STEEL)              # muzzle brake
    m.beam((gx, gy + 0.05, 0.22), (gx, gy + 0.05, 0.42), 0.012, DARK_STEEL)      # carrying handle
    for s in (-1, 1):                                                            # bipod, folded forward
        m.beam((gx, gy, 0.86), (gx + s * 0.07, gy - 0.20, 1.10), 0.009, DARK_STEEL)
    m.weather(0.14, 0.4)
    return m
