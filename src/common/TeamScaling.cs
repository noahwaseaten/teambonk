namespace TeamBonk.Common
{
    /// <summary>How much more health enemies have because there are more players.</summary>
    public static class TeamScaling
    {
        /// <summary>
        /// The second player counts in full and every further one for less: in a big team somebody is always down, shopping or far away.
        /// </summary>
        /// <param name="perPlayer">What the second player adds, 0.5 for half.</param>
        /// <param name="together">How many bosses come at once. The team has to split up between them, so each gets less of what the team adds.</param>
        public static float Health(int players, float perPlayer, int together = 1)
        {
            var team = perPlayer * Math.Sqrt(Math.Max(0, players - 1));
            return (float)(1d + (team / Math.Sqrt(Math.Max(1, together))));
        }
    }
}
