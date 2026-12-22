namespace TeamBonk.Common
{
    /// <summary>
    /// Endless: what the enemies get on top of the game's own numbers. The game makes them many times tougher from a map's first stage to its
    /// third, and as weak as at the start again on the next map. The first map is left as the game has it. From the second on every stage
    /// starts out as tough as a third one, and each is tougher than the one before.
    /// </summary>
    public static class EndlessScaling
    {
        private const int LastOfFirstMap = 4;

        // From one long session: a duo's damage a second went from 50k at the first big boss to 280k at the second and about a million at the third.
        private const double HealthPerStage = 1.4;
        /// <summary>Less than health: a hit that kills at once is not a harder fight.</summary>
        private const double DamagePerStage = 1.1;

        // What the game lacks on a first and a second stage, late in a run. Bosses get less: they are meant to fall sooner than the big one.
        private static readonly float[] Health3 = { 160f, 8f, 1f };
        private static readonly float[] BossHealth3 = { 20f, 2f, 1f };
        private static readonly float[] Damage3 = { 1.5f, 1.2f, 1f };

        /// <param name="stage">Of the run, from 1.</param>
        /// <param name="gameStage">What the game takes the room for, from 0; 2 for a big boss.</param>
        public static float Health(int stage, int gameStage, bool boss) =>
            stage <= LastOfFirstMap ? 1f : Rise(HealthPerStage, stage) * (boss ? BossHealth3 : Health3)[gameStage];

        public static float Damage(int stage, int gameStage) =>
            stage <= LastOfFirstMap ? 1f : Rise(DamagePerStage, stage) * Damage3[gameStage];

        private static float Rise(double perStage, int stage) => (float)Math.Pow(perStage, stage - LastOfFirstMap - 1);
    }
}
