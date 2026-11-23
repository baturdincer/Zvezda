#!/usr/bin/env python3
"""Draws the generated map of a seed as a PNG (and a contact sheet of several seeds), from the very same C# code the game runs.

    python tools/map_preview.py --seed 7                       # docs/design/maps/map_large_7.png
    python tools/map_preview.py --seed 7 --preset standard --players 4 --out /tmp/m.png
    python tools/map_preview.py --sheet 1 2 3 4 5 6            # one picture with six seeds side by side (docs/design/maps/sheet.png)

It runs `dotnet run --project tools/mapgen` (build once, JSON out) and draws with Pillow. Colours: lakes blue, rocks grey, forests dark green,
deposits (steel grey, coal black, oil brown, rare metals cyan), spawn points red with the player number, villages yellow, trade colonies white
squares, railway lines dark. Fairness check marks: a thin line from each spawn point to its nearest village.
"""
from __future__ import annotations

import argparse
import json
import math
import subprocess
import sys
from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
PROJECT = ROOT / "tools" / "mapgen"
OUT_DIR = ROOT / "docs" / "design" / "maps"
GROUND, LAKE, ROCK, FOREST = (92, 98, 78), (58, 98, 150), (122, 122, 120), (44, 74, 40)
DEPOSIT = {"steel": (190, 190, 200), "coal": (20, 20, 22), "oil": (110, 70, 30), "rare_metals": (80, 220, 240), "grain": (220, 190, 60)}
PLAYER = [(220, 40, 40), (60, 120, 240), (240, 190, 40), (60, 200, 90), (200, 80, 220), (240, 130, 40), (90, 220, 220), (230, 230, 230)]


_built = False


def _build() -> Path:
    """Builds the generator once (quietly) and returns the path of its dll, so that the JSON on stdout is not mixed with build messages."""
    global _built
    dll = PROJECT / "bin" / "Release" / "net8.0" / "MapGen.dll"
    if not _built:
        r = subprocess.run(["dotnet", "build", str(PROJECT), "-c", "Release", "-v", "q", "--nologo"], capture_output=True, text=True, check=False)
        if r.returncode != 0:
            raise RuntimeError("building tools/mapgen failed:\n" + (r.stdout + r.stderr)[-2000:])
        _built = True
    return dll


def generate(seed: int, preset: str | None = None, players: int = 2) -> dict:
    cmd = ["dotnet", str(_build()), "--seed", str(seed), "--players", str(players)]
    if preset:
        cmd += ["--preset", preset]
    result = subprocess.run(cmd, capture_output=True, text=True, check=False)
    if result.returncode != 0:
        raise RuntimeError("map generator failed:\n" + result.stderr[-2000:])
    return json.loads(result.stdout)


def draw(m: dict, px: int = 4, labels: bool = True) -> Image.Image:
    size = m["size"]
    img = Image.new("RGB", (size * px, size * px), GROUND)
    d = ImageDraw.Draw(img)
    colours = {"1": LAKE, "2": ROCK, "3": FOREST}
    for z, row in enumerate(m["obstacles"]):
        for x, ch in enumerate(row):
            if ch in colours:
                y = size - 1 - z                                   # north up
                d.rectangle([x * px, y * px, x * px + px - 1, y * px + px - 1], fill=colours[ch])

    def pos(x, z):
        return ((x + size / 2) * px, (size / 2 - z) * px)

    for zone in m["zones"]:                                       # zone grid and names
        cx, cz = pos(zone["centerX"], zone["centerZ"])
        h = zone["halfSize"] * px
        d.rectangle([cx - h, cz - h, cx + h, cz + h], outline=(70, 74, 62))
        if labels and px >= 4:
            d.text((cx - h + 3, cz - h + 2), zone["id"].replace("_", " "), fill=(150, 154, 140))
    for r in m["rails"]:
        d.line([pos(r["X0"], r["Z0"]), pos(r["X1"], r["Z1"])], fill=(40, 36, 34), width=max(1, px // 2))
    for n in m["nodes"]:
        x, y = pos(n["x"], n["z"])
        d.ellipse([x - 1.2 * px, y - 1.2 * px, x + 1.2 * px, y + 1.2 * px], fill=DEPOSIT.get(n["type"], (255, 0, 255)), outline=(0, 0, 0))
    for v in m["villages"]:
        x, y = pos(v["X"], v["Z"])
        d.polygon([(x - 1.6 * px, y + 1.2 * px), (x + 1.6 * px, y + 1.2 * px), (x + 1.6 * px, y - 0.4 * px), (x, y - 1.8 * px), (x - 1.6 * px, y - 0.4 * px)],
                  fill=(236, 200, 70), outline=(0, 0, 0))
    for c in m["colonies"]:
        x, y = pos(c["X"], c["Z"])
        d.rectangle([x - 2 * px, y - 2 * px, x + 2 * px, y + 2 * px], fill=(240, 240, 240), outline=(0, 0, 0))
        d.line([x - 2 * px, y, x + 2 * px, y], fill=(40, 90, 160), width=max(1, px // 2))
    for s in m["spawns"]:
        x, y = pos(s["x"], s["z"])
        col = PLAYER[s["playerIndex"] % len(PLAYER)]
        d.ellipse([x - 3 * px, y - 3 * px, x + 3 * px, y + 3 * px], fill=col, outline=(0, 0, 0), width=2)
        d.text((x - 3, y - 5), str(s["playerIndex"] + 1), fill=(255, 255, 255))
    for s in m["spawns"]:                                         # the nearest village of every player, to eyeball fairness
        if not m["villages"]:
            break
        v = min(m["villages"], key=lambda v: math.hypot(v["X"] - s["x"], v["Z"] - s["z"]))
        d.line([pos(s["x"], s["z"]), pos(v["X"], v["Z"])], fill=PLAYER[s["playerIndex"] % len(PLAYER)], width=1)
    d.text((6, 4), f"seed {m['seed']}  {m['preset']} {size}x{size}  {m['players']} players  {len(m['villages'])} villages  {len(m['colonies'])} colonies"
           + (f"  WARNINGS: {m['warnings']}" if m["warnings"] else ""), fill=(255, 255, 255))
    return img


def sheet(seeds: list[int], preset: str | None, players: int, cols: int = 3, px: int = 3) -> Image.Image:
    tiles = [draw(generate(s, preset, players), px, labels=False) for s in seeds]
    w, h = tiles[0].size
    rows = (len(tiles) + cols - 1) // cols
    out = Image.new("RGB", (cols * w, rows * h), (20, 20, 20))
    for i, t in enumerate(tiles):
        out.paste(t, ((i % cols) * w, (i // cols) * h))
    return out


def main(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--seed", type=int, default=1)
    ap.add_argument("--preset", default=None, help="small, standard or large (default: the one in map.json)")
    ap.add_argument("--players", type=int, default=2)
    ap.add_argument("--px", type=int, default=4, help="pixels per map cell")
    ap.add_argument("--out", default=None)
    ap.add_argument("--sheet", type=int, nargs="+", help="draw these seeds side by side instead")
    args = ap.parse_args(argv)
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    if args.sheet:
        out = Path(args.out) if args.out else OUT_DIR / "sheet.png"
        sheet(args.sheet, args.preset, args.players).save(out)
    else:
        m = generate(args.seed, args.preset, args.players)
        out = Path(args.out) if args.out else OUT_DIR / f"map_{m['preset']}_{m['seed']}.png"
        draw(m, args.px).save(out)
    print(out)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
