namespace TeamBonk.Common
{
    /// <summary>
    /// Endless: every room is the next stage of the run. The game only knows a room's place in its own map, so to it the fifth room can be
    /// a first stage again, and it makes enemies as weak as there. This adds the stages that are missing.
    /// </summary>
    public static class EndlessScaling
    {
        /// <summary>In the first session with numbers a duo's damage grew about 2.5 times per room, a boss's health by the game alone 1.2 to 1.4.</summary>
        public const double HealthPerStage = 1.6;
        /// <summary>Less than health: a hit that kills at once is not a harder fight.</summary>
        public const double DamagePerStage = 1.2;

        /// <param name="roomsBefore">Rooms the team has left behind in this run.</param>
        /// <param name="gameStage">Stages the game itself counts for this room, from 0.</param>
        public static int StagesAhead(int roomsBefore, int gameStage) => Math.Max(0, roomsBefore - gameStage);

        public static float Factor(double perStage, int stagesAhead) => (float)Math.Pow(perStage, stagesAhead);
    }
}
