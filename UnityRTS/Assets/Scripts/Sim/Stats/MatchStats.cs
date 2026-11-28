using System;
using System.Globalization;
using System.Text;

namespace Zvezda
{
    /// <summary>
    /// What happened to each player during a match, from the host's own events (pure, so it is tested): goods gathered per resource, units trained, enemy units and
    /// buildings destroyed, buildings finished, villages taken, caravan profit, missions claimed. The bot arena writes it to a CSV for the balance summary.
    /// </summary>
    public sealed class MatchStats
    {
        public readonly int Players, Resources;
        public readonly long[,] Gathered;
        public readonly int[] Trained, Kills, Built, Villages, Claimed;
        public readonly long[] TradeProfit;

        public MatchStats(int players, int resources)
        {
            Players = players; Resources = resources;
            Gathered = new long[players, resources];
            Trained = new int[players]; Kills = new int[players]; Built = new int[players]; Villages = new int[players]; Claimed = new int[players];
            TradeProfit = new long[players];
        }

        bool Ok(int p) => p >= 0 && p < Players;
        public void Gather(int p, int resource, int amount) { if (Ok(p) && resource >= 0 && resource < Resources && amount > 0) Gathered[p, resource] += amount; }
        public void Train(int p) { if (Ok(p)) Trained[p]++; }
        public void Kill(int p) { if (Ok(p)) Kills[p]++; }
        public void Build(int p) { if (Ok(p)) Built[p]++; }
        public void Village(int p) { if (Ok(p)) Villages[p]++; }
        public void Profit(int p, int amount) { if (Ok(p) && amount > 0) TradeProfit[p] += amount; }
        public void Claim(int p) { if (Ok(p)) Claimed[p]++; }
    }

    /// <summary>One finished arena match: who played, who won and what each side did.</summary>
    public sealed class ArenaRow
    {
        public int Run, Seed;
        public string Difficulty0, Difficulty1, Bloc0, Bloc1;
        public int WinnerSlot = -1;                 // 0, 1 or -1 (nobody: the time limit)
        public string EndReason = "";               // hq_destroyed | timeout | surrender
        public double DurationS, WallS;
        public readonly MatchStats Stats;
        public readonly long[] EndStock0, EndStock1;
        public ArenaRow(MatchStats stats, long[] stock0, long[] stock1) { Stats = stats; EndStock0 = stock0; EndStock1 = stock1; }
    }

    /// <summary>The CSV of the bot arena (pure): one header, one line per match. The summary script (tools/arena_summary.py) reads exactly this.</summary>
    public static class ArenaCsv
    {
        public static string[] Header(string[] resourceIds)
        {
            var h = new System.Collections.Generic.List<string> { "run", "seed", "difficulty0", "difficulty1", "bloc0", "bloc1", "winner_slot", "winner_bloc", "end_reason", "duration_s", "wall_s" };
            foreach (string slot in new[] { "s0", "s1" })
            {
                foreach (string r in resourceIds) h.Add(slot + "_gathered_" + r);
                foreach (string r in resourceIds) h.Add(slot + "_end_" + r);
                h.Add(slot + "_trained"); h.Add(slot + "_kills"); h.Add(slot + "_built"); h.Add(slot + "_villages"); h.Add(slot + "_trade_profit"); h.Add(slot + "_missions");
            }
            return h.ToArray();
        }

        static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

        public static string Line(ArenaRow row, int resources)
        {
            var c = new System.Collections.Generic.List<string>
            {
                row.Run.ToString(CultureInfo.InvariantCulture), row.Seed.ToString(CultureInfo.InvariantCulture), row.Difficulty0, row.Difficulty1, row.Bloc0, row.Bloc1,
                row.WinnerSlot.ToString(CultureInfo.InvariantCulture), row.WinnerSlot == 0 ? row.Bloc0 : row.WinnerSlot == 1 ? row.Bloc1 : "", row.EndReason, F(row.DurationS), F(row.WallS)
            };
            for (int slot = 0; slot < 2; slot++)
            {
                var s = row.Stats; var end = slot == 0 ? row.EndStock0 : row.EndStock1;
                for (int r = 0; r < resources; r++) c.Add(s.Gathered[slot, r].ToString(CultureInfo.InvariantCulture));
                for (int r = 0; r < resources; r++) c.Add((end != null && r < end.Length ? end[r] : 0).ToString(CultureInfo.InvariantCulture));
                c.Add(s.Trained[slot].ToString(CultureInfo.InvariantCulture)); c.Add(s.Kills[slot].ToString(CultureInfo.InvariantCulture)); c.Add(s.Built[slot].ToString(CultureInfo.InvariantCulture));
                c.Add(s.Villages[slot].ToString(CultureInfo.InvariantCulture)); c.Add(s.TradeProfit[slot].ToString(CultureInfo.InvariantCulture)); c.Add(s.Claimed[slot].ToString(CultureInfo.InvariantCulture));
            }
            return string.Join(",", c);
        }

        /// <summary>The arena's plan: every difficulty, both orders of the two blocs (the slots differ in where they start), `runsPerCell` seeds each.</summary>
        public sealed class Match { public int Run, Seed; public int Bloc0, Bloc1; public string Difficulty0, Difficulty1; }

        public static System.Collections.Generic.List<Match> Plan(int blocA, int blocB, string[] difficulties, int runsPerCell, int firstSeed)
        {
            var plan = new System.Collections.Generic.List<Match>();
            int run = 0;
            for (int r = 0; r < runsPerCell; r++)
                foreach (string d in difficulties)
                {
                    plan.Add(new Match { Run = ++run, Seed = firstSeed + r, Bloc0 = blocA, Bloc1 = blocB, Difficulty0 = d, Difficulty1 = d });
                    plan.Add(new Match { Run = ++run, Seed = firstSeed + r, Bloc0 = blocB, Bloc1 = blocA, Difficulty0 = d, Difficulty1 = d });      // the same map, the blocs swap sides
                }
            return plan;
        }
    }
}
