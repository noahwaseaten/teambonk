using TeamBonk.Common;
using Xunit;

namespace TeamBonk.Tests;

public class EndlessScalingTests
{
    [Fact]
    public void The_first_map_is_the_games_own_and_after_it_no_stage_is_weaker_than_the_one_before()
    {
        for (var stage = 1; stage <= 4; stage++)
        {
            Assert.Equal(1f, EndlessScaling.Health(stage, Math.Min(2, stage - 1), false));
            Assert.Equal(1f, EndlessScaling.Damage(stage, Math.Min(2, stage - 1)));
        }

        // What the game itself gives late in a run, measured against a third stage.
        float[] own = [1f / 160f, 1f / 8f, 1f, 1f];
        var before = 0.99f;
        for (var stage = 5; stage <= 16; stage++)
        {
            var step = (stage - 1) % 4;
            var health = own[step] * EndlessScaling.Health(stage, Math.Min(2, step), false);
            Assert.True(health > before);
            before = health;
        }

        Assert.InRange(EndlessScaling.Health(8, 2, true), 2.7f, 2.8f);
    }
}
