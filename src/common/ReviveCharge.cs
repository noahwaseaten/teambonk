namespace TeamBonk.Common
{
    /// <summary>
    /// How far a fallen player is out of their grave, from 0 to 1. Nothing happens by itself: the fallen player digs, a teammate
    /// in the ring helps, and every enemy killed in the ring gives its soul.
    /// </summary>
    public sealed class ReviveCharge
    {
        /// <summary>40 digs: 24 seconds of tapping, 44 of holding the button, for a player nobody can help.</summary>
        public const float PerDig = 0.025f;
        /// <summary>Less than a player needs, because two may arrive together.</summary>
        public const float DigSecondsLimit = 0.3f;
        public const float HelperSeconds = 7f;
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
        public bool Dig()
        {
            if (sinceDig < DigSecondsLimit)
            {
                return false;
            }

            sinceDig = 0f;
            Progress = Math.Min(1f, Progress + PerDig);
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
    }
}
