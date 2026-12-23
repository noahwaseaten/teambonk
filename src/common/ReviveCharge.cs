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
        /// <summary>Everybody digs for the same one then. What every digger after the first adds: together they are faster, but not twice as fast.</summary>
        public const float ExtraDigger = 0.4f;
        /// <summary>A charge shrine takes 5.</summary>
        public const float HelperSeconds = 6f;
        /// <summary>Every helper after the first counts for this much of one.</summary>
        public const float ExtraHelper = 0.5f;
        public const float PerKill = 0.02f;
        /// <summary>A late swarm dies by the dozen; without a limit it would make every revive instant.</summary>
        public const float KillsPerSecondLimit = 0.12f;
        private const float MaxSaved = 0.3f;

        /// <summary>A shrine takes 5 seconds; twice as fast is a grave in 3.</summary>
        public const float MaxSpeed = 2f;

        private float saved;
        private float sinceDig = DigSecondsLimit;

        public float Progress { get; private set; }
        public bool IsFull => Progress >= 1f;

        /// <summary>False when it came too soon after the last one.</summary>
        /// <param name="speed">Does not count in a last stand, which can be won without.</param>
        /// <param name="into">Whom it helps, in a last stand: how fast one can dig is still this player's own limit.</param>
        /// <param name="diggers">How many are down.</param>
        public bool Dig(bool isLastStand, float speed = 1f, ReviveCharge? into = null, int diggers = 1)
        {
            if (sinceDig < DigSecondsLimit)
            {
                return false;
            }

            sinceDig = 0f;
            var power = isLastStand ? LastStandPower * (1f + ((diggers - 1) * ExtraDigger)) / diggers : speed;
            into ??= this;
            into.Progress = Math.Min(1f, into.Progress + (PerDig * power));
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

        /// <param name="speed">Of the fastest helper.</param>
        public void Tick(float seconds, int helpers, float speed = 1f)
        {
            sinceDig += seconds;
            var fromKills = Math.Min(saved, KillsPerSecondLimit * seconds);
            saved -= fromKills;
            var fromHelpers = helpers <= 0 ? 0f : speed * (1f + ((helpers - 1) * ExtraHelper)) / HelperSeconds;
            Progress = Math.Min(1f, Progress + fromKills + (seconds * fromHelpers));
        }

        /// <summary>It comes from other machines, too.</summary>
        public static float LimitSpeed(float speed) => float.IsFinite(speed) ? Math.Clamp(speed, 1f, MaxSpeed) : 1f;

        /// <summary>The time a team has to dig somebody out once everybody is down: 10 and 9 seconds in a run, then none. From
        /// nothing it takes about 7 of fast tapping, so every one of them can be won.</summary>
        public static float LastStandSeconds(int before) => before < LastStands ? 10f - before : 0f;
    }
}
