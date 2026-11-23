namespace Zvezda
{
    /// <summary>
    /// A fixed run of integers: what a Fusion NetworkArray&lt;int&gt; offers. The game stores the production queue and the
    /// researched-technology flags in such arrays; this interface lets the logic that works on them be tested without
    /// Unity or Fusion (see ArraySlots in tools/simtests, and NetSlots in the Unity code).
    /// </summary>
    public interface IIntSlots
    {
        int Length { get; }
        int this[int index] { get; set; }
    }

    /// <summary>
    /// The production queue of a building: slot 0 is in production, a slot holds (unit type index + 1), 0 is empty.
    /// Any number of unit types fits; the capacity is the length of the slots (GameLimits.MaxQueue in the game).
    /// </summary>
    public static class QueueOps
    {
        public static int Count<T>(T slots) where T : IIntSlots
        {
            int n = 0;
            while (n < slots.Length && slots[n] != 0) n++;
            return n;
        }

        /// <summary>The unit type index at queue position i (0 = in production), or -1.</summary>
        public static int At<T>(T slots, int i) where T : IIntSlots => i < 0 || i >= slots.Length ? -1 : slots[i] - 1;

        public static bool Enqueue<T>(T slots, int unitIndex) where T : IIntSlots
        {
            int n = Count(slots);
            if (n >= slots.Length || unitIndex < 0) return false;
            slots[n] = unitIndex + 1;
            return true;
        }

        public static void Dequeue<T>(T slots) where T : IIntSlots
        {
            for (int i = 0; i + 1 < slots.Length; i++) slots[i] = slots[i + 1];
            if (slots.Length > 0) slots[slots.Length - 1] = 0;
        }
    }

    /// <summary>Researched-technology flags as a bit set over 32-bit words (8 words = 256 technologies in the game).</summary>
    public static class TechFlags
    {
        public static bool Has<T>(T words, int tech) where T : IIntSlots
        {
            if (tech < 0 || tech >= words.Length * 32) return false;
            return (words[tech >> 5] & (1 << (tech & 31))) != 0;
        }

        /// <summary>Returns false (and changes nothing) when the index does not fit.</summary>
        public static bool Set<T>(T words, int tech) where T : IIntSlots
        {
            if (tech < 0 || tech >= words.Length * 32) return false;
            words[tech >> 5] |= 1 << (tech & 31);
            return true;
        }

        public static int CountSet<T>(T words) where T : IIntSlots
        {
            int n = 0;
            for (int i = 0; i < words.Length; i++) { uint w = (uint)words[i]; while (w != 0) { n += (int)(w & 1); w >>= 1; } }
            return n;
        }
    }
}
