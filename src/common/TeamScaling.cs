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
        /// How much harder enemies hit in the final swarm, on top of what the game does. The first minute is the game's own; after that it goes
        /// up with the time and with every revive, so a team that gets each other up in turns cannot do it forever. Fitted to a swarm of four
        /// that lasted 6 minutes with 32 downs, which is about 3 minutes with this. A pair hardly notices.
        /// </summary>
        /// <param name="revives">Of the whole team in this swarm. A bigger team needs more of them, so each counts for less there.</param>
        public static float SwarmDamage(float seconds, int revives, int players)
        {
            var minutes = float.IsFinite(seconds) ? Math.Max(0f, seconds - 60f) / 60f : 0f;
            return Math.Min(6f, 1f + (0.1f * minutes) + (0.12f * Math.Max(0, revives) / Math.Max(1, players)));
        }

        /// <summary>Half of what the damage goes up by: they should not pile up.</summary>
        public static float SwarmHealth(float seconds, int revives, int players) => 1f + ((SwarmDamage(seconds, revives, players) - 1f) / 2f);
    }
}
