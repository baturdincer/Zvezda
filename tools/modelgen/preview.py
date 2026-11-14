"""Software rasteriser used to eyeball generated models without Unity. Mirrors the game shader:
flat colour x (0.45 + 0.65 * N.L) with the same fixed light, team vertices tinted by a team colour."""
from __future__ import annotations

import math

import numpy as np
from PIL import Image, ImageDraw

LIGHT = np.array([0.35, 0.8, -0.45]); LIGHT = LIGHT / np.linalg.norm(LIGHT)


def render(mesh, size=360, pitch=52.0, yaw=35.0, team=(0.78, 0.10, 0.08), bg=(70, 72, 64)):
    pos = np.array(mesh.pos); nrm = np.array(mesh.nrm); col = np.array(mesh.col, dtype=float)
    rgb = col[:, :3] / 255.0
    tint = col[:, 3] > 127
    rgb[tint] = rgb[tint] * np.array(team)
    light = 0.45 + 0.65 * np.clip(nrm @ LIGHT, 0, 1)
    rgb = np.clip(rgb * light[:, None], 0, 1)

    cy, sy = math.cos(math.radians(yaw)), math.sin(math.radians(yaw))
    cp, sp = math.cos(math.radians(pitch)), math.sin(math.radians(pitch))
    ry = np.array([[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]])
    rx = np.array([[1, 0, 0], [0, cp, sp], [0, -sp, cp]])       # camera looks down by `pitch`
    v = pos @ ry.T @ rx.T
    # screen x = v.x, screen y = v.y (up), depth = v.z (larger = farther)
    span = max(np.ptp(v[:, 0]), np.ptp(v[:, 1]), 1e-6) * 1.12
    cx, cyy = (v[:, 0].max() + v[:, 0].min()) / 2, (v[:, 1].max() + v[:, 1].min()) / 2
    sx = (v[:, 0] - cx) / span * size + size / 2
    syv = size / 2 - (v[:, 1] - cyy) / span * size
    depth = v[:, 2]

    img = np.empty((size, size, 3)); img[:] = np.array(bg) / 255.0
    zbuf = np.full((size, size), np.inf)
    for a, b, c in mesh.tri:
        xs = np.array([sx[a], sx[b], sx[c]]); ys = np.array([syv[a], syv[b], syv[c]])
        x0, x1 = max(int(xs.min()), 0), min(int(math.ceil(xs.max())), size - 1)
        y0, y1 = max(int(ys.min()), 0), min(int(math.ceil(ys.max())), size - 1)
        if x0 > x1 or y0 > y1:
            continue
        den = (ys[1] - ys[2]) * (xs[0] - xs[2]) + (xs[2] - xs[1]) * (ys[0] - ys[2])
        if abs(den) < 1e-9:
            continue
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        w0 = ((ys[1] - ys[2]) * (gx - xs[2]) + (xs[2] - xs[1]) * (gy - ys[2])) / den
        w1 = ((ys[2] - ys[0]) * (gx - xs[2]) + (xs[0] - xs[2]) * (gy - ys[2])) / den
        w2 = 1 - w0 - w1
        inside = (w0 >= -1e-4) & (w1 >= -1e-4) & (w2 >= -1e-4)
        z = w0 * depth[a] + w1 * depth[b] + w2 * depth[c]
        sub = zbuf[y0:y1 + 1, x0:x1 + 1]
        hit = inside & (z < sub)
        if not hit.any():
            continue
        sub[hit] = z[hit]
        colour = w0[..., None] * rgb[a] + w1[..., None] * rgb[b] + w2[..., None] * rgb[c]
        img[y0:y1 + 1, x0:x1 + 1][hit] = colour[hit]
    return Image.fromarray((img * 255).astype(np.uint8))


def sheet(named_meshes, path, cols=4, size=360, **kw):
    rows = (len(named_meshes) + cols - 1) // cols
    out = Image.new("RGB", (cols * size, rows * size), (30, 30, 30))
    draw = ImageDraw.Draw(out)
    for i, (name, mesh) in enumerate(named_meshes):
        tile = render(mesh, size=size, **kw)
        x, y = (i % cols) * size, (i // cols) * size
        out.paste(tile, (x, y))
        v, t = mesh.stats()
        draw.text((x + 6, y + 4), f"{name}  {v}v {t}t", fill=(255, 255, 255))
    out.save(path)
