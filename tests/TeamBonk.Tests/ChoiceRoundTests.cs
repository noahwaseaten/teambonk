using Xunit;
using TeamBonk.Common.Net;

namespace TeamBonk.Tests;

/// <summary>Everybody choosing at once: one host and two guests, with the messages between them passed by hand.</summary>
public class ChoiceRoundTests
{
    private static readonly uint[] Team = [1, 2, 3];
    private static readonly Func<uint, bool> NobodyLost = _ => false;

    private static ChoiceRound Host()
    {
        var host = new ChoiceRound();
        host.EnsureSession();
        return host;
    }

    private static uint Release(ChoiceRound host, params ChoiceRound[] guests)
    {
        var (session, round) = (host.SessionId, host.RoundId);
        foreach (var peer in guests.Prepend(host))
        {
            Assert.True(peer.TryRelease(session, round));
            peer.Clear();
        }

        return round;
    }

    [Fact]
    public void A_round_ends_only_when_everyone_has_chosen()
    {
        var host = Host();
        host.Report(1);
        host.Report(3);
        host.Report(3);
        Assert.False(host.IsClosable(Team, NobodyLost));
        host.Report(2);
        Assert.True(host.IsClosable(Team, NobodyLost));
    }

    [Fact]
    public void A_player_who_loses_the_link_or_leaves_holds_nobody_up()
    {
        var host = Host();
        host.Report(1);
        host.Report(2);
        Assert.True(host.IsClosable(Team, p => p == 3));
        Assert.True(host.IsClosable([1, 2], NobodyLost));
    }

    [Fact]
    public void Nobody_is_waited_for_before_somebody_is_done()
    {
        var host = Host();
        Assert.False(host.IsUnderWay);
        host.Report(1);
        Assert.True(host.IsUnderWay);
        host.Clear();
        Assert.False(host.IsUnderWay);
    }

    [Fact]
    public void A_late_report_does_not_count_for_the_next_round()
    {
        var host = Host();
        var guest = new ChoiceRound();
        var first = Release(host, guest);

        Assert.False(host.IsCurrent(host.SessionId, first));
        Assert.True(host.IsCurrent(guest.SessionId, guest.RoundId));
        Assert.False(host.IsClosable(Team, NobodyLost));
    }

    [Fact]
    public void A_repeated_release_cannot_close_the_next_window()
    {
        var host = Host();
        var guest = new ChoiceRound();
        var first = Release(host, guest);

        Assert.False(guest.TryRelease(host.SessionId, first));
        Assert.True(guest.TryRelease(host.SessionId, host.RoundId));
    }

    [Fact]
    public void Several_level_ups_in_a_row_stay_in_step_even_if_one_release_is_missed()
    {
        var host = Host();
        ChoiceRound guest = new(), slow = new();
        Release(host, guest, slow);
        Release(host, guest);
        Release(host, guest, slow);
        Assert.Equal(host.RoundId, guest.RoundId);
        Assert.Equal(host.RoundId, slow.RoundId);
    }

    [Fact]
    public void Messages_of_the_last_run_do_not_touch_the_new_one()
    {
        var host = Host();
        var guest = new ChoiceRound();
        Release(host, guest);

        Assert.False(guest.TryRelease(host.SessionId + 1, 5));
        Assert.False(host.IsCurrent(host.SessionId + 1, host.RoundId));
        guest.ResetSession();
        Assert.True(guest.TryRelease(host.SessionId + 1, 0));
    }

    [Fact]
    public void The_failsafe_ends_a_round_nobody_reported()
    {
        var host = Host();
        host.ForceClose = true;
        Assert.True(host.IsClosable(Team, NobodyLost));
        host.Clear();
        Assert.False(host.IsClosable(Team, NobodyLost));
    }
}
