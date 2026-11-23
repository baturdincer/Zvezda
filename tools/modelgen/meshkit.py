"""Tiny procedural mesh toolkit for the Zvezda model generator.

Coordinates follow Unity: x right, y up, z forward, 1 unit = 1 world unit. Every vertex carries a
position, a normal and an RGBA colour. Alpha is a flag: 255 means "team-tinted" (the shader
multiplies the rgb by the owner's team colour), 0 means "use the rgb as it is".
"""
from __future__ import annotations

import math
import random
import struct

import numpy as np

MAGIC = b"ZVM1"


def T(x=0.0, y=0.0, z=0.0):
    m = np.eye(4); m[:3, 3] = (x, y, z); return m


def S(x=1.0, y=None, z=None):
    y = x if y is None else y; z = x if z is None else z
    return np.diag([x, y, z, 1.0])


def R(ex=0.0, ey=0.0, ez=0.0):
    """Rotation by Euler angles in degrees, applied in the order x, then y, then z."""
    ax, ay, az = (math.radians(a) for a in (ex, ey, ez))
    rx = np.array([[1, 0, 0, 0], [0, math.cos(ax), -math.sin(ax), 0], [0, math.sin(ax), math.cos(ax), 0], [0, 0, 0, 1]])
    ry = np.array([[math.cos(ay), 0, math.sin(ay), 0], [0, 1, 0, 0], [-math.sin(ay), 0, math.cos(ay), 0], [0, 0, 0, 1]])
    rz = np.array([[math.cos(az), -math.sin(az), 0, 0], [math.sin(az), math.cos(az), 0, 0], [0, 0, 1, 0], [0, 0, 0, 1]])
    return rz @ ry @ rx


def apply(xf, pts):
    pts = np.asarray(pts, dtype=float).reshape(-1, 3)
    return pts @ xf[:3, :3].T + xf[:3, 3]


