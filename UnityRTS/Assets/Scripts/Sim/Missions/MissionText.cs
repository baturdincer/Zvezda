using System.Collections.Generic;

namespace Zvezda
{
    /// <summary>Plain-language lines for a mission (pure, so the screen and the tests say the same thing).</summary>
    public static class MissionText
    {
        static string Name(GameCatalog c, string id)
        {
            var u = c.Unit(id); if (u != null) return u.name;
            var b = c.Building(id); if (b != null) return b.name;
            var t = c.Tech(id); if (t != null) return t.name;
            var z = c.Zone(id); if (z != null) return z.name;
            return id.Replace('_', ' ');
        }

        public static string Objective(GameCatalog c, MissionDef m, FactionDef faction)
        {
            var o = m.objective;
            string target = o.target == "any" ? "" : Name(c, o.target);
            string money = c.ResourceName(TradeRules.CurrencyIndex(c), faction);
            switch (o.type)
            {
                case "build": return "Build " + o.count + " x " + target;
                case "own": return o.target == "village" ? "Own " + o.count + " villages at once" : o.target == "army" ? "Have an army of " + o.count + " units" : o.target == "population" ? "Reach a population of " + o.count : "Own " + o.count + " x " + target;
                case "train": return "Train " + o.count + " x " + (o.target == "any" ? "units" : target);
                case "gather_total": return "Gather " + o.count + " " + o.target.Replace('_', ' ');
                case "capture_village": return "Take " + o.count + " village(s) by paying the tribute";
                case "trade_profit": return "Earn " + o.count + " " + money + " of profit from caravan trips";
                case "kill": return "Destroy " + o.count + " enemy " + (o.target == "any" ? "units or buildings" : target);
                case "hold_zone": return "Hold " + target + " with your army for " + o.count + " seconds";
                case "survive": return "Survive " + o.count + " seconds";
                case "research": return o.target == "any" ? "Finish a research" : "Research " + target;
            }
            return o.type;
        }

        public static string Reward(GameCatalog c, MissionDef m, FactionDef faction)
        {
            var parts = new List<string>();
            if (!m.RewardSet.IsFree) parts.Add(c.Describe(m.RewardSet, faction));
            foreach (var u in m.reward.unlock) parts.Add(Name(c, u) + " (free technology)");
            foreach (var mod in m.reward.modifiers)
            {
                string pct = "+" + (int)System.Math.Round(mod.effectValue * 100f) + "%";
                switch (mod.effectType)
                {
                    case "hp_bonus": parts.Add(pct + " hit points to " + Targets(c, mod.effectTarget)); break;
                    case "damage_bonus": parts.Add(pct + " damage of " + Targets(c, mod.effectTarget)); break;
                    case "gather_rate": parts.Add(pct + " gathering speed of " + Targets(c, mod.effectTarget)); break;
                    case "trade_bonus": parts.Add(pct + " pay for caravan deliveries"); break;
                }
            }
            return string.Join("; ", parts);
        }

        static string Targets(GameCatalog c, string list)
        {
            var names = new List<string>();
            foreach (var t in list.Split(',')) names.Add(Name(c, t));
            return string.Join(", ", names);
        }

        public static string Penalty(GameCatalog c, MissionDef m, FactionDef faction) => m.PenaltySet.IsFree ? "" : c.Describe(m.PenaltySet, faction);
    }
}
