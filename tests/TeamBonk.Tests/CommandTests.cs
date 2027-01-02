using System.Linq;
using System.Numerics;
using TeamBonk.Common;
using Xunit;

namespace TeamBonk.Tests;

public class CommandTests
{
    [Theory]
    [InlineData("afk", "afk")]
    [InlineData("AFK", "afk")]
    [InlineData("афк", "afk")]
    [InlineData("s", "stuck")]
    [InlineData("unstuck", "stuck")]
    [InlineData("bug", "report")]
    [InlineData("c", null)] // code or cards
    [InlineData("nothing", null)]
    [InlineData("", null)]
    public void FindsTheCommand(string typed, string? name) => Assert.Equal(name, CommandList.Find(typed)?.Name);

    [Fact]
    public void ASlashShowsAllAndNoNameHidesAnother()
    {
        Assert.Equal(CommandList.All.Length, CommandList.Matching("").Length);
        Assert.All(CommandList.All, c => Assert.Equal(c, CommandList.Find(c.Name)));
        Assert.All(CommandList.All.SelectMany(c => c.OtherNames.Select(o => (c, o))), x => Assert.Equal(x.c, CommandList.Find(x.o)));
    }

    [Fact]
    public void GoesFurtherBackEachTime()
    {
        var trail = new StepsBack();
        for (var x = 0; x <= 30; x++)
        {
            trail.Stand(new Vector3(x, 0, 0), isOnGround: true);
        }

        var first = trail.Take(new Vector3(30, 0, 0))!.Value;
        var second = trail.Take(first)!.Value;
        Assert.InRange(first.X, 1, 22);
        Assert.InRange(second.X, 0, first.X - 8);
    }

    [Fact]
    public void NeverBackThroughADoorOrIntoTheAir()
    {
        var trail = new StepsBack();
        trail.Stand(Vector3.Zero, isOnGround: true);
        trail.Stand(new Vector3(500, 0, 0), isOnGround: true);
        trail.Stand(new Vector3(512, 9, 0), isOnGround: false);
        Assert.Equal(new Vector3(500, 0, 0), trail.Take(new Vector3(520, 0, 0)));
        Assert.Null(trail.Take(new Vector3(500, 0, 0)));
    }
}
