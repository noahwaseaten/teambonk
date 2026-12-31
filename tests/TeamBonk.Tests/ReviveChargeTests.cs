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

    [Theory]
    [InlineData(0f, 10f)]
    [InlineData(450f, 12f)]
    [InlineData(5000f, 14f)]
    [InlineData(float.NaN, 10f)]
    public void The_ring_grows_with_the_run(float seconds, float radius) => Assert.Equal(radius, ReviveCharge.RingRadius(seconds), 3);

    [Fact]
    public void Nothing_comes_by_itself_and_help_is_faster_than_digging()
    {
        Assert.Equal(Never, SecondsToFill(0));
        Assert.InRange(SecondsToFill(0, digEvery: 0.22f), 15f, 22f);
        Assert.InRange(SecondsToFill(1), 5f, 7f);
        Assert.Equal(SecondsToFill(1) / 2f, SecondsToFill(2), 1);
        Assert.Equal(SecondsToFill(1) / 4f, SecondsToFill(4), 1);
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
    public void In_the_final_swarm_each_revive_of_a_player_takes_longer()
    {
        Assert.Equal(1f, ReviveCharge.SwarmEffort(0));
        Assert.Equal(2f, ReviveCharge.SwarmEffort(3), 3);
        Assert.Equal(4f, ReviveCharge.SwarmEffort(500), 3);
        Assert.Equal([5f, 4f, 3f, 3f], new[] { 1, 2, 3, 40 }.Select(ReviveCharge.SwarmProtectionSeconds));

        var charge = new ReviveCharge { Effort = 4f };
        charge.Kill(boss: true);
        Assert.Equal(0.25f, charge.Progress, 3);
        charge.Tick(ReviveCharge.HelperSeconds, 1);
        Assert.Equal(0.5f, charge.Progress, 3);
        charge.Dig(false);
        Assert.Equal(0.5f + (ReviveCharge.PerDig / 4f), charge.Progress, 4);

        var lastStand = new ReviveCharge { Effort = 4f };
        lastStand.Dig(true);
        Assert.Equal(ReviveCharge.PerDig * ReviveCharge.LastStandPower, lastStand.Progress, 4);
    }

    [Fact]
    public void A_swarm_does_not_make_it_instant_but_a_boss_does()
    {
        Assert.True(SecondsToFill(1, killsPerSecond: 500) > SecondsToFill(1) / 2f);

        var charge = new ReviveCharge();
        charge.Kill(boss: true);
        Assert.True(charge.IsFull);
    }
}
