using TeamBonk.Common;
using Xunit;

public class TeamScalingTests
{
    [Theory]
    [InlineData(0, 1, 1f)]
    [InlineData(1, 6, 1f)]
    [InlineData(2, 1, 1.75f)]
    [InlineData(4, 1, 2.3f)]
    [InlineData(6, 1, 2.68f)]
    [InlineData(4, 6, 1.53f)]
    [InlineData(4, 0, 2.3f)]
    public void Bosses_grow_with_the_team_but_less_and_less(int players, int together, float health) =>
        Assert.Equal(health, TeamScaling.Health(players, 0.75f, together), 2);
}
