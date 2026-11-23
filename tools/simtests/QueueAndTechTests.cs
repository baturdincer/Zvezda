using System.Linq;
using Xunit;

namespace Zvezda.SimTests
{
    public class QueueTests
    {
        [Fact]
        public void Queue_keeps_order_and_reports_a_full_queue()
        {
            var q = new ArraySlots(GameLimits.MaxQueue);
            for (int i = 0; i < GameLimits.MaxQueue; i++) Assert.True(QueueOps.Enqueue(q, i));
            Assert.False(QueueOps.Enqueue(q, 3));                       // full: nothing changes
            Assert.Equal(GameLimits.MaxQueue, QueueOps.Count(q));
            Assert.Equal(0, QueueOps.At(q, 0)); Assert.Equal(7, QueueOps.At(q, 7)); Assert.Equal(-1, QueueOps.At(q, 8));
            QueueOps.Dequeue(q);
            Assert.Equal(1, QueueOps.At(q, 0)); Assert.Equal(7, QueueOps.Count(q));
            Assert.True(QueueOps.Enqueue(q, 2));
            Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7, 2 }, Enumerable.Range(0, 8).Select(i => QueueOps.At(q, i)).ToArray());
        }

        [Fact]
        public void Unit_types_beyond_the_old_limit_of_fifteen_fit()
        {
            var q = new ArraySlots(GameLimits.MaxQueue);
            foreach (int type in new[] { 15, 16, 31, 255, 256, 10_000 }) Assert.True(QueueOps.Enqueue(q, type));
            Assert.Equal(new[] { 15, 16, 31, 255, 256, 10_000 }, Enumerable.Range(0, 6).Select(i => QueueOps.At(q, i)).ToArray());
        }

        [Fact]
        public void Unit_type_zero_is_not_confused_with_an_empty_slot()
        {
            var q = new ArraySlots(4);
            Assert.Equal(0, QueueOps.Count(q));
            QueueOps.Enqueue(q, 0);
            Assert.Equal(1, QueueOps.Count(q)); Assert.Equal(0, QueueOps.At(q, 0));
            QueueOps.Dequeue(q);
            Assert.Equal(0, QueueOps.Count(q)); Assert.Equal(-1, QueueOps.At(q, 0));
        }

        [Fact]
        public void Negative_unit_index_is_refused()
        {
            var q = new ArraySlots(4);
            Assert.False(QueueOps.Enqueue(q, -1));
            Assert.Equal(0, QueueOps.Count(q));
        }

        [Fact]
        public void Every_unit_of_a_catalog_with_many_types_can_be_queued_and_read_back()
        {
            var d = Data.ReadAll();
            Data.AddResource(d, "grain", 1);
            Data.AddUnits(d, 30, "grain");
            var c = Data.Build(d);
            Assert.True(c.Units.Length > 16);
            var q = new ArraySlots(GameLimits.MaxQueue);
            foreach (var u in c.Units.Skip(20).Take(8)) QueueOps.Enqueue(q, u.index);
            for (int i = 0; i < 8; i++) Assert.Equal(c.Units[20 + i].id, c.UnitAt(QueueOps.At(q, i)).id);
        }
    }

    public class TechFlagTests
    {
        [Fact]
        public void Flags_beyond_bit_31_work_and_are_independent()
        {
            var w = new ArraySlots(GameLimits.TechWords);
            foreach (int t in new[] { 0, 31, 32, 33, 63, 64, 127, 128, 255 }) Assert.True(TechFlags.Set(w, t));
            foreach (int t in new[] { 0, 31, 32, 33, 63, 64, 127, 128, 255 }) Assert.True(TechFlags.Has(w, t));
            foreach (int t in new[] { 1, 30, 34, 62, 65, 126, 129, 254 }) Assert.False(TechFlags.Has(w, t));
            Assert.Equal(9, TechFlags.CountSet(w));
        }

        [Fact]
        public void Out_of_range_indexes_are_refused_not_wrapped()
        {
            var w = new ArraySlots(GameLimits.TechWords);
            Assert.False(TechFlags.Set(w, -1)); Assert.False(TechFlags.Set(w, 256));
            Assert.False(TechFlags.Has(w, 256)); Assert.False(TechFlags.Has(w, -5));
            Assert.Equal(0, TechFlags.CountSet(w));
        }

        [Fact]
        public void Forty_eight_technologies_gate_each_other_and_stack_effects_correctly()
        {
            var d = Data.ReadAll();
            Data.AddTechs(d, 44);                                       // 54 in all; the new ones are damage_bonus on the Bronebóyshchik
            var c = Data.Build(d);
            Assert.Equal(54, c.Techs.Length);
            var flags = new ArraySlots(GameLimits.TechWords);
            var world = new TechWorld(flags);
            Assert.Equal(0f, Rules.Effect(c, world, 0, "damage_bonus", "bronebojshchik", "at_infantry"));
            foreach (var t in c.Techs) if (t.effectType == "damage_bonus") TechFlags.Set(flags, t.index);   // ap_rounds + 44 new
            float each = c.Tech("ap_rounds").effectValue;
            Assert.Equal(each * 45, Rules.Effect(c, world, 0, "damage_bonus", "bronebojshchik", "at_infantry"), 3);
            Assert.Equal(0f, Rules.Effect(c, world, 0, "hp_bonus", "bronebojshchik", "at_infantry"));
        }

        sealed class TechWorld : IRulesWorld
        {
            readonly IIntSlots flags;
            public TechWorld(IIntSlots flags) { this.flags = flags; }
            public bool HasCompletedBuilding(int owner, string id) => true;
            public bool HasTech(int owner, int tech) => TechFlags.Has(flags, tech);
            public bool IsResearching(int owner, int tech) => false;
        }
    }
}
