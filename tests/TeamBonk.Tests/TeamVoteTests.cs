using TeamBonk.Common.Team;
using Xunit;

namespace TeamBonk.Tests;

public class TeamVoteTests
{
    private static readonly TeamChoice A = new(TeamAction.Pick, 0), B = new(TeamAction.Pick, 1), Skip = new(TeamAction.Skip);
    private static TeamVote New(params uint[] voters) => new(7, new[] { A, B, Skip }, A, voters, now: 0);
    private static int NoTie(int n) => throw new InvalidOperationException("no tie expected");

    [Fact]
    public void Resolves_when_everyone_has_voted_and_a_vote_can_change()
    {
        var vote = New(1, 2, 3);
        Assert.True(vote.Cast(1, 7, A, 0));
        Assert.True(vote.Cast(2, 7, B, 0));
        Assert.True(vote.Cast(1, 7, B, 0));
        Assert.Null(vote.Resolve(1, NoTie));
        Assert.True(vote.Cast(3, 7, A, 0));
        Assert.Equal(B, vote.Resolve(1, NoTie));
    }

    [Fact]
    public void Ignores_stale_rounds_strangers_and_things_not_on_offer()
    {
        var vote = New(1, 2);
        Assert.False(vote.Cast(1, 6, A, 0));
        Assert.False(vote.Cast(9, 7, A, 0));
        Assert.False(vote.Cast(1, 7, new TeamChoice(TeamAction.Refresh), 0));
        Assert.False(vote.Cast(1, 7, new TeamChoice(TeamAction.Pick, 2), 0));
        Assert.Empty(vote.Votes);
    }

    [Fact]
    public void The_clock_always_ends_it()
    {
        var silent = New(1, 2);
        Assert.Null(silent.Resolve(29_999, NoTie));
        Assert.Equal(A, silent.Resolve(30_000, NoTie));

        var one = New(1, 2);
        one.Cast(2, 7, Skip, 0);
        Assert.Equal(Skip, one.Resolve(30_000, NoTie));
    }

    [Fact]
    public void A_majority_shortens_the_clock_but_leaves_time_to_object()
    {
        var vote = New(1, 2, 3);
        vote.Cast(1, 7, B, 1_000);
        Assert.Equal(30_000, vote.Deadline);
        vote.Cast(2, 7, B, 2_000);
        Assert.Equal(7_000, vote.Deadline);
        Assert.Null(vote.Resolve(6_999, NoTie));
        Assert.Equal(B, vote.Resolve(7_000, NoTie));
    }

    [Fact]
    public void Leavers_never_hold_up_the_team()
    {
        var vote = New(1, 2);
        vote.Cast(1, 7, B, 0);
        vote.Cast(2, 7, A, 0);
        vote.RemoveVoter(2, 0);
        Assert.Equal(B, vote.Resolve(0, NoTie));
        vote.RemoveVoter(1, 0);
        Assert.Equal(A, vote.Resolve(0, NoTie)); // nobody left: fallback, at once
    }

    [Fact]
    public void Ties_are_broken_among_the_tied_only()
    {
        var vote = New(1, 2, 3, 4, 5);
        foreach (var (who, what) in new (uint, TeamChoice)[] { (1, B), (2, B), (3, Skip), (4, Skip), (5, A) })
        {
            vote.Cast(who, 7, what, 0);
        }

        Assert.Equal(Skip, vote.Resolve(0, n => n - 1));
        Assert.Equal(B, vote.Resolve(0, _ => 0));
    }
}
