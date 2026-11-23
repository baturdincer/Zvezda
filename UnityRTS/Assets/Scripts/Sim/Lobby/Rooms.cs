using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace Zvezda.Lobby
{
    /// <summary>Identity of this build on the matchmaking service. Bump the version whenever the network state layout changes.</summary>
    public static class GameInfo
    {
        public const string Version = "6";
        /// <summary>
        /// The custom lobby this game lists its rooms in. Games that share a Photon App Id (a whole class, say) each get their
        /// own lobby by name, so rooms of other projects never show up here - and ours never show up there.
        /// </summary>
        public static string LobbyName => "zvezda-lobby-v" + Version;
        public const int MaxRoomNameLength = 24;
        public const int MaxPlayers = 2;
    }

    public enum RoomStatus { Waiting, Full, InGame, Incompatible }

    /// <summary>What the room browser knows about one room, taken from the matchmaking service's session list.</summary>
    public sealed class RoomListing
    {
        public string Id = "";               // unique, generated: also the Fusion session name and the AI gateway's match id
        public string Name = "";             // what the host typed: display only
        public string Region = "";
        public int Players, MaxPlayers = GameInfo.MaxPlayers;
        public bool IsOpen = true, IsVisible = true;
        public string PasswordHash = "";     // empty = no password
        public int MapSize, Seed;
        public string Version = "";          // GameInfo.Version of the host; empty for rooms that did not come from this game

        public bool HasPassword => !string.IsNullOrEmpty(PasswordHash);
    }

    /// <summary>Room identity, listing and the password "gate", without any network type. Tested in tools/simtests.</summary>
    public static class RoomRules
    {
        static readonly string[] Adjectives = { "Iron", "Red", "Frozen", "Steel", "Northern", "Grey", "Brass", "Heavy", "Silent", "Distant" };
        static readonly string[] Nouns = { "Front", "Foundry", "Steppe", "Railway", "Harbour", "Plan", "Bastion", "Quarter", "Bridge", "Sector" };

        /// <summary>A unique room id such as "zv9f3a1c7e": letters and digits only, so it is safe as a Fusion session name and as a gateway match id.</summary>
        public static string NewRoomId(Random rng)
        {
            var bytes = new byte[5];
            rng.NextBytes(bytes);
            var sb = new StringBuilder("zv");
            foreach (byte b in bytes) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        public static bool IsValidRoomId(string id)
        {
            if (id == null || id.Length < 6 || id.Length > 32) return false;
            foreach (char c in id) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z'))) return false;
            return true;
        }

        /// <summary>The id the AI gateway uses to pair the players of a match: the room's own id, cleaned so the gateway accepts it (letters, digits, _ and -; at most 64).</summary>
        public static string MatchId(string roomId)
        {
            var sb = new StringBuilder();
            foreach (char c in roomId ?? "")
                if ((char.IsLetterOrDigit(c) && c < 128) || c == '_' || c == '-') sb.Append(c);
            if (sb.Length == 0) sb.Append("match");
            return sb.Length > 64 ? sb.ToString(0, 64) : sb.ToString();
        }

        /// <summary>A room name for display: trimmed, control characters removed, at most 24 characters; the fallback if nothing is left.</summary>
        public static string CleanName(string raw, string fallback)
        {
            var sb = new StringBuilder();
            foreach (char c in (raw ?? "").Trim())
            {
                if (char.IsControl(c)) continue;
                sb.Append(c);
                if (sb.Length >= GameInfo.MaxRoomNameLength) break;
            }
            var name = sb.ToString().Trim();
            return name.Length > 0 ? name : fallback;
        }

        public static string SuggestName(Random rng) => Adjectives[rng.Next(Adjectives.Length)] + " " + Nouns[rng.Next(Nouns.Length)];

        public static RoomStatus StatusOf(RoomListing r)
        {
            if (r.Version != GameInfo.Version) return RoomStatus.Incompatible;
            if (!r.IsOpen) return RoomStatus.InGame;
            if (r.Players >= r.MaxPlayers) return RoomStatus.Full;
            return RoomStatus.Waiting;
        }

        public static string Label(RoomStatus s) => s == RoomStatus.Waiting ? "waiting" : s == RoomStatus.Full ? "full" : s == RoomStatus.InGame ? "in game" : "other version";

        public static bool Joinable(RoomListing r) => StatusOf(r) == RoomStatus.Waiting;

        /// <summary>
        /// Rooms to show: only invisible rooms and rooms that did not come from this game (no id or no version) are dropped; rooms
        /// of another version stay out too, since their network state would not match. Waiting rooms first, then full, then in game.
        /// </summary>
        public static List<RoomListing> Browsable(IEnumerable<RoomListing> all)
        {
            var list = new List<RoomListing>();
            foreach (var r in all)
                if (r != null && r.IsVisible && IsValidRoomId(r.Id) && r.Version == GameInfo.Version) list.Add(r);
            list.Sort((a, b) =>
            {
                int c = ((int)StatusOf(a)).CompareTo((int)StatusOf(b));
                return c != 0 ? c : string.CompareOrdinal(a.Name, b.Name);
            });
            return list;
        }

        // ---- the password: a polite door, not security ---------------------------------------------------------
        // The hash travels in the room's public properties; anyone who reads the session list can see it. The check is made by
        // the joining client. It keeps friends out of a room, nothing more - the room list says so.
        public static string PasswordHash(string roomId, string password)
        {
            if (string.IsNullOrEmpty(password)) return "";
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(roomId + ":" + password));
                var sb = new StringBuilder();
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString().Substring(0, 24);
            }
        }

        public static bool PasswordMatches(RoomListing room, string typed) =>
            !room.HasPassword || PasswordHash(room.Id, typed ?? "") == room.PasswordHash;

        /// <summary>The lowest player slot not in use (a player who left frees theirs), or -1 when the room is full.</summary>
        public static int FirstFreeSlot(bool[] used)
        {
            for (int i = 0; i < used.Length; i++) if (!used[i]) return i;
            return -1;
        }
    }
}
