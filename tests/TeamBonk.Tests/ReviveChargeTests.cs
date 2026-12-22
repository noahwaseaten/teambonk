using TeamBonk.Common;
using Xunit;

namespace TeamBonk.Tests;

public class ReviveChargeTests
{
    private const float Never = 1000f;

    private static float SecondsToFill(int helpers, int killsPerSecond = 0, float digEvery = 0f)
    {
        var charge = new ReviveCharge();
        var nextDig = 0f;
        var ticks = 0;
        for (; !charge.IsFull && ticks < 10_000; ticks++)
        {
            for (var i = 0; ticks % 10 == 0 && i < killsPerSecond; i++)
            {
                charge.Kill(boss: false);
            }

            if (digEvery > 0f && ticks / 10f >= nextDig)
            {
                nextDig += digEvery;
                charge.Dig();
            }

            charge.Tick(0.1f, helpers);
        }

        return ticks / 10f;
    }

    [Fact]
    public void Nothing_comes_by_itself_and_help_is_faster_than_digging()
    {
        Assert.Equal(Never, SecondsToFill(0));
        Assert.InRange(SecondsToFill(0, digEvery: 0.6f), 20f, 28f);
        Assert.InRange(SecondsToFill(1), 6f, 8f);
        Assert.True(SecondsToFill(2) < SecondsToFill(1));
        Assert.True(SecondsToFill(0, killsPerSecond: 3) < 25f);
    }

    [Fact]
    public void Digging_faster_than_a_hand_can_gains_nothing()
    {
        var charge = new ReviveCharge();
        Assert.True(charge.Dig());
        Assert.False(charge.Dig());
        charge.Tick(0.6f, 0);
        Assert.True(charge.Dig());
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
