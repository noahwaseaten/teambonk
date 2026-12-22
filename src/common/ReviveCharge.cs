namespace TeamBonk.Common
{
    /// <summary>
    /// How a fallen player's grave charges, from 0 to 1. It always fills by itself, so nobody depends on a teammate who is
    /// alone or pinned down; standing by it and killing near it only make it faster.
    /// </summary>
    public sealed class ReviveCharge
    {
        public const float AloneSeconds = 45f;
        public const float HelperSeconds = 7f;
        /// <summary>Every helper after the first counts for this much of one.</summary>
        public const float ExtraHelper = 0.5f;
        public const float PerKill = 0.02f;
        /// <summary>A late swarm dies by the dozen; without a limit it would make every revive instant.</summary>
        public const float KillsPerSecondLimit = 0.12f;
        private const float MaxSaved = 0.3f;

        private float saved;

        public float Progress { get; private set; }
        public bool IsFull => Progress >= 1f;

        /// <summary>Beating a boss next to the grave fills it at once.</summary>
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
            var fromKills = Math.Min(saved, KillsPerSecondLimit * seconds);
            saved -= fromKills;
            var fromHelpers = helpers <= 0 ? 0f : (1f + ((helpers - 1) * ExtraHelper)) / HelperSeconds;
            Progress = Math.Min(1f, Progress + fromKills + (seconds * ((1f / AloneSeconds) + fromHelpers)));
        }
    }
}
