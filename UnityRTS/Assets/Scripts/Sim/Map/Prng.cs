using System;

namespace Zvezda
{
    /// <summary>
    /// A small deterministic random number generator (SplitMix64) of our own. The map must come out the same on every machine and in every
    /// Unity version, so neither UnityEngine.Random nor System.Random (whose sequence is not guaranteed across runtimes) is used.
    /// Integer arithmetic only; the float helpers divide an integer by a power of two, which is exact.
    /// </summary>
    public sealed class Prng
    {
        ulong state;

        public Prng(long seed) { state = unchecked((ulong)seed * 0x9E3779B97F4A7C15UL + 0x1234ABCD5678EF01UL); Next(); }

        /// <summary>An independent stream for one stage of the generator: changing one stage never changes another.</summary>
        public static Prng Stage(long seed, int stage) => new Prng(unchecked(seed ^ (stage * 0x2545F4914F6CDD1DL)));

        public ulong NextU64()
        {
            unchecked
            {
                state += 0x9E3779B97F4A7C15UL;
                ulong z = state;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        public int Next() => (int)(NextU64() >> 33);                                  // 0 .. 2^31-1

        /// <summary>0 .. n-1 (n must be positive).</summary>
        public int Next(int n) => n <= 1 ? 0 : (int)(NextU64() % (ulong)n);

        /// <summary>lo .. hi inclusive.</summary>
        public int Range(int lo, int hi) => hi <= lo ? lo : lo + Next(hi - lo + 1);

        /// <summary>0 .. just below 1, in steps of 2^-24.</summary>
        public float Float() => (NextU64() >> 40) / 16777216f;

        public float Range(float lo, float hi) => lo + (hi - lo) * Float();
    }
}
