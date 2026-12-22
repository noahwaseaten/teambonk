namespace TeamBonk.Common
{
    /// <summary>
    /// Endless: every room is the next stage of the run. The game only knows a room's place in its own map, so to it the fifth room can be
    /// a first stage again, and it makes enemies as weak as there. This adds the stages that are missing.
    /// </summary>
    public static class EndlessScaling
    {
        // From one long session: a duo's damage a second was 50k at the first big boss and 280k at the second, 1.5 times per room, while the
        // game gave the second hardly more health. The same boss then takes about as long as the first time.
        private const double HealthPerStage = 1.5;
        /// <summary>Less than health: a hit that kills at once is not a harder fight.</summary>
        private const double DamagePerStage = 1.2;

        /// <param name="roomsBefore">Rooms the team has left behind in this run.</param>
        /// <param name="gameStage">Stages the game itself counts for this room, from 0.</param>
        public static int StagesAhead(int roomsBefore, int gameStage) => Math.Max(0, roomsBefore - gameStage);

        public static float Health(int stagesAhead) => (float)Math.Pow(HealthPerStage, stagesAhead);

        public static float Damage(int stagesAhead) => (float)Math.Pow(DamagePerStage, stagesAhead);
    }
}
