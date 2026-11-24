using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Zvezda
{
    public enum CommandKind { Move = 1, AttackMove = 2, Attack = 3, Gather = 4, Build = 5, AssistBuild = 6, Train = 7, Research = 8, Stop = 9, Repair = 10, Heal = 11, Capture = 12, Demolish = 13, Tribute = 14, MarketTrade = 15, StartRoute = 16, ActivateMission = 17, ClaimMission = 18 }

    /// <summary>
    /// A gameplay request from a player to the host. Compact text encoding so one RPC stays well
    /// under Fusion's RPC payload limit; large selections are split with <see cref="Split"/>.
    ///
    ///   Move/AttackMove: X,Z + Ids          Attack: A=target id + Ids       Gather: A=node id + Ids
    ///   Build: A=building type, X,Z + Ids   AssistBuild: A=site id + Ids
    ///   Train: A=building id, B=unit type, C=count      Research: A=building id, B=tech      Stop: Ids
    ///   Repair/Heal/Capture: A=target id + Ids (units that can)      Demolish: A=building id
    ///   Tribute: A=village id + Ids (units; one of them must stand next to the village)
    ///   MarketTrade: A=resource index, B=1 buy / 2 sell, C=lots (trade.json lotSize units each)
    ///   StartRoute: A=trade colony id, B=resource index, C=lots per caravan, X=1 to repeat the trip + Ids (caravans)
    ///   ActivateMission / ClaimMission: A=mission index in the player's own bloc tree
    ///   (Aura is passive and has no command.)
    /// </summary>
    public struct GameCommand
    {
        public const int MaxIds = 20;

        public CommandKind Kind;
        public int A, B, C;
        public float X, Z;
        public int[] Ids;

        public string Encode()
        {
            var sb = new StringBuilder(96);
            sb.Append((int)Kind).Append('|').Append(A).Append('|').Append(B).Append('|').Append(C).Append('|')
              .Append(X.ToString("F1", CultureInfo.InvariantCulture)).Append('|')
              .Append(Z.ToString("F1", CultureInfo.InvariantCulture)).Append('|');
            if (Ids != null)
                for (int i = 0; i < Ids.Length; i++) { if (i > 0) sb.Append(','); sb.Append(Ids[i]); }
            return sb.ToString();
        }

        /// <summary>Strict parser: anything unexpected is rejected rather than guessed.</summary>
        public static bool TryDecode(string payload, out GameCommand cmd)
        {
            cmd = default;
            if (string.IsNullOrEmpty(payload) || payload.Length > 400) return false;
            var parts = payload.Split('|');
            if (parts.Length != 7) return false;
            if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int kind)) return false;
            if (kind < (int)CommandKind.Move || kind > (int)CommandKind.ClaimMission) return false;
            cmd.Kind = (CommandKind)kind;
            if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out cmd.A)) return false;
            if (!int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out cmd.B)) return false;
            if (!int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out cmd.C)) return false;
            if (!float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out cmd.X)) return false;
            if (!float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out cmd.Z)) return false;
            if (float.IsNaN(cmd.X) || float.IsNaN(cmd.Z) || float.IsInfinity(cmd.X) || float.IsInfinity(cmd.Z)) return false;
            if (parts[6].Length == 0) { cmd.Ids = new int[0]; return true; }
            var idParts = parts[6].Split(',');
            if (idParts.Length > MaxIds) return false;
            cmd.Ids = new int[idParts.Length];
            for (int i = 0; i < idParts.Length; i++)
                if (!int.TryParse(idParts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out cmd.Ids[i]) || cmd.Ids[i] <= 0)
                    return false;
            return true;
        }

        /// <summary>Splits a command with many unit ids into several commands of at most MaxIds each.</summary>
        public static List<GameCommand> Split(GameCommand template, IList<int> ids)
        {
            var result = new List<GameCommand>();
            for (int start = 0; start < ids.Count; start += MaxIds)
            {
                int n = System.Math.Min(MaxIds, ids.Count - start);
                var chunk = new int[n];
                for (int i = 0; i < n; i++) chunk[i] = ids[start + i];
                var c = template; c.Ids = chunk;
                // keep formations of later chunks from stacking on the first one
                if (template.Kind == CommandKind.Move || template.Kind == CommandKind.AttackMove) c.C = start;
                result.Add(c);
            }
            return result;
        }
    }
}
