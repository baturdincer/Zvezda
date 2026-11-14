"""Ground and railway."""
import math
import random

import numpy as np

from meshkit import Mesh, T
from palette import *

MAP = 96


def rail(length=8.0):
    """Straight track segment along z, centred on the origin."""
    m = Mesh(seed=5)
    m.box(T(0, 0, 0), (1.9, 0.07, length), (0.34, 0.32, 0.29), top=(0.8, 1.0), jitter=0.04)        # ballast
    n = int(length / 0.5)
    for i in range(n):
        m.box(T(0, 0.07, -length / 2 + 0.25 + i * 0.5), (1.4, 0.05, 0.2), WOOD_DARK, jitter=0.12)   # sleepers
    for s in (-1, 1):
        m.box(T(s * 0.38, 0.12, 0), (0.06, 0.07, length), STEEL, jitter=0)
    return m


def _noise(n, cells, rng):
    """Bilinear value noise on an n x n grid."""
    g = rng.random((cells + 2, cells + 2))
    u = np.linspace(0, cells, n, endpoint=False)
    i = u.astype(int); f = u - i; f = f * f * (3 - 2 * f)
    a = g[np.ix_(i, i)]; b = g[np.ix_(i + 1, i)]; c = g[np.ix_(i, i + 1)]; d = g[np.ix_(i + 1, i + 1)]
    fx = f[:, None]; fz = f[None, :]
    return a * (1 - fx) * (1 - fz) + b * fx * (1 - fz) + c * (1 - fx) * fz + d * fx * fz


def ground():
    """One 96 x 96 mesh with a vertex every unit. Colour comes from layered noise: scrub grass, bare
    earth, and trampled concrete-grey ground around the two industrial complexes and the junction."""
    rng = np.random.default_rng(1936)
    n = MAP + 1
    noise = 0.5 * _noise(n, 6, rng) + 0.3 * _noise(n, 14, rng) + 0.2 * _noise(n, 40, rng)
    fine = _noise(n, 48, rng)
    xs = np.arange(n) - MAP / 2
    X, Z = np.meshgrid(xs, xs, indexing="ij")
    grass = np.array((0.24, 0.29, 0.17)); earth = np.array((0.37, 0.31, 0.22)); yard = np.array((0.40, 0.40, 0.37))
    k = np.clip((noise - 0.38) / 0.24, 0, 1)[..., None]
    col = grass * (1 - k) + earth * k
    worn = np.zeros((n, n))
    for cx, cz, r in ((-34, -34, 15), (34, 34, 15), (0, 0, 9)):
        worn = np.maximum(worn, np.clip(1 - np.hypot(X - cx, Z - cz) / r, 0, 1))
    w = np.clip(worn * 1.6, 0, 0.85)[..., None]
    col = col * (1 - w) + yard * w
    col = col * (0.86 + 0.28 * fine[..., None])
    m = Mesh()
    for i in range(n):
        for j in range(n):
            m.pos.append((float(X[i, j]), 0.0, float(Z[i, j]))); m.nrm.append((0.0, 1.0, 0.0))
            m.col.append(tuple(int(v) for v in np.clip(col[i, j] * 255, 0, 255)) + (0,))
    for i in range(MAP):
        for j in range(MAP):
            a, b, c, d = i * n + j, i * n + j + 1, (i + 1) * n + j + 1, (i + 1) * n + j
            m.tri.append((a, b, c)); m.tri.append((a, c, d))
    return m
