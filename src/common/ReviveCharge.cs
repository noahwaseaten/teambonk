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
        /// <summary>In a run.</summary>
        public const int LastStands = 2;

        /// <summary>When everybody is down every dig counts this much more.</summary>
        public const float LastStandPower = 2.5f;
        /// <summary>A charge shrine takes 5.</summary>
        public const float HelperSeconds = 6f;
        public const float PerKill = 0.02f;
        /// <summary>A late swarm dies by the dozen; without a limit it would make every revive instant.</summary>
        public const float KillsPerSecondLimit = 0.12f;
        private const float MaxSaved = 0.3f;

        /// <summary>A shrine takes 5 seconds; twice as fast is a grave in 3.</summary>
        public const float MaxSpeed = 2f;

        /// <summary>In the final swarm each further revive of the same player takes a third longer.</summary>
        public static float SwarmEffort(int timesBack) => 1f + (Math.Clamp(timesBack, 0, 9) / 3f);

        /// <summary>In the final swarm there is no freeze to run away in, so the first time gets the usual 5 seconds. Then 4, then 3.</summary>
        public static float SwarmProtectionSeconds(int timesBack) => Math.Clamp(6f - timesBack, 3f, 5f);

        private float saved;
        private float sinceDig = DigSecondsLimit;

        public float Progress { get; private set; }
        public bool IsFull => Progress >= 1f;

        /// <summary>How many times longer than usual it takes. Not in a last stand, which has to stay possible.</summary>
        public float Effort { get; set; } = 1f;

        /// <summary>False when it came too soon after the last one.</summary>
        /// <param name="speed">Does not count in a last stand, which can be won without.</param>
        public bool Dig(bool isLastStand, float speed = 1f)
        {
            if (sinceDig < DigSecondsLimit)
            {
                return false;
            }

            sinceDig = 0f;
            Progress = Math.Min(1f, Progress + (PerDig * (isLastStand ? LastStandPower : speed / Effort)));
            return true;
        }

        /// <summary>A boss killed in the ring fills it at once, if it does not take longer than usual.</summary>
        public void Kill(bool boss)
        {
            if (boss)
            {
                Progress = Math.Min(1f, Progress + (1f / Effort));
                return;
            }

            saved = Math.Min(MaxSaved, saved + PerKill);
        }

        /// <param name="speed">Of the fastest helper.</param>
        public void Tick(float seconds, int helpers, float speed = 1f)
        {
            sinceDig += seconds;
            var fromKills = Math.Min(saved, KillsPerSecondLimit * seconds);
            saved -= fromKills;
            var fromHelpers = Math.Max(0, helpers) * speed / HelperSeconds;
            Progress = Math.Min(1f, Progress + ((fromKills + (seconds * fromHelpers)) / Effort));
        }

        /// <summary>The longer the run, the faster everybody is, and the harder it gets to stay in a small ring.</summary>
        public static float RingRadius(float runSeconds) =>
            10f + (float.IsFinite(runSeconds) ? 4f * Math.Clamp(runSeconds / 900f, 0f, 1f) : 0f);

        /// <summary>It comes from other machines, too.</summary>
        public static float LimitSpeed(float speed) => float.IsFinite(speed) ? Math.Clamp(speed, 1f, MaxSpeed) : 1f;

        /// <summary>The time a team has to dig somebody out once everybody is down: 10 and 9 seconds in a run, then none. From
        /// nothing it takes about 7 of fast tapping, so every one of them can be won.</summary>
        public static float LastStandSeconds(int before) => before < LastStands ? 10f - before : 0f;
    }
}
