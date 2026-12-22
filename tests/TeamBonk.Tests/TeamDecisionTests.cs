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
    [InlineData(3, 2, 0, false, true)]
    [InlineData(3, 1, 1, false, null)]
    [InlineData(3, 1, 1, true, false)]
    [InlineData(4, 2, 1, true, true)]
    [InlineData(4, 1, 2, false, false)]
    [InlineData(6, 3, 2, false, null)]
    public void Ends_as_soon_as_the_answer_is_clear(int voters, int yes, int no, bool timeUp, bool? expected) =>
        Assert.Equal(expected, TeamDecision.Decide(voters, yes, no, timeUp));
}
