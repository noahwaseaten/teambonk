namespace TeamBonk.Common
{
    /// <summary>
    /// How far a fallen player is out of their grave, from 0 to 1. Nothing happens by itself: the fallen player digs, a teammate
    /// in the ring helps, and every enemy killed in the ring gives its soul.
    /// </summary>
    public sealed class ReviveCharge
    {
        /// <summary>Well timed, about 17 seconds alone. Just hammering the button takes about twice as long, holding it a minute.</summary>
        public const float PerHit = 0.04f;
        public const float PerMiss = 0.015f;
        /// <summary>Less than a player needs, because two may arrive together.</summary>
        public const float DigSecondsLimit = 0.2f;
        /// <summary>When everybody is down every dig counts this much more.</summary>
        public const float LastStandPower = 2f;
        public const int HitsPerBonk = 4;
        public const float HelperSeconds = 8f;
        /// <summary>Every helper after the first counts for this much of one.</summary>
        public const float ExtraHelper = 0.5f;
        public const float PerKill = 0.02f;
        /// <summary>A late swarm dies by the dozen; without a limit it would make every revive instant.</summary>
        public const float KillsPerSecondLimit = 0.12f;
        private const float MaxSaved = 0.3f;
        private const float DeeperPerFall = 0.25f;
        private const float Deepest = 2f;

        private readonly float depth;
        private float saved;
        private float sinceDig = DigSecondsLimit;
        private int streak;

        /// <param name="fall">1 for the first fall of this player on this stage; every further one digs the grave deeper.</param>
        public ReviveCharge(int fall = 1) => depth = Math.Min(Deepest, 1f + (DeeperPerFall * Math.Max(0, fall - 1)));

        public float Progress { get; private set; }
        public bool IsFull => Progress >= 1f;

        /// <summary>False when it came too soon after the last one. <paramref name="bonk"/>: enough hits in a row.</summary>
        public bool Dig(bool hit, bool isLastStand, out bool bonk)
        {
            bonk = false;
            if (sinceDig < DigSecondsLimit)
            {
                return false;
            }

            sinceDig = 0f;
            streak = hit ? streak + 1 : 0;
            bonk = hit && streak % HitsPerBonk == 0;
            Add((hit ? PerHit : PerMiss) * (isLastStand ? LastStandPower : 1f));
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
            Add(fromKills + (seconds * fromHelpers));
        }

        private void Add(float amount) => Progress = Math.Min(1f, Progress + (amount / depth));

        /// <summary>The time a team has to dig somebody out once everybody is down: shorter each time in a run, and then none.</summary>
        public static float LastStandSeconds(int before) => Math.Max(0f, 10f - (2f * before));
    }
}
