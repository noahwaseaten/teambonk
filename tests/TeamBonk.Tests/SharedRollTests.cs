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
}
