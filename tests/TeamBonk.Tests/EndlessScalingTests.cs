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

    /// <summary>Damage a second and how it grows per stage; what the big boss has without this grows by 1.19.</summary>
    private static List<float> BigBossFights(Func<int, double> damage)
    {
        var (fights, more) = (new List<float>(), 1f);
        for (var stage = 8; stage <= 40; stage += 4)
        {
            fights.Add((float)(119e6 * Math.Pow(1.19, stage - 12) * more / damage(stage)));
            more = EndlessScaling.KeepUp(more, fights[^1], true);
        }

        return fights;
    }

    [Fact]
    public void A_strong_team_keeps_getting_a_fight_that_it_can_win()
    {
        // Five players, measured at the big bosses of stage 4 and 12.
        var fights = BigBossFights(stage => 2.7e6 * Math.Pow(1.37, stage - 12));
        Assert.All(fights.Skip(1), seconds => Assert.InRange(seconds, 45f, 120f));
    }

    [Fact]
    public void A_team_that_falls_apart_gets_an_easier_boss_again()
    {
        // From stage 20 on they do a third of the damage.
        var fights = BigBossFights(stage => 2.7e6 * Math.Pow(1.3, stage - 12) * (stage >= 20 ? 0.33 : 1));
        Assert.All(fights, seconds => Assert.InRange(seconds, 20f, 300f));
        Assert.True(fights[^1] < 130f);
    }

    [Fact]
    public void A_slow_team_notices_nothing() => Assert.Equal(1f, EndlessScaling.KeepUp(1f, 240f, true));

    [Fact]
    public void One_fight_changes_only_so_much()
    {
        Assert.Equal(2f, EndlessScaling.KeepUp(1f, 0f, false));
        Assert.Equal(2f, EndlessScaling.KeepUp(4f, 9999f, false));
        Assert.Equal(1f, EndlessScaling.KeepUp(1f, 40f, false));
        Assert.Equal(50f, EndlessScaling.KeepUp(40f, 0f, false));
    }
}