class Mesh:
    def __init__(self, seed: int = 1):
        self.pos: list = []
        self.nrm: list = []
        self.col: list = []
        self.tri: list = []
        self.rng = random.Random(seed)

    # ---- low level -------------------------------------------------------------------------
    def _v(self, p, n, c):
        self.pos.append(tuple(float(v) for v in p)); self.nrm.append(tuple(float(v) for v in n)); self.col.append(c)
        return len(self.pos) - 1

    def _shade(self, color, team, jitter):
        k = 1.0 + (self.rng.uniform(-jitter, jitter) if jitter else 0.0)
        rgb = tuple(max(0, min(255, int(round(ch * k * 255)))) for ch in color[:3])
        return rgb + ((255,) if team else (0,))

    def face(self, pts, color, centroid, team=False, jitter=0.05, normals=None):
        """Adds a convex planar polygon (fan-triangulated), wound so that it faces away from `centroid`."""
        pts = np.asarray(pts, dtype=float)
        if len(pts) < 3:
            return
        n = np.zeros(3)
        for i in range(1, len(pts) - 1):
            n += np.cross(pts[i] - pts[0], pts[i + 1] - pts[0])
        ln = np.linalg.norm(n)
        if ln < 1e-10:
            return
        n /= ln
        order = list(range(len(pts)))
        if np.dot(n, pts.mean(axis=0) - centroid) < 0:
            n = -n; order.reverse()
        c = self._shade(color, team, jitter)
        idx = [self._v(pts[i], n if normals is None else normals[i], c) for i in order]
        for i in range(1, len(idx) - 1):
            self.tri.append((idx[0], idx[i], idx[i + 1]))

    def loft(self, bottom, top, color, team=False, smooth=False, caps=(True, True), jitter=0.05):
        """Solid between two point loops with the same number of points (boxes, frustums, cylinders, cones)."""
        b = np.asarray(bottom, dtype=float); t = np.asarray(top, dtype=float)
        n = len(b)
        centroid = np.vstack([b, t]).mean(axis=0)
        if smooth:
            axis = t.mean(axis=0) - b.mean(axis=0)
            la = np.linalg.norm(axis); axis = axis / la if la > 1e-9 else np.array([0.0, 1.0, 0.0])

            def radial(p, c):
                d = p - c; d = d - axis * np.dot(d, axis)
                l = np.linalg.norm(d)
                return d / l if l > 1e-9 else axis
            nb = [radial(p, b.mean(axis=0)) for p in b]; nt = [radial(p, t.mean(axis=0)) for p in t]
            c = self._shade(color, team, jitter)
            for i in range(n):
                j = (i + 1) % n
                quad = [b[i], b[j], t[j], t[i]]; qn = [nb[i], nb[j], nt[j], nt[i]]
                fn = np.cross(quad[1] - quad[0], quad[2] - quad[0])
                if np.linalg.norm(fn) < 1e-10:
                    fn = np.cross(quad[2] - quad[0], quad[3] - quad[0])
                order = [0, 1, 2, 3]
                if np.dot(fn, (quad[0] + quad[1] + quad[2] + quad[3]) / 4 - centroid) < 0:
                    order.reverse()
                idx = [self._v(quad[k], qn[k], c) for k in order]
                for a, bb, cc in ((0, 1, 2), (0, 2, 3)):
                    pa, pb, pc = (np.array(self.pos[idx[a]]), np.array(self.pos[idx[bb]]), np.array(self.pos[idx[cc]]))
                    if np.linalg.norm(np.cross(pb - pa, pc - pa)) > 1e-10:
                        self.tri.append((idx[a], idx[bb], idx[cc]))
        else:
            for i in range(n):
                j = (i + 1) % n
                quad = [b[i], b[j], t[j], t[i]]
                # drop a collapsed edge (cones / wedges)
                uniq = [quad[0]]
                for p in quad[1:]:
                    if all(np.linalg.norm(p - q) > 1e-7 for q in uniq):
                        uniq.append(p)
                self.face(uniq, color, centroid, team, jitter)
        if caps[0]:
            self.face(b, color, centroid, team, jitter)
        if caps[1]:
            self.face(t, color, centroid, team, jitter)

    # ---- primitives --------------------------------------------------------------------------
    def box(self, xf, size, color, team=False, top=(1.0, 1.0), top_offset=(0.0, 0.0), base=True, jitter=0.05):
        """Box of size (w, h, d). base=True: sits on the local origin; else centred. `top` scales the top
        face (w, d) for tapers and wedges; `top_offset` shifts it (x, z)."""
        w, h, d = size
        y0 = 0.0 if base else -h / 2
        b = [(-w / 2, y0, -d / 2), (w / 2, y0, -d / 2), (w / 2, y0, d / 2), (-w / 2, y0, d / 2)]
        tw, td = w * top[0] / 2, d * top[1] / 2
        ox, oz = top_offset
        t = [(-tw + ox, y0 + h, -td + oz), (tw + ox, y0 + h, -td + oz), (tw + ox, y0 + h, td + oz), (-tw + ox, y0 + h, td + oz)]
        self.loft(apply(xf, b), apply(xf, t), color, team, jitter=jitter)

    def cyl(self, xf, r, h, color, team=False, seg=12, r_top=None, smooth=True, caps=(True, True), jitter=0.03):
        """Cylinder / cone frustum along local +y, base on the local origin."""
        r_top = r if r_top is None else r_top
        ang = [2 * math.pi * i / seg for i in range(seg)]
        b = [(r * math.cos(a), 0.0, r * math.sin(a)) for a in ang]
        t = [(r_top * math.cos(a), h, r_top * math.sin(a)) for a in ang]
        self.loft(apply(xf, b), apply(xf, t), color, team, smooth=smooth, caps=caps, jitter=jitter)

    def sphere(self, xf, r, color, team=False, seg=10, rings=6, squash=1.0, jitter=0.03):
        """UV sphere centred on the local origin, built from stacked smooth rings."""
        c = self._shade(color, team, jitter)
        centre = apply(xf, [(0, 0, 0)])[0]
        grid = []
        for i in range(rings + 1):
            phi = math.pi * i / rings
            row = [(r * math.sin(phi) * math.cos(2 * math.pi * j / seg), r * squash * math.cos(phi),
                    r * math.sin(phi) * math.sin(2 * math.pi * j / seg)) for j in range(seg)]
            grid.append(apply(xf, row))
        for i in range(rings):
            for j in range(seg):
                k = (j + 1) % seg
                quad = [grid[i][j], grid[i][k], grid[i + 1][k], grid[i + 1][j]]
                uniq = [quad[0]]
                for p in quad[1:]:
                    if all(np.linalg.norm(p - q) > 1e-7 for q in uniq):
                        uniq.append(p)
                if len(uniq) < 3:
                    continue
                ns = []
                for p in uniq:
                    d = p - centre; l = np.linalg.norm(d); ns.append(d / l if l > 1e-9 else np.array([0, 1.0, 0]))
                fn = np.cross(uniq[1] - uniq[0], uniq[2] - uniq[0])
                order = list(range(len(uniq)))
                if np.dot(fn, np.mean(uniq, axis=0) - centre) < 0:
                    order.reverse()
                idx = [self._v(uniq[q], ns[q], c) for q in order]
                for q in range(1, len(idx) - 1):
                    self.tri.append((idx[0], idx[q], idx[q + 1]))

    def beam(self, a, b, d, color, team=False, jitter=0.05):
        """Square-section bar of half-thickness d between two points (limbs, girders, rifle barrels)."""
        a, b = np.array(a, float), np.array(b, float)
        axis = b - a
        side = np.cross(axis, (0, 1, 0))
        if np.linalg.norm(side) < 1e-6:
            side = np.array([1.0, 0, 0])
        side = side / np.linalg.norm(side) * d
        up = np.cross(side, axis); up = up / np.linalg.norm(up) * d
        ring = [-side - up, side - up, side + up, -side + up]
        self.loft([a + r for r in ring], [b + r for r in ring], color, team, jitter=jitter)

    def star(self, xf, r_out, r_in, thick, color, team=False, points=5):
        """Five-pointed star in the local xy plane, extruded along local z."""
        loop = []
        for i in range(points * 2):
            a = math.pi / 2 + math.pi * i / points
            rr = r_out if i % 2 == 0 else r_in
            loop.append((rr * math.cos(a), rr * math.sin(a)))
        front = apply(xf, [(x, y, thick / 2) for x, y in loop]); back = apply(xf, [(x, y, -thick / 2) for x, y in loop])
        centroid = np.vstack([front, back]).mean(axis=0)
        n = len(loop)
        for i in range(n):
            j = (i + 1) % n
            self.face([back[i], back[j], front[j], front[i]], color, centroid, team, 0.0)
        cf = front.mean(axis=0); cb = back.mean(axis=0)
        for i in range(n):
            j = (i + 1) % n
            self.face([cf, front[i], front[j]], color, centroid, team, 0.0)
            self.face([cb, back[i], back[j]], color, centroid, team, 0.0)

    def rock(self, xf, r, color, seed, squash=0.7, jitter=0.12):
        """Irregular low-poly boulder: a coarse sphere with randomly displaced vertices, flat shaded."""
        rng = random.Random(seed)
        seg, rings = 7, 4
        centre = apply(xf, [(0, 0, 0)])[0]
        grid = []
        for i in range(rings + 1):
            phi = math.pi * i / rings
            row = []
            for j in range(seg):
                k = r * rng.uniform(0.72, 1.18)
                row.append((k * math.sin(phi) * math.cos(2 * math.pi * j / seg), k * squash * math.cos(phi),
                            k * math.sin(phi) * math.sin(2 * math.pi * j / seg)))
            if i in (0, rings):
                row = [row[0]] * seg
            grid.append(apply(xf, row))
        for i in range(rings):
            for j in range(seg):
                k = (j + 1) % seg
                for tri in ([grid[i][j], grid[i][k], grid[i + 1][k]], [grid[i][j], grid[i + 1][k], grid[i + 1][j]]):
                    if np.linalg.norm(np.cross(tri[1] - tri[0], tri[2] - tri[0])) > 1e-9:
                        self.face(tri, color, centre, False, jitter)

    # ---- finishing ---------------------------------------------------------------------------
    def weather(self, height=0.35, strength=0.35, dust=(0.36, 0.31, 0.24)):
        """Blends non-team vertices near the ground towards a dust colour (mud on tracks, dirty walls)."""
        for i, (p, c) in enumerate(zip(self.pos, self.col)):
            if c[3] == 255 or p[1] >= height:
                continue
            k = strength * (1.0 - p[1] / height)
            self.col[i] = tuple(int(round(c[q] * (1 - k) + dust[q] * 255 * k)) for q in range(3)) + (c[3],)

    def recolored(self, saturation=1.0, value=1.0, mix=0.0, mix_color=(0.0, 0.0, 0.0)):
        """A copy whose NON-team vertices are re-toned (team-flagged vertices keep their flag and rgb, the shader tints them).
        Placeholder for the blocs: the same shapes in another tone until each bloc gets its own models (phase 8)."""
        import colorsys
        out = Mesh.__new__(Mesh)
        out.pos, out.nrm, out.tri, out.rng = list(self.pos), list(self.nrm), list(self.tri), self.rng
        out.col = []
        for c in self.col:
            if c[3] == 255:
                out.col.append(c)
                continue
            h, sat, val = colorsys.rgb_to_hsv(c[0] / 255.0, c[1] / 255.0, c[2] / 255.0)
            r, g, b = colorsys.hsv_to_rgb(h, min(1.0, sat * saturation), min(1.0, val * value))
            r, g, b = (ch * (1 - mix) + mc * mix for ch, mc in zip((r, g, b), mix_color))
            out.col.append(tuple(max(0, min(255, int(round(ch * 255)))) for ch in (r, g, b)) + (0,))
        return out

    def stats(self):
        return len(self.pos), len(self.tri)

    def save(self, path):
        """Binary format read by ModelLibrary.cs: magic, vertex count, index count, then per vertex
        3 float position, 3 float normal, 4 byte rgba; then uint32 indices."""
        with open(path, "wb") as fh:
            fh.write(MAGIC)
            fh.write(struct.pack("<ii", len(self.pos), len(self.tri) * 3))
            for p, n, c in zip(self.pos, self.nrm, self.col):
                fh.write(struct.pack("<6f4B", *p, *n, *c))
            for t in self.tri:
                fh.write(struct.pack("<3I", *t))
