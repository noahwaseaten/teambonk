using TeamBonk.Common;
using Xunit;

namespace TeamBonk.Tests;

public class SharedRollTests
{
    [Fact]
    public void Everyone_gets_the_same_seed_for_the_same_reward_whatever_came_in_between()
    {
        var (a, b) = (new SharedRoll(), new SharedRoll());
        var first = a.Next(99, kind: 0);
        a.Next(99, kind: 3); // a chest only this player opened so far
        var second = a.Next(99, kind: 0);

        Assert.Equal(first, b.Next(99, kind: 0));
        Assert.Equal(second, b.Next(99, kind: 0));
        Assert.NotEqual(first, second);
        Assert.NotEqual(first, new SharedRoll().Next(100, kind: 0));

        a.Reset();
        Assert.Equal(first, a.Next(99, kind: 0));
    }

    [Fact]
    public void Somebody_who_missed_a_few_is_with_the_team_again_from_the_next_one_on()
    {
        var (team, back) = (new SharedRoll(), new SharedRoll());
        for (var i = 0; i < 5; i++) team.Next(99, kind: 0);

        Assert.True(back.CatchUp(0, team.Count(0)));
        Assert.False(team.CatchUp(0, 3));
        Assert.Equal(team.Next(99, kind: 0), back.Next(99, kind: 0));
        Assert.Equal(0, back.Count(1));
    }

    [Fact]
    public void An_option_only_one_player_has_does_not_change_the_order_of_the_rest()
    {
        for (var seed = 0; seed < 200; seed++)
        {
            var all = SharedRoll.Queue(seed, Enumerable.Range(0, 25));
            var some = SharedRoll.Queue(seed, Enumerable.Range(0, 25).Reverse().Where(option => option != 7));
            Assert.Equal(all.Where(option => option != 7), some);
        }
    }

    [Fact]
    public void Every_option_comes_first_about_equally_often()
    {
        var firsts = new int[10];
        for (var seed = 0; seed < 10_000; seed++) firsts[SharedRoll.Queue(seed, Enumerable.Range(0, 10))[0]]++;
        Assert.All(firsts, count => Assert.InRange(count, 850, 1150));
    }

    [Fact]
    public void A_fraction_is_the_same_for_everyone_and_evenly_spread()
    {
        var session = SharedRoll.Mix(12345, 2);
        var rolls = Enumerable.Range(0, 10_000).Select(chest => SharedRoll.Fraction(session, chest)).ToList();

        Assert.Equal(rolls[7], SharedRoll.Fraction(session, 7));
        Assert.All(rolls, roll => Assert.InRange(roll, 0, 1));
        Assert.InRange(rolls.Count(roll => roll < 0.1), 850, 1150);
        Assert.InRange(rolls.Count(roll => roll < 0.5), 4700, 5300);
    }
}
