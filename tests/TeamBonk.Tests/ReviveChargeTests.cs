using TeamBonk.Common;
using Xunit;

namespace TeamBonk.Tests;

public class ReviveChargeTests
{
    private const float Never = 1000f;

    private static float SecondsToFill(int helpers, int killsPerSecond = 0, float hitEvery = 0f, int fall = 1, bool lastStand = false)
    {
        var charge = new ReviveCharge(fall);
        var nextDig = 0f;
        var ticks = 0;
        for (; !charge.IsFull && ticks < 10_000; ticks++)
        {
            for (var i = 0; ticks % 10 == 0 && i < killsPerSecond; i++)
            {
                charge.Kill(boss: false);
            }

            if (hitEvery > 0f && ticks / 10f >= nextDig)
            {
                nextDig += hitEvery;
                charge.Dig(hit: true, lastStand, out _);
            }

            charge.Tick(0.1f, helpers);
        }

        return ticks / 10f;
    }

    [Fact]
    public void Nothing_comes_by_itself_and_help_is_faster_than_digging()
    {
        Assert.Equal(Never, SecondsToFill(0));
        Assert.InRange(SecondsToFill(0, hitEvery: 0.7f), 15f, 20f);
        Assert.InRange(SecondsToFill(1), 7f, 9f);
        Assert.True(SecondsToFill(2) < SecondsToFill(1));
    }

    [Fact]
    public void Falling_again_takes_longer_but_not_without_end()
    {
        Assert.True(SecondsToFill(1, fall: 2) > SecondsToFill(1));
        Assert.Equal(SecondsToFill(1, fall: 5), SecondsToFill(1, fall: 50));
    }

    [Fact]
    public void A_last_stand_can_be_won_and_runs_out()
    {
        Assert.True(SecondsToFill(0, hitEvery: 0.7f, lastStand: true) < ReviveCharge.LastStandSeconds(0));
        Assert.Equal(0f, ReviveCharge.LastStandSeconds(5));
        Assert.Equal(0f, ReviveCharge.LastStandSeconds(50));
    }

    [Fact]
    public void Four_hits_in_a_row_are_a_bonk_and_a_miss_starts_over()
    {
        var charge = new ReviveCharge();
        var bonks = 0;
        foreach (var hit in new[] { true, true, true, false, true, true, true, true })
        {
            Assert.True(charge.Dig(hit, false, out var bonk));
            Assert.False(charge.Dig(hit, false, out _)); // too soon
            charge.Tick(0.5f, 0);
            bonks += bonk ? 1 : 0;
        }

        Assert.Equal(1, bonks);
    }

    [Fact]
    public void A_swarm_does_not_make_it_instant_but_a_boss_does()
    {
        Assert.True(SecondsToFill(5, killsPerSecond: 500) > 1.5f);

        var charge = new ReviveCharge(5);
        charge.Kill(boss: true);
        Assert.True(charge.IsFull);
    }
}
