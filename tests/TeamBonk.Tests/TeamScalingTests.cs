using TeamBonk.Common;
using Xunit;

public class TeamScalingTests
{
    [Theory]
    [InlineData(30f, 0, 4, 1f)]
    [InlineData(60f, 4, 4, 1.12f)]
    [InlineData(60f, 2, 2, 1.12f)]
    [InlineData(360f, 0, 4, 1.5f)]
    [InlineData(360f, 10, 4, 1.8f)]
    [InlineData(9000f, 50, 4, 6f)]
    [InlineData(float.NaN, 0, 0, 1f)]
    public void The_final_swarm_gets_harder_with_time_and_with_every_revive(float seconds, int revives, int players, float damage)
    {
        Assert.Equal(damage, TeamScaling.SwarmDamage(seconds, revives, players), 2);
        Assert.Equal(1f + ((damage - 1f) / 2f), TeamScaling.SwarmHealth(seconds, revives, players), 2);
    }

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
