namespace TeamBonk.Common
{
    /// <summary>
    /// Endless: what the enemies get on top of the game's own numbers. The game makes them many times tougher from a map's first stage to its
    /// third, and as weak as at the start again on the next map. The first map is left as the game has it. From the second on every stage
    /// starts out about as tough as a third one, and rises from there.
    /// </summary>
    public static class EndlessScaling
    {
        public const int LastOfFirstMap = 4;

        // All from one session of twenty stages by two players. What limits it are the big bosses: they heal 0.4% of their health a second
        // while a pylon is up. At the sixteenth stage 71 million took four minutes; this makes it 88.
        private const double HealthAtFirst = 1.25;
        private const double HealthPerStage = 1.1;
        private const double DamagePerStage = 1.06;

        /// <param name="stage">Of the run, from 1.</param>
        /// <param name="gameStage">What the game takes the room for, from 0.</param>
        /// <param name="bigBossRoom">Also the Ghost King's, which to the game is a first stage.</param>
        /// <param name="miniboss">The game makes these weaker still on a first and a second stage: a golem had 6.9 million at stage 3 and 1.8
        /// at stage 10.</param>
        public static float Health(int stage, int gameStage, bool boss, bool bigBossRoom, bool miniboss = false, bool portalBoss = false)
        {
            if (stage <= LastOfFirstMap)
            {
                return 1f;
            }

            var rise = (float)(HealthAtFirst * Math.Pow(HealthPerStage, stage - LastOfFirstMap - 1));
            var mini = miniboss ? 3f : 1f;
            if (gameStage == 0)
            {
                if (!boss)
                {
                    return Math.Max(160f, 68f * rise);
                }

                // Measured with five players: the game gave the portal's boss of stage 9 and of stage 13 the same 0.22 million, and those of the
                // stages after them 1.9 and 2. This puts every stage a little above the one before. The ghosts in the coffins and the Ghost King
                // don't need that: they had 7 and 6 times more the second time around by themselves.
                return bigBossRoom ? 2f : portalBoss ? 24f * rise : 30f * mini;
            }

            return gameStage == 1 ? rise * (boss ? 3f * mini : 8f) : rise;
        }

        // How long a fight should take. A big boss of the first map took a team of five two minutes, and that was a good one.
        private const double BigBossSeconds = 120;
        private const double PortalBossSeconds = 40;

        /// <summary>
        /// The numbers above are the same for every team, but what teams can do is not, and it grows faster the longer a run goes: at stage 14
        /// five players beat 73 million in a few seconds, and a pair needed four minutes for 71 at stage 16. So on top of them the next boss of
        /// the same kind gets more health when this one fell fast, and less again when it took long. Kept apart by kind: a big boss heals and
        /// moves, and stood for over a minute where three portal bosses fell at once.
        /// Only part of the difference, so a better build still wins faster, and with the damage the team has just shown the next fight is never
        /// longer than it should be. Never less health than without this.
        /// </summary>
        /// <param name="before">What the boss of this fight had on top.</param>
        public static float KeepUp(float before, float seconds, bool bigBoss)
        {
            var step = Math.Pow((bigBoss ? BigBossSeconds : PortalBossSeconds) / Math.Max(1f, seconds), 0.75);
            return (float)Math.Clamp(before * Math.Clamp(step, 0.4, 3), 1, 1e6);
        }

        public static float Damage(int stage, int gameStage) => stage <= LastOfFirstMap ? 1f
            : (float)Math.Pow(DamagePerStage, stage - LastOfFirstMap - 1) * (gameStage == 0 ? 1.25f : gameStage == 1 ? 1.1f : 1f);
    }
}
