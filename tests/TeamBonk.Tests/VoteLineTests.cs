using TeamBonk.Common;
using TeamBonk.Common.Messages;
using Xunit;

namespace TeamBonk.Tests;

public class VoteLineTests
{
    private const byte Boss = 4, Curse = 5, Greed = 6;

    private static VoteState Ask(uint player, byte topic, float x) => new() { AskedBy = player, Topic = topic, X = x, Yes = [player] };

    [Fact]
    public void Questions_come_up_one_by_one_in_order()
    {
        var line = new VoteLine();
        line.Add(Ask(1, Greed, 0f));
        line.Add(Ask(2, Greed, 40f)); // another greed shrine is another question
        line.Add(Ask(2, Curse, 0f));

        var open = new VoteState();
        line.Describe(open);
        Assert.Equal((3, Greed, 1u), (open.Waiting, open.NextTopic, open.NextBy));

        Assert.Equal(0f, line.Next([1, 2])!.X);
        Assert.Equal(40f, line.Next([1, 2])!.X);
        Assert.Equal(Curse, line.Next([1, 2])!.Topic);
        Assert.Null(line.Next([1, 2]));
        line.Describe(open);
        Assert.Equal((0, 0, 0u), (open.Waiting, open.NextTopic, open.NextBy));
    }

    [Fact]
    public void Wanting_the_same_thing_is_a_yes_and_not_a_second_vote()
    {
        var line = new VoteLine();
        line.Add(Ask(1, Greed, 10f));
        line.Add(Ask(1, Greed, 10f)); // pressed twice
        line.Add(Ask(2, Greed, 10.4f));

        Assert.Equal(new uint[] { 1, 2 }, line.Next([1, 2, 3])!.Yes);
        Assert.Null(line.Next([1, 2, 3]));
    }

    [Fact]
    public void Who_died_or_left_is_skipped_and_does_not_count()
    {
        var line = new VoteLine();
        line.Add(Ask(1, Boss, 0f));
        line.Add(Ask(2, Greed, 0f));
        line.Add(Ask(1, Greed, 0f));

        var next = line.Next([2, 3])!;
        Assert.Equal((Greed, 2u), (next.Topic, next.AskedBy));
        Assert.Equal(new uint[] { 2 }, next.Yes);
        Assert.Equal(new uint[] { 2, 3 }, next.Voters);
    }

    [Fact]
    public void Nobody_can_flood_the_line()
    {
        var line = new VoteLine();
        Assert.False(line.Add(Ask(1, Greed, float.NaN)));
        Assert.False(line.Add(Ask(1, Greed, float.PositiveInfinity)));
        for (var i = 0; i < 100; i++) Assert.Equal(i < VoteLine.MaxPerPlayer, line.Add(Ask(1, Greed, i * 50f)));
        Assert.False(line.Add(Ask(1, Greed, 0f))); // pressed again: nothing new to tell the others
        Assert.True(line.Add(Ask(2, Boss, 0f)));

        var open = new VoteState();
        line.Describe(open);
        Assert.Equal(VoteLine.MaxPerPlayer + 1, open.Waiting);
    }

    [Fact]
    public void Nobody_is_asked_when_only_one_player_is_left()
    {
        var line = new VoteLine();
        line.Add(Ask(1, Greed, 0f));
        Assert.Null(line.Next([1]));
    }
}
