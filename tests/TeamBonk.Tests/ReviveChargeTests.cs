using TeamBonk.Common;
using Xunit;

namespace TeamBonk.Tests;

public class ReviveChargeTests
{
    private const float Never = 1000f;

    private static float SecondsToFill(int helpers, int killsPerSecond = 0, float digEvery = 0f, bool lastStand = false)
    {
        var charge = new ReviveCharge();
        var nextDig = 0f;
        var ticks = 0;
        for (; !charge.IsFull && ticks < 100_000; ticks++)
        {
            for (var i = 0; ticks % 100 == 0 && i < killsPerSecond; i++)
            {
                charge.Kill(boss: false);
            }

            if (digEvery > 0f && ticks / 100f >= nextDig)
            {
                nextDig += digEvery;
                charge.Dig(lastStand);
            }

            charge.Tick(0.01f, helpers);
        }

        return ticks / 100f;
    }

    [Fact]
    public void Nothing_comes_by_itself_and_help_is_faster_than_digging()
    {
        Assert.Equal(Never, SecondsToFill(0));
        Assert.InRange(SecondsToFill(0, digEvery: 0.22f), 15f, 22f);
        Assert.InRange(SecondsToFill(1), 5f, 7f);
        Assert.True(SecondsToFill(2) < SecondsToFill(1));
    }

    [Fact]
    public void Digging_faster_than_a_hand_can_gains_nothing()
    {
        var charge = new ReviveCharge();
        Assert.True(charge.Dig(false));
        Assert.False(charge.Dig(false));
        charge.Tick(0.2f, 0);
        Assert.True(charge.Dig(false));
    }

    [Fact]
    public void Revive_speed_helps_but_not_in_a_last_stand()
    {
        var plain = new ReviveCharge();
        var fast = new ReviveCharge();
        plain.Tick(1f, 1);
        fast.Tick(1f, 1, 2f);
        Assert.Equal(plain.Progress * 2f, fast.Progress, 3);

        var before = fast.Progress;
        fast.Dig(true, 2f);
        Assert.Equal(before + (ReviveCharge.PerDig * ReviveCharge.LastStandPower), fast.Progress, 3);
        Assert.Equal(1f, ReviveCharge.LimitSpeed(float.NaN));
        Assert.Equal(ReviveCharge.MaxSpeed, ReviveCharge.LimitSpeed(50f));
    }

    [Fact]
    public void A_last_stand_can_be_won_and_runs_out()
    {
        for (var before = 0; before < ReviveCharge.LastStands; before++)
        {
            Assert.True(SecondsToFill(0, digEvery: 0.2f, lastStand: true) < ReviveCharge.LastStandSeconds(before));
        }

        Assert.Equal(0f, ReviveCharge.LastStandSeconds(ReviveCharge.LastStands));
        Assert.Equal(0f, ReviveCharge.LastStandSeconds(50));
    }

    [Fact]
    public void In_a_last_stand_everybody_digs_for_the_same_one()
    {
        var first = new ReviveCharge();
        var second = new ReviveCharge();
        Assert.True(first.Dig(true, 1f, first, 2));
        Assert.True(second.Dig(true, 1f, first, 2)); // at the same moment: each has their own limit
        Assert.Equal(0f, second.Progress);
        Assert.Equal(ReviveCharge.PerDig * ReviveCharge.LastStandPower * (1f + ReviveCharge.ExtraDigger), first.Progress, 3);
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
