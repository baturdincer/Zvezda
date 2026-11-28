"""Summarises the bot arena's CSV (Unity: Single player > Bot arena; the file is written to Application.persistentDataPath/botarena-*.csv).

    python tools/arena_summary.py botarena-20261201-120000.csv [more.csv ...] [--tolerance 15] [--out summary.md]

For every difficulty and for all of them together it prints, per bloc: matches, wins, draws (the 30-minute limit), win rate (a draw counts half), mean match length and the goods
gathered per minute; and the same for the SLOT the bloc started on, so that a map or spawn bias is not mistaken for a bloc imbalance. A bloc is flagged when its win rate is
more than `--tolerance` percentage points away from 50% (the roadmap's goal is 15). The last section says which JSON file to touch.
Exit code 0 when every cell is inside the tolerance (or has too few matches to say), 1 otherwise.
"""
from __future__ import annotations

import argparse
import csv
import sys
from collections import defaultdict
from pathlib import Path

MIN_MATCHES = 6          # fewer matches in a cell say nothing: the cell is shown but never flagged


def read(paths: list[Path]) -> list[dict]:
    rows: list[dict] = []
    for p in paths:
        with open(p, newline="", encoding="utf-8") as fh:
            rows += list(csv.DictReader(fh))
    return rows


def _num(row: dict, key: str) -> float:
    try:
        return float(row.get(key, 0) or 0)
    except ValueError:
        return 0.0


def resources(rows: list[dict]) -> list[str]:
    cols = [c for c in rows[0] if c.startswith("s0_gathered_")]
    return [c[len("s0_gathered_"):] for c in cols]


def per_bloc(rows: list[dict]) -> dict[str, dict]:
    """Aggregates the rows per bloc (each match gives one entry to each of its two blocs)."""
    res = resources(rows)
    out: dict[str, dict] = defaultdict(lambda: {"matches": 0, "wins": 0, "draws": 0, "duration": 0.0, "minutes": 0.0, "gathered": defaultdict(float),
                                                "kills": 0.0, "trained": 0.0, "profit": 0.0, "missions": 0.0, "villages": 0.0})
    for r in rows:
        dur = _num(r, "duration_s")
        for slot in ("0", "1"):
            bloc = r[f"bloc{slot}"]
            a = out[bloc]
            a["matches"] += 1
            a["duration"] += dur
            a["minutes"] += dur / 60.0
            if r["winner_slot"] == slot:
                a["wins"] += 1
            elif r["winner_slot"] not in ("0", "1"):
                a["draws"] += 1
            for res_id in res:
                a["gathered"][res_id] += _num(r, f"s{slot}_gathered_{res_id}")
            a["kills"] += _num(r, f"s{slot}_kills"); a["trained"] += _num(r, f"s{slot}_trained")
            a["profit"] += _num(r, f"s{slot}_trade_profit"); a["missions"] += _num(r, f"s{slot}_missions"); a["villages"] += _num(r, f"s{slot}_villages")
    return out


def rate(a: dict) -> float:
    return 100.0 * (a["wins"] + 0.5 * a["draws"]) / a["matches"] if a["matches"] else 50.0


def slot_rates(rows: list[dict]) -> dict[str, float]:
    decided = [r for r in rows if r["winner_slot"] in ("0", "1")]
    if not decided:
        return {"0": 50.0, "1": 50.0}
    w0 = sum(1 for r in decided if r["winner_slot"] == "0")
    return {"0": 100.0 * w0 / len(decided), "1": 100.0 * (len(decided) - w0) / len(decided)}


