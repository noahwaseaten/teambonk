using System.Collections.Generic;
using System.Linq;

namespace TeamBonk.Common
{
    /// <summary>
    /// Rolls that come out the same for every player, without a message: everyone has the session's seed and counts their own
    /// rewards. Each option gets a place in a queue that is the same for all; who cannot take the first one takes the next.
    /// So equal builds see equal offers, and offers drift apart exactly as far as the builds do.
    /// </summary>
    public sealed class SharedRoll
    {
        private readonly Dictionary<int, int> counts = new();

        public void Reset() => counts.Clear();

        public int Count(int kind) => counts.GetValueOrDefault(kind);

        /// <summary>For a player who is behind the team, after coming back into the run for example. Never backwards.</summary>
        public bool CatchUp(int kind, int count)
        {
            var isBehind = count > Count(kind);
            if (isBehind)
            {
                counts[kind] = count;
            }

            return isBehind;
        }

        /// <summary>The seed of the next reward of this kind: everybody's third chest has the same one.</summary>
        public int Next(int session, int kind)
        {
            counts.TryGetValue(kind, out var count);
            counts[kind] = count + 1;
            return Mix(Mix(session, kind), count);
        }

        /// <summary>The options in the order they come up for this seed. What is missing from the list does not move the others.</summary>
        public static List<int> Queue(int seed, IEnumerable<int> options) =>
            options.Distinct().OrderBy(option => (uint)Mix(seed, option)).ThenBy(option => option).ToList();

        /// <summary>Between 0 and 1, the same for everyone.</summary>
        public static double Fraction(int seed, int what) => (uint)Mix(seed, what) / (double)uint.MaxValue;

        /// <summary>Not HashCode.Combine: that one differs from process to process.</summary>
        public static int Mix(int a, int b)
        {
            unchecked
            {
                var h = ((uint)a * 0x9E3779B1u) ^ ((uint)b + 0x7F4A7C15u);
                h = (h ^ (h >> 16)) * 0x85EBCA6Bu;
                h = (h ^ (h >> 13)) * 0xC2B2AE35u;
                return (int)(h ^ (h >> 16));
            }
        }
    }
}
