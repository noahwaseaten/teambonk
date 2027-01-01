using System;

namespace TeamBonk.Common
{
    /// <summary>
    /// How the Team Bonk fills up and how hard it hits. Only the host counts. Real runs make 2 to 3 kills a second for each player, and
    /// twice that late in the run: about a minute and a half for one at first, and never less than 80 seconds.
    /// </summary>
    public sealed class BonkMeter
    {
        public const float CallSeconds = 5f;

        /// <summary>After it, every enemy takes this much more from everyone. What makes it worth keeping for a boss.</summary>
        public const float WeakSeconds = 8f;
        public const float WeakFactor = 1.5f;

        private const float KillsPerPlayer = 240f;
        private const float MostPerPlayerAndSecond = 3f;

        private float waiting;

        /// <summary>1: ready.</summary>
        public float Charge { get; private set; }

        public bool IsReady => Charge >= 1f;

        public void OnKill(bool isElite) => waiting += isElite ? 5f : 1f;

        /// <summary>What goes over the limit is lost, so a Nuke does not fill it.</summary>
        public void Tick(float seconds, int players)
        {
            players = Math.Max(1, players);
            var counted = Math.Min(waiting, MostPerPlayerAndSecond * players * seconds);
            waiting = Math.Min(waiting - counted, MostPerPlayerAndSecond * players);
            Charge = Math.Min(1f, Charge + (counted / (KillsPerPlayer * players)));
        }

        public void Empty() => Charge = waiting = 0f;

        public void Fill() => Charge = 1f;

        /// <summary>In metres around everybody who joined.</summary>
        public static float Radius(int joined) => 20f + (5f * Math.Clamp(joined, 1, 4));

        /// <summary>How much of an enemy's full health it takes. Bosses and elites are there to be fought.</summary>
        public static float Share(int joined, bool isElite, bool isBoss)
        {
            joined = Math.Clamp(joined, 1, 4);
            return isBoss ? 0.04f * joined : isElite ? 0.25f * joined : 1f;
        }
    }
}
