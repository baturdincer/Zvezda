"""The bot arena's CSV and its summary script (tools/arena_summary.py)."""
import csv
import random
import sys

import pytest

from common import config, gamedata

sys.path.insert(0, str(config.REPO_DIR / "tools"))
import arena_summary as arena  # noqa: E402

RES = list(gamedata.load().resource_ids)


def header():
    h = ["run", "seed", "difficulty0", "difficulty1", "bloc0", "bloc1", "winner_slot", "winner_bloc", "end_reason", "duration_s", "wall_s"]
    for s in ("s0", "s1"):
        h += [f"{s}_gathered_{r}" for r in RES] + [f"{s}_end_{r}" for r in RES] + [f"{s}_trained", f"{s}_kills", f"{s}_built", f"{s}_villages", f"{s}_trade_profit", f"{s}_missions"]
    return h


def make(path, east_share, n=40, difficulty="normal", seed=1, timeouts=0):
    """n matches in which the East wins `east_share` of the decided ones (blocs alternate slots)."""
    rnd = random.Random(seed)
    cols = header()
    with open(path, "w", newline="") as fh:
        w = csv.DictWriter(fh, cols)
        w.writeheader()
        for i in range(n):
            east_slot = i % 2
            row = {c: 0 for c in cols}
            row.update(run=i + 1, seed=100 + i // 2, difficulty0=difficulty, difficulty1=difficulty, bloc0="east" if east_slot == 0 else "west", bloc1="west" if east_slot == 0 else "east",
                      duration_s=900 + rnd.randint(-100, 100), wall_s=60)
            if i < timeouts:
                row.update(winner_slot=-1, winner_bloc="", end_reason="timeout", duration_s=1800)
            else:
                east_wins = rnd.random() < east_share
                slot = east_slot if east_wins else 1 - east_slot
                row.update(winner_slot=slot, winner_bloc="east" if east_wins else "west", end_reason="hq_destroyed")
            row["s0_gathered_steel"] = 3000; row["s1_gathered_steel"] = 2000
            w.writerow(row)


def test_a_balanced_file_passes_and_says_so(tmp_path, capsys):
    p = tmp_path / "a.csv"; make(p, 0.5, n=120)
    assert arena.main([str(p)]) == 0
    out = capsys.readouterr().out
    assert "no bloc is out of range" in out and "| east |" in out and "| west |" in out


def test_a_lopsided_file_is_flagged_with_the_hints(tmp_path, capsys):
    p = tmp_path / "b.csv"; make(p, 0.9, n=60)
    assert arena.main([str(p), "--out", str(tmp_path / "s.md")]) == 1
    out = capsys.readouterr().out
    assert "out of range" in out and "What to change" in out and "roster_balance.py" in out
    assert (tmp_path / "s.md").read_text().startswith("# Bot arena summary")


def test_the_win_rate_counts_a_draw_as_half_and_cells_with_few_matches_are_never_flagged(tmp_path):
    p = tmp_path / "c.csv"; make(p, 1.0, n=4)                                # 4 matches, the East wins all: too few to judge
    assert arena.main([str(p)]) == 0
    rows = arena.read([p])
    assert arena.per_bloc(rows)["east"]["matches"] == 4 and arena.rate(arena.per_bloc(rows)["east"]) == 100.0
    q = tmp_path / "d.csv"; make(q, 0.5, n=20, timeouts=20)
    a = arena.per_bloc(arena.read([q]))
    assert a["east"]["draws"] == 20 and arena.rate(a["east"]) == 50.0


def test_the_summary_separates_the_slot_bias_from_the_bloc(tmp_path):
    p = tmp_path / "e.csv"; make(p, 0.5, n=100)
    sr = arena.slot_rates(arena.read([p]))
    assert abs(sr["0"] + sr["1"] - 100.0) < 1e-6


def test_every_difficulty_gets_its_own_table(tmp_path, capsys):
    p = tmp_path / "f.csv"; make(p, 0.5, n=20, difficulty="easy"); q = tmp_path / "g.csv"; make(q, 0.5, n=20, difficulty="hard", seed=2)
    arena.main([str(p), str(q)])
    out = capsys.readouterr().out
    assert "Difficulty: easy" in out and "Difficulty: hard" in out and "All difficulties (40 matches)" in out


def test_the_csv_header_is_the_one_the_csharp_writer_is_tested_against():
    """tests/golden/arena_header.txt is read by tools/simtests (ArenaTests) too: the C# writer and this script cannot drift apart."""
    golden = (config.REPO_DIR / "ai" / "tests" / "golden" / "arena_header.txt").read_text().strip().split(",")
    assert golden == header()
    needed = ("winner_slot", "difficulty0", "duration_s", "bloc0", "bloc1", "s0_gathered_steel", "s1_trade_profit", "s0_missions")
    assert all(c in golden for c in needed)
