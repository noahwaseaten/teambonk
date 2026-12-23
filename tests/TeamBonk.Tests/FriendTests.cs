using System.Collections.Concurrent;
using TeamBonk.Common.Net;
using Xunit;

namespace TeamBonk.Tests;

/// <summary>Stands in for Steam: mail between two people, which can be cut and then loses what was on its way.</summary>
public sealed class FakeFriends : IFriendNetwork
{
    private readonly ConcurrentDictionary<ulong, FakeFriends> everyone;
    private readonly ConcurrentQueue<(ulong From, byte[] Message)> mail = new();
    private readonly ulong self;
    public volatile bool Cut;
    /// <summary>Knocked, but not let in yet.</summary>
    private readonly ConcurrentQueue<(ulong From, byte[] Message)> atTheDoor = new();
    private bool doorIsOpen;

    public FakeFriends(ConcurrentDictionary<ulong, FakeFriends> everyone, ulong self)
    {
        (this.everyone, this.self) = (everyone, self);
        everyone[self] = this;
    }

    public void Send(ulong friend, ReadOnlySpan<byte> message, bool reliable)
    {
        doorIsOpen = true; // writing to somebody is also letting them in
        if (!Cut && everyone.TryGetValue(friend, out var to) && !to.Cut)
        {
            (to.doorIsOpen ? to.mail : to.atTheDoor).Enqueue((self, message.ToArray()));
        }
    }

    public bool TryReceive(out ulong friend, out byte[] message)
    {
        var any = mail.TryDequeue(out var one);
        (friend, message) = one;
        return any;
    }

    public void LetFriendsIn()
    {
        doorIsOpen = true;
        while (atTheDoor.TryDequeue(out var one))
        {
            mail.Enqueue(one);
        }
    }

    public bool IsBroken(ulong friend) => Cut || !everyone.TryGetValue(friend, out var other) || other.Cut;
}

public class FriendTests
{
    private readonly ConcurrentDictionary<ulong, FakeFriends> steam = new();

    private Peer Host()
    {
        var host = new Peer();
        host.Net.Friends = new FakeFriends(steam, 100);
        Assert.True(host.Net.Host("Host", new byte[] { 1 }, port: 0));
        return host;
    }

    private Peer Join(ulong self, string name, params object[] others)
    {
        var guest = new Peer();
        guest.Net.Friends = new FakeFriends(steam, self);
        Assert.True(guest.Net.JoinFriend(name, 100));
        Wait.For($"{name} to connect", () => guest.Net.State == SessionState.Connected, 6_000, others.Append(guest).ToArray());
        return guest;
    }

    [Fact]
    public void Friends_join_without_a_code_and_play()
    {
        using var host = Host();
        using var a = Join(200, "A", host);
        using var b = Join(300, "B", host, a);
        Assert.Equal("friend", host.Net.LinkKind(2));
        Assert.Equal(new uint[] { 2, 3 }, new[] { a.Net.LocalId, b.Net.LocalId });

        for (var i = 0; i < 100; i++) { host.Say(2, i); b.Say(1, i); }
        Wait.For("everything", () => a.Got.Count == 100 && host.Got.Count == 100, 3_000, host, a, b);
        Assert.Equal(Enumerable.Range(0, 100), a.From(1));
        Assert.Equal(Enumerable.Range(0, 100), host.From(3));

        host.Net.Kick(3, "out");
        Wait.For("B to hear it", () => b.Net.State == SessionState.Failed, 2_000, host, a, b);
        Assert.Equal("out", b.Net.Error);
        host.Net.Stop();
        Wait.For("A to see the host close", () => a.Net.State == SessionState.Failed, 1_000, a);
        Assert.Equal("The host closed the game.", a.Net.Error);
    }

    [Fact]
    public void Friends_and_guests_with_an_address_share_a_lobby()
    {
        using var host = Host();
        using var a = Join(200, "A", host);
        using var b = new Peer();
        b.Net.DeviceId = 7;
        b.Net.Join("B", "127.0.0.1", host.Net.Port);
        Wait.For("B to connect", () => b.Net.State == SessionState.Connected, 6_000, host, a, b);
        Assert.Equal(new[] { "friend", "direct" }, new[] { host.Net.LinkKind(2), host.Net.LinkKind(3) });

        host.Net.Kick(3, "out");
        Wait.For("B to hear it", () => b.Net.State == SessionState.Failed, 2_000, host, a, b);
        b.Net.Friends = new FakeFriends(steam, 300);
        b.Net.JoinFriend("B", 100);
        Wait.For("B to be refused on the other way too", () => b.Net.State == SessionState.Failed, 4_000, host, a, b);
        Assert.Contains("removed you", b.Net.Error);

        host.Net.Kick(2, "out");
        Wait.For("A to hear it", () => a.Net.State == SessionState.Failed, 2_000, host, a, b);
        a.Net.JoinFriend("A", 100);
        Wait.For("A to be refused", () => a.Net.State == SessionState.Failed, 4_000, host, a, b);
        Assert.Contains("removed you", a.Net.Error);

        using var c = Join(400, "C", host);
        Assert.Equal(SessionState.Connected, c.Net.State);
    }

    [Fact]
    public void Removed_while_out_of_reach_is_removed_too()
    {
        using var host = Host();
        using var a = Join(200, "A", host);
        steam[200].Cut = true;
        Wait.For("the host to notice", () => host.Net.IsSuspended(2), 3_000, host, a);
        host.Net.Kick(2, "out");
        steam[200].Cut = false;
        a.Net.Stop();
        a.Net.JoinFriend("A", 100);
        Wait.For("A to be refused", () => a.Net.State == SessionState.Failed, 6_000, host, a);
        Assert.Contains("removed you", a.Net.Error);
    }

    [Fact]
    public void A_dropped_friend_comes_back_without_losing_or_repeating_anything()
    {
        using var host = Host();
        using var a = Join(200, "A", host);
        for (var i = 0; i < 50; i++) { host.Say(2, i); a.Say(1, i); }
        steam[200].Cut = true;
        for (var i = 50; i < 100; i++) { host.Say(2, i); a.Say(1, i); }
        Wait.For("both sides to notice", () => host.Net.IsSuspended(2) && a.Net.State == SessionState.Reconnecting, 3_000, host, a);
        steam[200].Cut = false;
        Wait.For("A to be back", () => a.Net.State == SessionState.Connected && !host.Net.IsSuspended(2), 5_000, host, a);
        for (var i = 100; i < 150; i++) { host.Say(2, i); a.Say(1, i); }
        Wait.For("everything", () => a.Got.Count >= 150 && host.Got.Count >= 150, 3_000, host, a);
        Wait.Run(200, host, a);
        Assert.Equal(Enumerable.Range(0, 150), a.From(1));
        Assert.Equal(Enumerable.Range(0, 150), host.From(2));
        Assert.Single(host.Joined);
    }

    [Fact]
    public void A_restarted_game_takes_the_place_of_the_old_one()
    {
        using var host = Host();
        using var crashed = Join(200, "A", host);
        using var again = Join(200, "A", host);
        Assert.Equal(new uint[] { 3 }, host.Net.PeerIds);
        Assert.Equal("A", host.Net.NameOf(3));
    }

    [Fact]
    public void Nobody_home_fails_with_a_reason()
    {
        using var guest = new Peer();
        guest.Net.Friends = new FakeFriends(steam, 200);
        guest.Net.JoinFriend("A", 100);
        Wait.For("the guest to give up", () => guest.Net.State == SessionState.Failed, 8_000, guest);
        Assert.Contains("Is their lobby still open", guest.Net.Error);
    }
}
