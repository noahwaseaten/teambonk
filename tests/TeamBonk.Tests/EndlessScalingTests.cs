using TeamBonk.Common;
using Xunit;

namespace TeamBonk.Tests;

public class EndlessScalingTests
{
    [Fact]
    public void The_first_map_is_the_games_own()
    {
        for (var stage = 1; stage <= 4; stage++)
        {
            Assert.Equal(1f, EndlessScaling.Health(stage, 0, false, false));
            Assert.Equal(1f, EndlessScaling.Damage(stage, 0));
        }
    }

    [Fact]
    public void Big_bosses_rise_but_stay_beatable()
    {
        // The game's own health, for two players, and the most a team of two dealt in a second there, over a whole fight.
        Assert.InRange(9e6f * 1.75f * EndlessScaling.Health(8, 2, true, true), 20e6f, 35e6f);
        Assert.InRange(14.1e6f * 1.75f * EndlessScaling.Health(16, 2, true, true), 71e6f, 100e6f);
        Assert.Equal(2f, EndlessScaling.Health(12, 0, true, true));
    }
}
