using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;
using Zvezda.Lobby;

namespace Zvezda.SimTests
{
    public class RoomTests
    {
        static RoomListing Room(string id = "zv00000001", int players = 1, bool open = true, string version = null, string password = "") =>
            new RoomListing { Id = id, Name = "Test", Players = players, IsOpen = open, Version = version ?? GameInfo.Version, PasswordHash = RoomRules.PasswordHash(id, password) };

        [Fact]
        public void Room_ids_are_unique_valid_and_safe_for_the_gateway()
        {
            var rng = new Random(1);
            var ids = Enumerable.Range(0, 20000).Select(_ => RoomRules.NewRoomId(rng)).ToList();
            Assert.Equal(ids.Count, ids.Distinct().Count());
            Assert.All(ids, id => { Assert.True(RoomRules.IsValidRoomId(id)); Assert.Matches("^[A-Za-z0-9_\\-]{1,64}$", RoomRules.MatchId(id)); Assert.Equal(id, RoomRules.MatchId(id)); });
        }

        [Fact]
        public void The_gateway_match_id_is_the_rooms_id_not_what_a_player_typed()
        {
            Assert.Equal("zv9f3a1c7e", RoomRules.MatchId("zv9f3a1c7e"));
            // whatever strange text ends up as a session name, the result is something the gateway accepts
            foreach (var weird in new[] { "My Room!!", "  ", "", null, "ünïcode room ☭", new string('x', 200), "a/b\\c", "room\nname" })
            {
                var id = RoomRules.MatchId(weird);
                Assert.True(id.Length >= 1 && id.Length <= 64);
                Assert.Matches("^[A-Za-z0-9_\\-]+$", id);
            }
            Assert.NotEqual(RoomRules.MatchId("zv0000000a"), RoomRules.MatchId("zv0000000b"));          // two rooms never share a match
        }

        [Fact]
        public void Invalid_room_ids_are_refused()
        {
            foreach (var bad in new[] { null, "", "zv", "has space1", "zv9f3a1c7e!", new string('a', 33), "ünicode123" }) Assert.False(RoomRules.IsValidRoomId(bad), bad);
        }

        [Fact]
        public void Names_are_cleaned_for_display_only()
        {
            Assert.Equal("Iron Front", RoomRules.CleanName("  Iron Front  ", "x"));
            Assert.Equal("x", RoomRules.CleanName("   ", "x"));
            Assert.Equal("x", RoomRules.CleanName(null, "x"));
            Assert.Equal("ab", RoomRules.CleanName("a\u0000b\n", "x"));
            Assert.Equal(GameInfo.MaxRoomNameLength, RoomRules.CleanName(new string('z', 99), "x").Length);
            var suggestion = RoomRules.SuggestName(new Random(3));
            Assert.Equal(suggestion, RoomRules.CleanName(suggestion, "x"));
        }

        [Fact]
        public void The_lobby_name_carries_the_game_and_its_version()
        {
            Assert.StartsWith("zvezda-", GameInfo.LobbyName);
            Assert.EndsWith("v" + GameInfo.Version, GameInfo.LobbyName);
        }

        [Fact]
        public void Status_follows_open_players_and_version()
        {
            Assert.Equal(RoomStatus.Waiting, RoomRules.StatusOf(Room(players: 1)));
            Assert.Equal(RoomStatus.Full, RoomRules.StatusOf(Room(players: 2)));
            Assert.Equal(RoomStatus.InGame, RoomRules.StatusOf(Room(players: 2, open: false)));
            Assert.Equal(RoomStatus.InGame, RoomRules.StatusOf(Room(players: 1, open: false)));           // a started room stays "in game" even if someone dropped out
            Assert.Equal(RoomStatus.Incompatible, RoomRules.StatusOf(Room(version: "0")));
            Assert.Equal("in game", RoomRules.Label(RoomStatus.InGame));
            Assert.True(RoomRules.Joinable(Room(players: 1)));
            Assert.False(RoomRules.Joinable(Room(players: 2)));
            Assert.False(RoomRules.Joinable(Room(open: false)));
            Assert.False(RoomRules.Joinable(Room(version: "0")));
        }

        [Fact]
        public void The_browser_drops_foreign_hidden_and_other_version_rooms_and_sorts_waiting_first()
        {
            var rooms = new List<RoomListing>
            {
                new RoomListing { Id = "zv0000000c", Name = "C", Players = 2, IsOpen = false, Version = GameInfo.Version },       // in game
                new RoomListing { Id = "zv0000000a", Name = "B", Players = 1, Version = GameInfo.Version },                       // waiting
                new RoomListing { Id = "zv0000000b", Name = "A", Players = 2, Version = GameInfo.Version },                       // full
                new RoomListing { Id = "zv0000000d", Name = "D", Players = 1, Version = GameInfo.Version, IsVisible = false },    // hidden
                new RoomListing { Id = "zv0000000e", Name = "E", Players = 1, Version = "0" },                                    // another version of the game
                new RoomListing { Id = "someone's room", Name = "Foreign", Players = 1, Version = "" },                           // from another project
                null,
            };
            var shown = RoomRules.Browsable(rooms);
            Assert.Equal(new[] { "B", "A", "C" }, shown.Select(r => r.Name).ToArray());
        }

        [Fact]
        public void The_password_gate_accepts_only_the_right_word_and_never_stores_it_plainly()
        {
            var open = Room(password: "");
            Assert.False(open.HasPassword);
            Assert.True(RoomRules.PasswordMatches(open, "anything"));
            var locked = Room(password: "samovar");
            Assert.True(locked.HasPassword);
            Assert.True(RoomRules.PasswordMatches(locked, "samovar"));
            Assert.False(RoomRules.PasswordMatches(locked, "Samovar")); Assert.False(RoomRules.PasswordMatches(locked, "")); Assert.False(RoomRules.PasswordMatches(locked, null));
            Assert.DoesNotContain("samovar", locked.PasswordHash);
            // the same word in another room gives another hash: copying a hash from one room does not unlock a second one
            Assert.NotEqual(RoomRules.PasswordHash("zv0000000a", "samovar"), RoomRules.PasswordHash("zv0000000b", "samovar"));
            Assert.Equal("", RoomRules.PasswordHash("zv0000000a", ""));
        }

        [Fact]
        public void A_player_who_leaves_frees_the_lowest_slot_for_the_next_one()
        {
            Assert.Equal(0, RoomRules.FirstFreeSlot(new[] { false, false }));
            Assert.Equal(1, RoomRules.FirstFreeSlot(new[] { true, false }));
            Assert.Equal(0, RoomRules.FirstFreeSlot(new[] { false, true }));          // slot 0 became free: the newcomer takes it
            Assert.Equal(-1, RoomRules.FirstFreeSlot(new[] { true, true }));
        }
    }
}
