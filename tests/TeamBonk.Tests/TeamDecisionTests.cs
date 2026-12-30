using TeamBonk.Common;
using Xunit;

namespace TeamBonk.Tests;

public class TeamDecisionTests
{
    [Theory]
    [InlineData(2, 1, 0, false, null)] // waiting for the other
    [InlineData(2, 2, 0, false, true)]
    [InlineData(2, 1, 1, false, false)] // of two, one no is enough
    [InlineData(2, 1, 0, true, true)] // no answer does not block
    [InlineData(3, 2, 0, false, null)] // the third may still be reading
    [InlineData(3, 2, 0, true, true)]
    [InlineData(3, 2, 1, false, true)]
    [InlineData(3, 1, 1, false, null)]
    [InlineData(3, 1, 1, true, false)]
    [InlineData(4, 2, 1, true, true)]
    [InlineData(4, 1, 2, false, false)]
    [InlineData(4, 1, 0, true, false)] // nobody answered: one of four does not decide
    [InlineData(4, 2, 0, true, true)]
    [InlineData(6, 3, 2, false, null)]
    [InlineData(6, 5, 0, false, null)]
    [InlineData(6, 6, 0, false, true)]
    public void Ends_as_soon_as_the_answer_is_clear(int voters, int yes, int no, bool timeUp, bool? expected) =>
        Assert.Equal(expected, TeamDecision.Decide(voters, yes, no, timeUp));

    [Theory]
    [InlineData(2, 1, 0, false)]
    [InlineData(2, 2, 0, false)]
    [InlineData(3, 2, 0, true)]
    [InlineData(6, 3, 0, false)]
    [InlineData(6, 4, 1, true)]
    [InlineData(6, 4, 2, false)]
    public void Gives_the_rest_a_last_moment_once_it_is_a_yes(int voters, int yes, int no, bool expected) =>
        Assert.Equal(expected, TeamDecision.IsLastCall(voters, yes, no));
}
