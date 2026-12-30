namespace TeamBonk.Common
{
    /// <summary>When a team vote is over. Whoever asked counts as a yes; whoever does not answer in time, as neither.</summary>
    public static class TeamDecision
    {
        /// <returns>True: do it. False: do not. Null: still open.</returns>
        public static bool? Decide(int voters, int yes, int no, bool timeUp)
        {
            // A tie is a no: with two players, one of them would otherwise have no say.
            if (no * 2 >= voters)
            {
                return false;
            }

            if (yes + no >= voters)
            {
                return yes > no;
            }

            return timeUp ? yes > no && yes >= Needed(voters) : null;
        }

        /// <summary>It will be a yes, but not everybody has answered. In a big team they may still be reading, so they get a last moment.</summary>
        public static bool IsLastCall(int voters, int yes, int no) => yes * 2 > voters && yes + no < voters;

        /// <summary>In a team of four or more, one player whom nobody answers does not decide for all.</summary>
        private static int Needed(int voters) => voters >= 4 ? 2 : 1;
    }
}
