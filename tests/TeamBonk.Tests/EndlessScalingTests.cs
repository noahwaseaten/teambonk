using TeamBonk.Common;
using Xunit;

namespace TeamBonk.Tests;

public class EndlessScalingTests
{
    [Fact]
    public void The_game_decides_up_to_the_first_big_boss_and_then_every_stage_adds()
    {
        for (var stage = 1; stage <= 4; stage++)
        {
            Assert.Equal(1f, EndlessScaling.Health(stage, true));
            Assert.Equal(1f, EndlessScaling.Damage(stage, true));
        }

        Assert.Equal(1f, EndlessScaling.Health(5, false));
        Assert.Equal(20f, EndlessScaling.Health(5, true)); // a graveyard room
        Assert.InRange(EndlessScaling.Health(8, false), 2.7f, 2.8f);
        Assert.True(EndlessScaling.Damage(12, false) < EndlessScaling.Health(12, false));
    }
}
