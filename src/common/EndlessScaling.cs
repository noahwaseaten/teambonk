namespace TeamBonk.Common
{
    /// <summary>
    /// Endless: what the enemies get on top of the game's own numbers. The game multiplies their health by about 50 from a map's first stage to
    /// its second and by about 15 more to the third, so what counts most is the order of the rooms (see <c>EndlessRunService</c>): the first
    /// three are a first, a second and a third stage like in any run, and the first big boss is the fourth. Up to there nothing is added.
    /// </summary>
    public static class EndlessScaling
    {
        private const int LastByGame = 5;

        // From one long session: the second big boss, on the eighth stage, took half as long as the first one had, and on the tenth two stage bosses
        // with 4.5 million each were gone in under ten seconds. With this both take about as long as the same kind did earlier.
        private const double HealthPerStage = 1.4;
        /// <summary>Less than health: a hit that kills at once is not a harder fight.</summary>
        private const double DamagePerStage = 1.1;

        // A first stage after the first big boss: the graveyard has nothing else. This makes it about a second stage.
        private const float FirstStageHealth = 20f;
        private const float FirstStageDamage = 1.5f;

        /// <param name="stage">Of the run, from 1.</param>
        /// <param name="isFirstStage">The game takes this room for the first stage of its map.</param>
        public static float Health(int stage, bool isFirstStage) =>
            (float)Math.Pow(HealthPerStage, Math.Max(0, stage - LastByGame)) * (isFirstStage && stage >= LastByGame ? FirstStageHealth : 1f);

        public static float Damage(int stage, bool isFirstStage) =>
            (float)Math.Pow(DamagePerStage, Math.Max(0, stage - LastByGame)) * (isFirstStage && stage >= LastByGame ? FirstStageDamage : 1f);
    }
}
