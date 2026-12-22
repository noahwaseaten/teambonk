using TeamBonk.Common;
using Xunit;

namespace TeamBonk.Tests;

public class EndlessScalingTests
{
    [Fact]
    public void A_first_stage_late_in_a_run_is_not_a_first_stage()
    {
        Assert.Equal(0, EndlessScaling.StagesAhead(0, 1)); // a run may start on a second stage
        Assert.Equal(1, EndlessScaling.StagesAhead(1, 0));
        Assert.Equal(0, EndlessScaling.StagesAhead(3, 3)); // the first big boss is where the game puts it
        Assert.Equal(4, EndlessScaling.StagesAhead(4, 0));
        Assert.Equal(1f, EndlessScaling.Factor(EndlessScaling.HealthPerStage, 0));
        Assert.InRange(EndlessScaling.Factor(EndlessScaling.HealthPerStage, 4), 6.5f, 6.6f);
    }
}
