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

    /// <summary>The same kind of boss every so many stages, and how long a team with this much damage a second needs.</summary>
    private static List<float> Fights(bool bigBoss, double health, int every, Func<int, double> damage)
    {
        var (fights, more) = (new List<float>(), 1f);
        for (var stage = 8; stage <= 40; stage += every)
        {
            fights.Add((float)(health * Math.Pow(1.1, stage - 8) * more / damage(stage)));
            more = EndlessScaling.KeepUp(more, fights[^1], bigBoss);
        }

        return fights;
    }

    [Fact]
    public void A_strong_team_keeps_getting_fights_that_it_can_win()
    {
        // Every second stage has a portal boss. This team does three times more at each of them than at the last.
        Assert.All(Fights(false, 30e6, 2, stage => 6e6 * Math.Pow(1.5, stage - 8)).Skip(1), seconds => Assert.InRange(seconds, 8f, 40f));
        // Big bosses, as measured at stage 8 and 12.
        Assert.All(Fights(true, 57e6, 4, stage => 1.3e6 * Math.Pow(1.2, stage - 8)), seconds => Assert.InRange(seconds, 40f, 120f));
    }

    [Fact]
    public void A_team_that_falls_apart_gets_an_easier_boss_again()
    {
        // From stage 20 on they do a third of the damage.
        var fights = Fights(true, 57e6, 4, stage => 1.3e6 * Math.Pow(1.2, stage - 8) * (stage >= 20 ? 0.33 : 1));
        Assert.All(fights, seconds => Assert.InRange(seconds, 40f, 360f));
        Assert.True(fights[^1] < 130f);
    }

    [Fact]
    public void A_slow_team_notices_nothing() => Assert.Equal(1f, EndlessScaling.KeepUp(1f, 240f, true));

    [Fact]
    public void One_fight_changes_only_so_much()
    {
        Assert.Equal(3f, EndlessScaling.KeepUp(1f, 0f, false));
        Assert.Equal(4f, EndlessScaling.KeepUp(10f, 9999f, false));
        Assert.Equal(1f, EndlessScaling.KeepUp(1f, 40f, false));
        Assert.Equal(1e6f, EndlessScaling.KeepUp(9e5f, 0f, false));
    }

    [Fact]
    public void No_stage_is_weaker_than_the_one_before()
    {
        // What the game gave them by itself, in millions, on a first and a second stage.
        float Portal(int stage, int kind) => (kind == 0 ? 0.22f : 1.9f) * EndlessScaling.Health(stage, kind, true, false, portalBoss: true);
        for (var stage = 9; stage < 40; stage += 4)
        {
            Assert.True(Portal(stage, 0) < Portal(stage + 1, 1));
            Assert.True(Portal(stage + 1, 1) < Portal(stage + 4, 0));
        }
    }
}
