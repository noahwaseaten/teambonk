namespace TeamBonk.Common
{
    /// <summary>
    /// How far a fallen player is out of their grave, from 0 to 1. A teammate in the ring charges it like a shrine, the fallen player
    /// digs, and every enemy killed in the ring gives its soul.
    /// </summary>
    public sealed class ReviveCharge
    {
        /// <summary>Alone about 20 seconds of tapping, or twice that of holding the button.</summary>
        public const float PerDig = 0.012f;
        /// <summary>Less than a hand needs, because two may arrive together.</summary>
        public const float DigSecondsLimit = 0.12f;
        /// <summary>When everybody is down every dig counts this much more.</summary>
        /// <summary>In a run.</summary>
        public const int LastStands = 3;

        public const float LastStandPower = 2.5f;
        /// <summary>A charge shrine takes 5.</summary>
        public const float HelperSeconds = 6f;
        /// <summary>Every helper after the first counts for this much of one.</summary>
        public const float ExtraHelper = 0.5f;
        public const float PerKill = 0.02f;
        /// <summary>A late swarm dies by the dozen; without a limit it would make every revive instant.</summary>
        public const float KillsPerSecondLimit = 0.12f;
        private const float MaxSaved = 0.3f;

        private float saved;
        private float sinceDig = DigSecondsLimit;

        public float Progress { get; private set; }
        public bool IsFull => Progress >= 1f;

        /// <summary>False when it came too soon after the last one.</summary>
        public bool Dig(bool isLastStand)
        {
            if (sinceDig < DigSecondsLimit)
            {
                return false;
            }

            sinceDig = 0f;
            Progress = Math.Min(1f, Progress + (PerDig * (isLastStand ? LastStandPower : 1f)));
            return true;
        }

        /// <summary>A boss killed in the ring fills it at once.</summary>
        public void Kill(bool boss)
        {
            if (boss)
            {
                Progress = 1f;
                return;
            }

            saved = Math.Min(MaxSaved, saved + PerKill);
        }

        public void Tick(float seconds, int helpers)
        {
            sinceDig += seconds;
            var fromKills = Math.Min(saved, KillsPerSecondLimit * seconds);
            saved -= fromKills;
            var fromHelpers = helpers <= 0 ? 0f : (1f + ((helpers - 1) * ExtraHelper)) / HelperSeconds;
            Progress = Math.Min(1f, Progress + fromKills + (seconds * fromHelpers));
        }

        /// <summary>The time a team has to dig somebody out once everybody is down: 10, 9 and 8 seconds in a run, then none. From
        /// nothing it takes about 7 of fast tapping, so every one of them can be won.</summary>
        public static float LastStandSeconds(int before) => before < LastStands ? 10f - before : 0f;
    }
}
