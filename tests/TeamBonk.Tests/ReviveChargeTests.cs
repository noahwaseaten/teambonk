using TeamBonk.Common;
using Xunit;

namespace TeamBonk.Tests;

public class ReviveChargeTests
{
    private static float SecondsToFill(int helpers, int killsPerSecond = 0)
    {
        var charge = new ReviveCharge();
        var ticks = 0;
        for (; !charge.IsFull && ticks < 10_000; ticks++)
        {
            for (var i = 0; ticks % 10 == 0 && i < killsPerSecond; i++)
            {
                charge.Kill(boss: false);
            }

            charge.Tick(0.1f, helpers);
        }

        return ticks / 10f;
    }

    [Fact]
    public void Nobody_stays_down_for_long_and_help_is_faster()
    {
        Assert.InRange(SecondsToFill(0), 44f, 46f);
        Assert.InRange(SecondsToFill(1), 5f, 7f);
        Assert.True(SecondsToFill(2) < SecondsToFill(1));
        Assert.True(SecondsToFill(0, killsPerSecond: 3) < SecondsToFill(0) / 2);
    }

    [Fact]
    public void A_swarm_does_not_make_it_instant_but_a_boss_does()
    {
        Assert.True(SecondsToFill(5, killsPerSecond: 500) > 1.5f);

        var charge = new ReviveCharge();
        charge.Kill(boss: true);
        Assert.True(charge.IsFull);
    }
}
