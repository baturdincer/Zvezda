using System;

namespace Zvezda
{
    /// <summary>A colour as three 0..1 channels (Unity-free; the Unity side turns it into a Color).</summary>
    public readonly struct Rgb
    {
        public readonly float r, g, b;
        public Rgb(float r, float g, float b) { this.r = r; this.g = g; this.b = b; }

        /// <summary>"#RRGGBB" (the format of factions.json); anything else is an error, not black.</summary>
        public static Rgb FromHex(string hex)
        {
            if (hex == null || hex.Length != 7 || hex[0] != '#') throw new FormatException("colour must look like #RRGGBB, got '" + hex + "'");
            return new Rgb(Convert.ToInt32(hex.Substring(1, 2), 16) / 255f, Convert.ToInt32(hex.Substring(3, 2), 16) / 255f, Convert.ToInt32(hex.Substring(5, 2), 16) / 255f);
        }
    }

    /// <summary>Which colours a player gets, and when a match may start: bloc rules without a scene.</summary>
    public static class FactionRules
    {
        /// <summary>
        /// 0 = the bloc's own palette, 1 = its alternative palette. A player gets the alternative when a player with a
        /// lower index plays the same bloc, so two players of one bloc are still told apart. `factionOfPlayer[i]` is the
        /// faction index of player i, or -1 for an empty slot.
        /// </summary>
        public static int PaletteVariant(int[] factionOfPlayer, int player)
        {
            if (player < 0 || player >= factionOfPlayer.Length || factionOfPlayer[player] < 0) return 0;
            int earlier = 0;
            for (int i = 0; i < player; i++) if (factionOfPlayer[i] == factionOfPlayer[player]) earlier++;
            return earlier == 0 ? 0 : 1;
        }

        public static FactionPalette PaletteOf(FactionDef faction, int variant) => variant == 0 ? faction.palette : faction.altPalette;

        /// <summary>A requested bloc is only accepted when it exists.</summary>
        public static bool IsValidChoice(int index, int factionCount) => index >= 0 && index < factionCount;

        /// <summary>True when enough players are present and every present player has pressed ready.</summary>
        public static bool CanStart(bool[] present, bool[] ready, int playersNeeded)
        {
            int count = 0;
            for (int i = 0; i < present.Length; i++)
            {
                if (!present[i]) continue;
                count++;
                if (!ready[i]) return false;
            }
            return count >= playersNeeded && count > 0;
        }
    }
}
