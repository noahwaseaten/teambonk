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

        /// <summary>
        /// How much harder enemies hit in the final swarm. The first minute is the game's own; after that it goes up slowly by itself and
        /// quickly with every revive, so a team that gets each other up in turns cannot do it forever, and one that stays up barely notices.
        /// </summary>
        /// <param name="revives">Of the whole team in this swarm.</param>
        public static float SwarmDamage(float seconds, int revives)
        {
            var minutes = float.IsFinite(seconds) ? Math.Max(0f, seconds - 60f) / 60f : 0f;
            return Math.Min(6f, 1f + (0.2f * minutes) + (0.15f * Math.Max(0, revives)));
        }

        /// <summary>Half of what the damage goes up by: they should not pile up.</summary>
        public static float SwarmHealth(float seconds, int revives) => 1f + ((SwarmDamage(seconds, revives) - 1f) / 2f);
    }
}
