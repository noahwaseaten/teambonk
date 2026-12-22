namespace TeamBonk.Common
{
    /// <summary>When a team vote is over. Whoever asked counts as a yes; whoever does not answer in time, as neither.</summary>
    public static class TeamDecision
    {
        /// <returns>True: do it. False: do not. Null: still open.</returns>
        public static bool? Decide(int voters, int yes, int no, bool timeUp)
        {
            if (yes * 2 > voters)
            {
                return true;
            }

            // A tie is a no: with two players, one of them would otherwise have no say.
            if (no * 2 >= voters)
            {
                return false;
            }

            return timeUp || yes + no >= voters ? yes > no : null;
        }
    }
}