def cell_lines(title: str, rows: list[dict], tolerance: float) -> tuple[list[str], bool]:
    flagged = False
    blocs = per_bloc(rows)
    res = resources(rows)
    lines = [f"### {title} ({len(rows)} matches)", "",
             "| Bloc | Matches | Wins | Draws | Win rate | Mean length | " + " | ".join(f"{r}/min" for r in res) + " | Kills | Trained | Missions | Trade profit |",
             "|---|---|---|---|---|---|" + "---|" * len(res) + "---|---|---|---|"]
    for bloc in sorted(blocs):
        a = blocs[bloc]; n = a["matches"]; mins = max(a["minutes"], 1e-9)
        wr = rate(a)
        mark = ""
        if n >= MIN_MATCHES and abs(wr - 50.0) > tolerance:
            mark = " **<- out of range**"; flagged = True
        lines.append(f"| {bloc} | {n} | {a['wins']} | {a['draws']} | {wr:.0f}%{mark} | {a['duration'] / n / 60:.1f} min | " + " | ".join(f"{a['gathered'][r] / mins:.0f}" for r in res)
                     + f" | {a['kills'] / n:.1f} | {a['trained'] / n:.1f} | {a['missions'] / n:.1f} | {a['profit'] / n:.0f} |")
    sr = slot_rates(rows)
    lines += ["", f"Side bias: the bloc on slot 0 won {sr['0']:.0f}% of the decided matches, slot 1 {sr['1']:.0f}% (the blocs swap slots every other match, so a bias here is the map or the spawn points, not a bloc)."]
    if len(rows) < MIN_MATCHES:
        lines.append(f"(Fewer than {MIN_MATCHES} matches: too few to judge.)")
    lines.append("")
    return lines, flagged


HINTS = """## What to change when a bloc is out of range

Change ONE thing at a time, run the arena again with the same seeds, compare. Every number is data, not code:

| Symptom | Where | What |
|---|---|---|
| a bloc wins too often at every difficulty | `tools/design/roster_balance.py` (the approved roster tables), then the matching JSON in `UnityRTS/Assets/Resources/GameData/units.json` / `buildings.json` | lower the stronger bloc's hit points or damage, or raise its costs by 5-10%; `ai/tests/test_rosters.py` keeps JSON and tables equal: edit the table first, then the JSON, then `python tools/design/roster_balance.py --check` |
| a bloc wins only at Hard (or only at Easy) | `bots/{bloc}_{difficulty}.json` | `attackArmySize`, `attackNotBefore`, `workerCap`, `army` shares and `structures` order: the bot's personality, not the bloc's units |
| long matches that end by the time limit | `bots/*.json` | lower `attackArmySize` / `attackNotBefore` for both blocs |
| one bloc is rich but does not convert it | `trade.json`, `missions/{bloc}.json` | the trade income (`markets`, `colonyKinds`) and mission rewards are separate knobs; check the `trade profit` and `missions` columns |
| slot 0 or slot 1 wins much more than the other | `map.json` (`resourcePlan`), the generator | a map or spawn bias: look at the seeds, not at the blocs |

After a change: `python tools/validate_gamedata.py`, `cd ai && python tests/golden/make_balance_snapshot.py` when a cost changed (and `python tools/economy_report.py`), `cd tools/simtests && dotnet test`, and re-run the arena.
"""


def main(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("csv", nargs="+", type=Path)
    ap.add_argument("--tolerance", type=float, default=15.0, help="percentage points away from 50% that are still balanced (default 15)")
    ap.add_argument("--out", type=Path, default=None, help="also write the summary to this Markdown file")
    args = ap.parse_args(argv)
    rows = read(args.csv)
    if not rows:
        print("no matches in the file(s)")
        return 1
    out = ["# Bot arena summary", "", f"{len(rows)} matches from {', '.join(p.name for p in args.csv)}; tolerance: win rate within 50 +/- {args.tolerance:g}%.", ""]
    any_flag = False
    lines, flag = cell_lines("All difficulties", rows, args.tolerance)
    out += lines; any_flag |= flag
    for d in sorted({r["difficulty0"] for r in rows}, key=["easy", "normal", "hard"].index if all(x in ("easy", "normal", "hard") for x in {r["difficulty0"] for r in rows}) else str):
        lines, flag = cell_lines(f"Difficulty: {d}", [r for r in rows if r["difficulty0"] == d], args.tolerance)
        out += lines; any_flag |= flag
    out.append("**Verdict: " + ("a bloc is out of range - see the hints below." if any_flag else "no bloc is out of range (cells with fewer than %d matches are not judged)." % MIN_MATCHES) + "**\n")
    if any_flag:
        out.append(HINTS)
    text = "\n".join(out)
    print(text)
    if args.out:
        args.out.write_text(text, encoding="utf-8")
    return 1 if any_flag else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
