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
        public static float Health(int stage, int gameStage, bool boss, bool bigBossRoom)
        {
            if (stage <= LastOfFirstMap)
            {
                return 1f;
            }

            if (gameStage == 0)
            {
                // Does not rise: with the time of the run the game's own health on a first stage already grows that much faster.
                return !boss ? 160f : bigBossRoom ? 2f : 30f;
            }

            var rise = (float)(HealthAtFirst * Math.Pow(HealthPerStage, stage - LastOfFirstMap - 1));
            return gameStage == 1 ? rise * (boss ? 3f : 8f) : rise;
        }

        // How long a fight should take. A big boss of the first map took a team of five two minutes, and that was a good one.
        private const double BigBossSeconds = 120;
        private const double StageBossSeconds = 40;

        /// <summary>
        /// The numbers above are the same for every team, but what teams can do is not: five players with everything they picked up went from
        /// 0.2 to 2.7 million damage a second between two big bosses eight stages apart, and a pair had 0.3 at the sixteenth stage. So on top
        /// of them the next boss gets more health when this one fell fast, and less again when it took long. Only a part of the difference, so
        /// that a better build still wins faster, and never less than without this.
        /// </summary>
        /// <param name="before">What the boss of this fight had on top.</param>
        public static float KeepUp(float before, float seconds, bool bigBoss)
        {
            var step = Math.Pow((bigBoss ? BigBossSeconds : StageBossSeconds) / Math.Max(1f, seconds), 0.75);
            return (float)Math.Clamp(before * Math.Clamp(step, 0.5, 2), 1, 50);
        }

        public static float Damage(int stage, int gameStage) => stage <= LastOfFirstMap ? 1f
            : (float)Math.Pow(DamagePerStage, stage - LastOfFirstMap - 1) * (gameStage == 0 ? 1.25f : gameStage == 1 ? 1.1f : 1f);
    }
}
