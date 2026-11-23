using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Xunit;

namespace Zvezda.SimTests
{
    public class FactionTests
    {
        static readonly GameCatalog Catalog = Data.Real();

        [Fact]
        public void The_shipped_data_has_an_eastern_and_a_western_bloc()
        {
            Assert.Equal(new[] { "east", "west" }, Catalog.Factions.Select(f => f.id).ToArray());
            Assert.Equal("Eastern Bloc", Catalog.Faction("east").name);
            Assert.Equal("WEST", Catalog.Faction("west").shortName);
            Assert.Equal(1, Catalog.FactionIndex("west"));
            Assert.Equal(-1, Catalog.FactionIndex("atlantis"));
            Assert.Null(Catalog.FactionAt(7));
        }

        [Fact]
        public void A_bloc_starts_from_its_own_data()
        {
            foreach (var f in Catalog.Factions)
            {
                var capital = Catalog.Building(f.capitalBuilding);
                Assert.False(capital.buildable);
                Assert.True(Catalog.Unit(f.workerUnit).IsWorker);
                Assert.Equal(4, f.start.units.Where(u => u.id == f.workerUnit).Sum(u => u.count));   // what map.startingWorkers used to say
            }
        }

        [Fact]
        public void A_catalog_with_a_broken_faction_is_refused()
        {
            var d = Data.ReadAll();
            d.Factions["factions"][0]["capitalBuilding"] = "nowhere";
            Assert.Contains("nowhere", Assert.Throws<InvalidOperationException>(() => Data.Build(d)).Message);
            d = Data.ReadAll();
            d.Factions["factions"][1]["start"]["units"][0]["id"] = "ghost";
            Assert.Contains("ghost", Assert.Throws<InvalidOperationException>(() => Data.Build(d)).Message);
        }

        [Fact]
        public void A_third_bloc_needs_no_code()
        {
            var d = Data.ReadAll();
            var extra = JsonNode.Parse(d.Factions["factions"][0].ToJsonString()).AsObject();
            extra["id"] = "north"; extra["name"] = "Northern League";
            d.Factions["factions"].AsArray().Add(extra);
            var c = Data.Build(d);
            Assert.Equal(3, c.Factions.Length);
            Assert.Equal("Northern League", c.FactionAt(2).name);
        }

        [Fact]
        public void Colours_parse_from_hex_and_bad_ones_are_errors()
        {
            var c = Rgb.FromHex("#FF8000");
            Assert.Equal(1f, c.r); Assert.Equal(128 / 255f, c.g, 4); Assert.Equal(0f, c.b);
            foreach (var bad in new[] { "FF8000", "#FF80", "#GG0000", null, "" }) Assert.Throws<FormatException>(() => Rgb.FromHex(bad));
            foreach (var f in Catalog.Factions)
                foreach (var p in new[] { f.palette, f.altPalette }) { Rgb.FromHex(p.primary); Rgb.FromHex(p.secondary); Rgb.FromHex(p.accent); }
        }

        [Fact]
        public void Two_players_of_the_same_bloc_get_different_palettes()
        {
            // east vs west: both keep their own palette
            Assert.Equal(0, FactionRules.PaletteVariant(new[] { 0, 1 }, 0));
            Assert.Equal(0, FactionRules.PaletteVariant(new[] { 0, 1 }, 1));
            // east vs east: the second one gets the alternative
            Assert.Equal(0, FactionRules.PaletteVariant(new[] { 0, 0 }, 0));
            Assert.Equal(1, FactionRules.PaletteVariant(new[] { 0, 0 }, 1));
            // an empty slot in between changes nothing; an unknown player gets the plain palette
            Assert.Equal(1, FactionRules.PaletteVariant(new[] { 1, -1, 1 }, 2));
            Assert.Equal(0, FactionRules.PaletteVariant(new[] { -1, 0 }, 1));
            Assert.Equal(0, FactionRules.PaletteVariant(new[] { 0, 0 }, 5));
        }

        [Fact]
        public void The_colours_of_a_same_bloc_match_are_distinguishable()
        {
            foreach (var f in Catalog.Factions)
            {
                var a = Rgb.FromHex(FactionRules.PaletteOf(f, 0).primary); var b = Rgb.FromHex(FactionRules.PaletteOf(f, 1).primary);
                float distance = Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b);
                Assert.True(distance > 0.5f, f.id + " palettes are too close: " + distance);
            }
        }

        [Fact]
        public void A_bloc_choice_is_only_valid_when_the_bloc_exists()
        {
            Assert.True(FactionRules.IsValidChoice(0, 2)); Assert.True(FactionRules.IsValidChoice(1, 2));
            Assert.False(FactionRules.IsValidChoice(2, 2)); Assert.False(FactionRules.IsValidChoice(-1, 2));
        }

        [Fact]
        public void The_match_starts_only_when_enough_players_are_present_and_all_are_ready()
        {
            Assert.False(FactionRules.CanStart(new[] { true, false }, new[] { true, false }, 2));          // one player: wait for the second
            Assert.False(FactionRules.CanStart(new[] { true, true }, new[] { true, false }, 2));           // second not ready
            Assert.True(FactionRules.CanStart(new[] { true, true }, new[] { true, true }, 2));
            Assert.False(FactionRules.CanStart(new[] { false, false }, new[] { false, false }, 2));
            Assert.True(FactionRules.CanStart(new[] { true, false, true, false }, new[] { true, false, true, false }, 2));  // gaps are not players
            Assert.False(FactionRules.CanStart(new[] { true, true, true }, new[] { true, true, false }, 3));
        }

        [Fact]
        public void No_text_calls_a_side_red_or_blue_collective()
        {
            var scripts = Path.GetFullPath(Path.Combine(Data.Dir, "../../Scripts"));
            var offenders = Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories)
                .SelectMany(f => File.ReadAllLines(f).Select((l, i) => (f, l, i)))
                .Where(t => System.Text.RegularExpressions.Regex.IsMatch(t.l, @"\b(Red|Blue|Green|Gold|Violet|Teal|Orange|White) Collective\b|player [12] - (Red|Blue)"))
                .Select(t => t.f + ":" + (t.i + 1)).ToList();
            Assert.Empty(offenders);
        }
    }
}
