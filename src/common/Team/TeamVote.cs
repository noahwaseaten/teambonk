namespace TeamBonk.Common.Team
{
    public enum TeamAction : byte
    {
        Pick = 0,
        Skip = 1,
        Refresh = 2,
        Banish = 3,
        /// <summary>Leave a shop, or leave a chest's item behind.</summary>
        Leave = 4,
    }

    /// <summary>One thing the team can do with a reward. <see cref="Index"/> names an option for Pick and Banish, and is 0 otherwise.</summary>
    public readonly record struct TeamChoice(TeamAction Action, int Index = 0);

    public sealed record VoteRules
    {
        public int TimeoutMs { get; init; } = 30_000;
        /// <summary>What is left on the clock once more than half the team agrees.</summary>
        public int MajorityMs { get; init; } = 5_000;
    }

    /// <summary>
    /// One team decision. Lives on the host only; the caller supplies the clock. It always resolves: when everybody has voted,
    /// when the clock runs out, or at once when nobody is left to vote.
    /// </summary>
    public sealed class TeamVote
    {
        private readonly VoteRules rules;
        private readonly HashSet<TeamChoice> allowed;
        private readonly HashSet<uint> voters;
        private readonly Dictionary<uint, TeamChoice> votes = new();
        private readonly TeamChoice fallback;

        public uint Round { get; }
        public long Deadline { get; private set; }
        public IReadOnlyDictionary<uint, TeamChoice> Votes => votes;
        public IReadOnlyCollection<uint> Voters => voters;

        /// <param name="fallback">Used when nobody voted in time.</param>
        public TeamVote(uint round, IEnumerable<TeamChoice> allowed, TeamChoice fallback, IEnumerable<uint> voters, long now, VoteRules? rules = null)
        {
            Round = round;
            this.allowed = allowed.ToHashSet();
            this.fallback = fallback;
            this.voters = voters.ToHashSet();
            this.rules = rules ?? new VoteRules();
            Deadline = now + this.rules.TimeoutMs;
        }

        /// <summary>False for a vote from an earlier round, a stranger, or for something not on offer. Voting again changes the vote.</summary>
        public bool Cast(uint voter, uint round, TeamChoice choice, long now)
        {
            if (round != Round || !voters.Contains(voter) || !allowed.Contains(choice))
            {
                return false;
            }

            votes[voter] = choice;
            Hurry(now);
            return true;
        }

        /// <summary>Someone left or lost their link: they no longer hold up the others, and an absent player's vote is not counted.</summary>
        public void RemoveVoter(uint voter, long now)
        {
            voters.Remove(voter);
            votes.Remove(voter);
            Hurry(now);
        }

        public void AddVoter(uint voter) => voters.Add(voter);

        /// <summary>Null while the vote is still open. <paramref name="pickTie"/> gets the number of tied choices and returns an index.</summary>
        public TeamChoice? Resolve(long now, Func<int, int> pickTie)
        {
            if (votes.Count < voters.Count && now < Deadline)
            {
                return null;
            }

            if (votes.Count == 0)
            {
                return fallback;
            }

            var counts = votes.Values.GroupBy(c => c).Select(g => (Choice: g.Key, Count: g.Count())).ToList();
            var best = counts.Max(c => c.Count);
            var tied = counts.Where(c => c.Count == best).Select(c => c.Choice).OrderBy(c => c.Action).ThenBy(c => c.Index).ToList();
            return tied.Count == 1 ? tied[0] : tied[pickTie(tied.Count)];
        }

        private void Hurry(long now)
        {
            if (votes.Values.GroupBy(c => c).Any(g => g.Count() * 2 > voters.Count))
            {
                Deadline = Math.Min(Deadline, now + rules.MajorityMs);
            }
        }
    }
}
