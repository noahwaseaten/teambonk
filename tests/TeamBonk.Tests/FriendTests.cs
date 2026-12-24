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
    /// <summary>Not on our friends list. They still have a name.</summary>
    public readonly HashSet<ulong> Strangers = new();
    public string OwnName = "";
    public int Closed;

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

    public void LetIn(Func<ulong, bool> mayTalk)
    {
        doorIsOpen = true;
        while (atTheDoor.TryDequeue(out var one))
        {
            if (mayTalk(one.From))
            {
                mail.Enqueue(one);
            }
        }
    }

    public bool HasMailFor(ulong friend) => !everyone[friend].mail.IsEmpty || !everyone[friend].atTheDoor.IsEmpty;
    public void Close(ulong friend) => Closed++;
    public bool IsFriend(ulong who) => !Strangers.Contains(who);
    public string NameOf(ulong who) => everyone.TryGetValue(who, out var other) ? other.OwnName : "";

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

    private Peer SteamHost(params ulong[] strangers)
    {
        var host = new Peer();
        var friends = new FakeFriends(steam, 100);
        friends.Strangers.UnionWith(strangers);
        host.Net.Friends = friends;
        host.Net.AccountsOnly = true;
        Assert.True(host.Net.Host("Host", new byte[] { 1 }, port: 0));
        return host;
    }

    private Peer Knock(ulong self, string claimed, string key, string trueName = "")
    {
        var guest = new Peer();
        guest.Net.Friends = new FakeFriends(steam, self) { OwnName = trueName };
        guest.Net.AccountsOnly = true;
        Assert.True(guest.Net.JoinFriend(claimed, 100, key));
        return guest;
    }

    [Fact]
    public void A_stranger_needs_the_key_and_a_friend_does_not()
    {
        using var host = SteamHost(200, 300);
        Assert.Equal(InviteCode.AccountKeyLength, host.Net.JoinKey.Length);
        using var without = Knock(200, "A", "");
        Wait.For("the stranger to be refused", () => without.Net.State == SessionState.Failed, 4_000, host, without);
        Assert.Contains("new code", without.Net.Error);
        using var with = Knock(300, "B", host.Net.JoinKey);
        Wait.For("the stranger with the key", () => with.Net.State == SessionState.Connected, 4_000, host, with);
        using var friend = Knock(400, "C", "");
        Wait.For("the friend", () => friend.Net.State == SessionState.Connected, 4_000, host, with, friend);
        Assert.Equal(300ul, host.Net.AccountOf(host.Net.PeerIds.Min()));
    }

    [Fact]
    public void A_removed_stranger_stays_out_and_the_old_key_is_worth_nothing()
    {
        using var host = SteamHost(200, 300);
        var key = host.Net.JoinKey;
        using var a = Knock(200, "A", key);
        Wait.For("A", () => a.Net.State == SessionState.Connected, 4_000, host, a);
        host.Net.Kick(2, "<size=900>out");
        Wait.For("A to hear it", () => a.Net.State == SessionState.Failed, 2_000, host, a);
        Assert.DoesNotContain("<", a.Net.Error);
        Assert.NotEqual(key, host.Net.JoinKey);

        a.Net.JoinFriend("Somebody else", 100, host.Net.JoinKey);
        Wait.For("A to be refused", () => a.Net.State == SessionState.Failed, 4_000, host, a);
        Assert.Contains("removed you", a.Net.Error);
        using var b = Knock(300, "B", key);
        Wait.For("B to be refused", () => b.Net.State == SessionState.Failed, 4_000, host, b);
        Assert.Contains("new code", b.Net.Error);
    }

    [Fact]
    public void Nobody_can_pose_as_somebody_else()
    {
        using var host = SteamHost(200);
        using var a = Knock(200, "Host's best friend", host.Net.JoinKey, trueName: "Real Name");
        Wait.For("A", () => a.Net.State == SessionState.Connected, 4_000, host, a);
        Assert.Equal("Real Name", host.Net.NameOf(2));
        Assert.Equal("Real Name", a.Net.LocalName);
    }

    [Fact]
    public void Guessing_keys_ends_in_silence()
    {
        using var host = SteamHost(200);
        for (var i = 0; i < 10; i++)
        {
            using var guess = Knock(200, "A", $"GUESS{i:000}");
            Wait.For($"answer {i}", () => guess.Net.State == SessionState.Failed, 4_000, host, guess);
        }

        using var right = Knock(200, "A", host.Net.JoinKey);
        Wait.For("no answer at all", () => right.Net.State == SessionState.Failed, 8_000, host, right);
        Assert.Contains("No answer", right.Net.Error);
        Assert.Empty(host.Net.PeerIds);
    }

    [Fact]
    public void Garbage_from_a_stranger_ends_in_silence()
    {
        using var host = SteamHost(200);
        var stranger = new FakeFriends(steam, 200);
        for (var i = 0; i < 10; i++)
        {
            stranger.Send(100, new byte[] { 1, 0, 0, 0, (byte)FrameKind.Hello }, true); // a greeting that ends right away
        }

        Wait.For("the host to read it", () => !stranger.HasMailFor(100), 4_000, host);
        using var right = Knock(200, "A", host.Net.JoinKey);
        Wait.For("no answer at all", () => right.Net.State == SessionState.Failed, 8_000, host, right);
        Assert.Contains("No answer", right.Net.Error);
    }

    [Fact]
    public void The_short_key_of_an_IP_code_lets_no_stranger_in_through_Steam()
    {
        using var host = new Peer();
        var friends = new FakeFriends(steam, 100);
        friends.Strangers.Add(200);
        host.Net.Friends = friends;
        Assert.True(host.Net.Host("Host", new byte[] { 1 }, port: 0));
        using var a = Knock(200, "A", host.Net.JoinKey);
        Wait.For("A to be refused", () => a.Net.State == SessionState.Failed, 4_000, host, a);
        Assert.Empty(host.Net.PeerIds);
    }

    [Fact]
    public void With_accounts_only_no_address_works_in_either_direction()
    {
        using var host = SteamHost();
        Assert.Equal("", host.Net.PublicCode);
        using var direct = new Peer();
        direct.Net.Join("A", "127.0.0.1", host.Net.Port);
        Wait.For("no way in by address", () => direct.Net.State == SessionState.Failed, 10_000, host, direct);

        using var guest = new Peer();
        guest.Net.AccountsOnly = true;
        Assert.False(guest.Net.Join("A", "127.0.0.1", 1234));
        Assert.False(guest.Net.JoinRoom("A", "ABCDEF", "127.0.0.1", 1234));
        Assert.False(guest.Net.JoinInvite("A", "TB-ABCD-EFGH-JKMN-PQRS"));
        guest.Net.SearchLan();
        Assert.Equal(0, guest.Net.Port);
        Assert.False(guest.Net.Host("A", new byte[] { 1 }));
        Assert.Contains("Steam isn't running", guest.Net.Error);
    }

    [Fact]
    public void A_Steam_code_carries_the_account_and_the_key()
    {
        foreach (var account in new[] { 76561197960265729ul, 76561198000000000ul, 76561197960265728ul + uint.MaxValue })
        {
            var key = InviteCode.NewKey(InviteCode.AccountKeyLength);
            var code = InviteCode.EncodeAccount(account, key);
            Assert.True(InviteCode.TryDecodeAccount($" {code.ToLowerInvariant()} ", out var read, out var readKey), code);
            Assert.Equal((account, key), (read, readKey));
            Assert.False(InviteCode.TryDecodeAccount(code[..^1] + (code[^1] == '7' ? '8' : '7'), out _, out _));
        }

        foreach (var other in new[] { "", "TS", "TB-ABCD-EFGH-JKMN-PQRS", "192.168.0.2:27015", "TS-UUUU-UUUU-UUUU-UUUU" })
        {
            Assert.False(InviteCode.TryDecodeAccount(other, out _, out _), other);
        }
    }

    [Theory]
    [InlineData("\U0001D4DD\U0001D4F8\U0001D4EA\U0001D4F1", "Noah")]
    [InlineData("\uFF21\uFF22", "AB")]
    [InlineData("a\u202Eb\u200Bc", "abc")]
    [InlineData("<b>Zo\u00EB</b>", "bZo\u00EB/b")]
    [InlineData("\u0416\u0435\u043D\u044F", "\u0416\u0435\u043D\u044F")]
    [InlineData("\u738B", "\u738B")]
    public void Names_are_made_readable(string name, string expected) => Assert.Equal(expected, SessionTransport.CleanName(name));

    [Fact]
    public void Piled_up_marks_are_cut() => Assert.True(SessionTransport.CleanName("a" + new string('\u0335', 20)).Length <= 3);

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
