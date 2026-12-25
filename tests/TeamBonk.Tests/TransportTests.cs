using LiteNetLib;
using LiteNetLib.Utils;
using TeamBonk.Common;
using TeamBonk.Common.Net;
using Xunit;

namespace TeamBonk.Tests;

public class TransportTests
{
    private static readonly byte[] Hello = { 1, 2, 3 };

    private static Peer Host(string name = "Host", string server = "", int serverPort = 0)
    {
        var host = new Peer();
        Assert.True(host.Net.Host(name, Hello, port: 0, server, serverPort));
        return host;
    }

    private static Peer JoinDirect(int port, string name, params object[] others)
    {
        var client = new Peer();
        client.Net.Join(name, "127.0.0.1", port);
        Wait.For($"{name} to connect", () => client.Net.State == SessionState.Connected, 8_000, others.Append(client).ToArray());
        return client;
    }

    [Fact]
    public void Direct_join_gives_ids_names_and_the_welcome()
    {
        using var host = Host("Alex");
        using var a = JoinDirect(host.Net.Port, "Alex", host);
        using var b = JoinDirect(host.Net.Port, "<b>Sam</b>", host, a);

        Assert.Equal(Hello, a.Welcome);
        Assert.Equal(new uint[] { 2, 3 }, new[] { a.Net.LocalId, b.Net.LocalId });
        Assert.Equal("Alex 2", a.Net.LocalName); // duplicate names are told apart
        Assert.Equal("bSam/b", b.Net.LocalName); // markup cannot reach the UI
        Assert.Equal("Alex", a.Net.NameOf(SessionTransport.HostId));
        Assert.Equal("direct", host.Net.LinkKind(2));
    }

    [Fact]
    public void Reliable_messages_survive_a_bad_network_in_order_and_once()
    {
        using var host = Host();
        using var bad = new BadNetwork(host.Net.Port) { Loss = 0.15, Duplicate = 0.15, LatencyMs = 40, JitterMs = 60 };
        using var a = JoinDirect(bad.Port, "A", host);
        using var b = JoinDirect(bad.Port, "B", host, a);

        var expected = Enumerable.Range(0, 400).ToArray();
        foreach (var i in expected)
        {
            host.Say(2, i);
            host.Say(3, i);
            a.Say(1, i);
            b.Say(1, i);
            a.Say(1, -1, reliable: false);
            if (i % 10 == 0)
            {
                Wait.Run(5, host, a, b);
            }
        }

        Wait.For("all reliable messages", () => a.Got.Count >= 400 && b.Got.Count >= 400 && host.Got.Count(g => g.Value >= 0) >= 800, 30_000, host, a, b);
        Wait.Run(300, host, a, b);

        Assert.Equal(expected, a.From(1));
        Assert.Equal(expected, b.From(1));
        Assert.Equal(expected, host.From(2).Where(v => v >= 0));
        Assert.Equal(expected, host.From(3));
        Assert.True(bad.Lost > 0);
    }

    [Fact]
    public void A_dropped_link_resumes_without_losing_or_repeating_anything()
    {
        using var host = Host();
        using var bad = new BadNetwork(host.Net.Port) { LatencyMs = 10 };
        using var a = JoinDirect(bad.Port, "A", host);

        for (var i = 0; i < 50; i++) { host.Say(2, i); a.Say(1, i); }
        Wait.Run(20, host, a); // some of it is still in flight when the line goes dead
        bad.Cut = true;
        for (var i = 50; i < 100; i++) { host.Say(2, i); a.Say(1, i); }
        Wait.For("both sides to notice", () => host.Net.IsSuspended(2) && a.Net.State == SessionState.Reconnecting, 8_000, host, a);
        for (var i = 100; i < 150; i++) { host.Say(2, i); a.Say(1, i); }

        bad.Cut = false;
        Wait.For("the client to be back", () => a.Net.State == SessionState.Connected && !host.Net.IsSuspended(2), 8_000, host, a);
        for (var i = 150; i < 200; i++) { host.Say(2, i); a.Say(1, i); }
        Wait.For("everything", () => a.Got.Count >= 200 && host.Got.Count >= 200, 8_000, host, a);
        Wait.Run(200, host, a);

        Assert.Equal(Enumerable.Range(0, 200), a.From(1));
        Assert.Equal(Enumerable.Range(0, 200), host.From(2));
        Assert.Equal(1, a.WelcomeCount);
        Assert.Equal(new[] { true, false }, host.Suspensions);
        Assert.Single(host.Joined);
    }

    [Fact]
    public void A_player_who_never_returns_is_dropped_after_the_grace_time_and_the_client_gives_up()
    {
        using var host = Host();
        using var bad = new BadNetwork(host.Net.Port);
        using var a = JoinDirect(bad.Port, "A", host);
        bad.Cut = true;
        Wait.For("the host to drop them", () => host.Left.Count == 1, 12_000, host, a);
        Wait.For("the client to give up", () => a.Net.State == SessionState.Failed, 12_000, host, a);
        Assert.Equal("Lost connection to the host.", a.Net.Error);
        Assert.Empty(host.Net.PeerIds);
    }

    [Fact]
    public void Leaving_and_closing_are_noticed_at_once()
    {
        using var host = Host();
        using var a = JoinDirect(host.Net.Port, "A", host);
        using var b = JoinDirect(host.Net.Port, "B", host, a);

        a.Net.Stop();
        Wait.For("the host to see A leave", () => host.Left.Count == 1, 1_000, host, b);
        host.Net.Stop();
        Wait.For("B to see the host close", () => b.Net.State == SessionState.Failed, 1_000, b);
        Assert.Equal("The host closed the game.", b.Net.Error);
    }

    [Fact]
    public void Leaving_and_closing_are_noticed_at_once_through_the_relay()
    {
        using var server = Server(nat: false);
        using var host = Host("Host", "127.0.0.1", server.Port);
        Wait.For("a room code", () => host.Net.RoomCode.Length == 6, 4_000, server, host);
        using var a = JoinRoom(server, host, host.Net.RoomCode);
        using var b = JoinRoom(server, host, host.Net.RoomCode, a);
        Assert.Equal("relay", b.Net.LinkKind(1));

        a.Net.Stop();
        Wait.For("the host to see A leave", () => host.Left.Count == 1, 1_500, server, host, b);
        host.Net.Stop();
        Wait.For("B to see the host close", () => b.Net.State == SessionState.Failed, 1_500, server, b);
        Assert.Equal("The host closed the game.", b.Net.Error);
    }

    [Fact]
    public void A_locked_run_and_a_full_lobby_refuse_with_a_reason()
    {
        using var host = Host();
        host.Net.MaxPlayers = 2;
        using var a = JoinDirect(host.Net.Port, "A", host);
        Assert.Equal("That lobby is full. The host allows 2 players.", RefusalOf(host, a));

        host.Net.MaxPlayers = 6;
        host.Net.Locked = true;
        Assert.Equal("That run has already started. Ask the host to come back to the lobby.", RefusalOf(host, a));
    }

    [Fact]
    public void After_a_run_the_same_session_is_a_lobby_again()
    {
        using var host = Host();
        using var a = JoinDirect(host.Net.Port, "A", host);
        host.Net.Locked = true;
        Assert.Equal("That run has already started. Ask the host to come back to the lobby.", RefusalOf(host, a));

        host.Net.Locked = false;
        using var b = JoinDirect(host.Net.Port, "B", host, a);
        host.Say(a.Net.LocalId, 7);
        Wait.For("the first guest to be still connected", () => a.Got.Count == 1, 4_000, host, a, b);
        Assert.Equal(2, host.Net.PeerIds.Count());
    }

    private static string RefusalOf(Peer host, Peer other)
    {
        using var late = new Peer();
        late.Net.Join("Late", "127.0.0.1", host.Net.Port);
        Wait.For("a refusal", () => late.Net.State == SessionState.Failed, 4_000, host, other, late);
        return late.Net.Error;
    }

    [Fact]
    public void Another_protocol_version_is_told_so()
    {
        using var host = Host();
        var said = "";
        var listener = new EventBasedNetListener();
        var old = new NetManager(listener);
        listener.PeerConnectedEvent += peer =>
        {
            var w = new NetDataWriter();
            w.Put((byte)FrameKind.Hello);
            w.Put(Protocol.Version - 1);
            peer.Send(w, DeliveryMethod.ReliableOrdered);
        };
        listener.NetworkReceiveEvent += (_, reader, _, _) =>
        {
            if (reader.GetByte() == (byte)FrameKind.Refuse) said = reader.GetString();
        };
        old.Start();
        var key = new NetDataWriter();
        key.Put("TBNK1");
        old.Connect("127.0.0.1", host.Net.Port, key);
        Wait.For("the refusal", () => { old.PollEvents(); return said.Length > 0; }, 4_000, host);
        old.Stop();
        Assert.Contains("older than the host", said);
        Assert.Empty(host.Net.PeerIds);
    }

    [Fact]
    public void Garbage_does_not_disturb_a_session()
    {
        using var host = Host();
        using var a = JoinDirect(host.Net.Port, "A", host);
        using var udp = new System.Net.Sockets.UdpClient();
        var random = new Random(7);
        for (var i = 0; i < 500; i++)
        {
            var junk = new byte[random.Next(1, 200)];
            random.NextBytes(junk);
            udp.Send(junk, junk.Length, "127.0.0.1", host.Net.Port);
        }

        a.Say(1, 5);
        Wait.For("a real message after the garbage", () => host.From(2).Length == 1, 4_000, host, a);
        Assert.Single(host.Net.PeerIds);
    }

    // ---------------------------------------------------------------- rooms

    private static RelayServer Server(bool nat)
    {
        var server = new RelayServer(_ => { }) { DisableNatIntroduction = !nat };
        Assert.True(server.Start(0));
        return server;
    }

    private static Peer JoinRoom(RelayServer server, Peer host, string code, params object[] others)
    {
        var client = new Peer();
        client.Net.JoinRoom("Guest", code, "127.0.0.1", server.Port);
        Wait.For("the guest to get in", () => client.Net.State == SessionState.Connected, 8_000, others.Concat(new object[] { server, host, client }).ToArray());
        return client;
    }

    [Fact]
    public void A_room_code_finds_a_direct_route()
    {
        using var server = Server(nat: true);
        using var host = Host("Host", "127.0.0.1", server.Port);
        Wait.For("a room code", () => host.Net.RoomCode.Length == 6, 4_000, server, host);
        using var a = JoinRoom(server, host, host.Net.RoomCode.ToLowerInvariant());
        Assert.Equal("direct", a.Net.LinkKind(1));
        Assert.Single(host.Joined);
    }

    [Fact]
    public void Without_a_direct_route_the_relay_carries_everything_and_resumes()
    {
        using var server = Server(nat: false);
        using var host = Host("Host", "127.0.0.1", server.Port);
        Wait.For("a room code", () => host.Net.RoomCode.Length == 6, 4_000, server, host);

        // Only the guest's line to the server is bad.
        using var bad = new BadNetwork(server.Port) { Loss = 0.05, LatencyMs = 20, JitterMs = 30, Duplicate = 0.05 };
        using var a = new Peer();
        a.Net.JoinRoom("Guest", host.Net.RoomCode, "127.0.0.1", bad.Port);
        Wait.For("the guest to get in", () => a.Net.State == SessionState.Connected, 8_000, server, host, a);
        using var b = JoinRoom(server, host, host.Net.RoomCode, a);
        Assert.Equal("relay", a.Net.LinkKind(1));
        Assert.Equal(2, host.Joined.Count);

        for (var i = 0; i < 100; i++) { host.Say(2, i); a.Say(1, i); b.Say(1, i); }
        Wait.Run(100, server, host, a, b);
        bad.Cut = true;
        Wait.For("the drop", () => a.Net.State == SessionState.Reconnecting, 8_000, server, host, a, b);
        for (var i = 100; i < 200; i++) { host.Say(2, i); a.Say(1, i); b.Say(1, i); }
        bad.Cut = false;
        Wait.For("the return", () => a.Net.State == SessionState.Connected, 8_000, server, host, a, b);
        Wait.For("everything", () => a.Got.Count >= 200 && host.Got.Count >= 400, 15_000, server, host, a, b);

        Assert.Equal(Enumerable.Range(0, 200), a.From(1));
        Assert.Equal(Enumerable.Range(0, 200), host.From(2));
        Assert.Equal(Enumerable.Range(0, 200), host.From(3));
        Assert.True(server.RelayedBytes > 0);
    }

    /// <summary>A removed player can change what their game says about itself, but not learn the new code.</summary>
    [Fact]
    public void Removing_somebody_changes_the_room_code_and_the_others_can_still_come_back()
    {
        using var server = Server(nat: false);
        using var host = Host("Host", "127.0.0.1", server.Port);
        Wait.For("a room code", () => host.Net.RoomCode.Length == 6, 4_000, server, host);
        var old = host.Net.RoomCode;

        using var bad = new BadNetwork(server.Port);
        using var stays = new Peer();
        stays.Net.JoinRoom("Stays", old, "127.0.0.1", bad.Port);
        Wait.For("the first guest", () => stays.Net.State == SessionState.Connected, 8_000, server, host, stays);
        using var pest = new Peer();
        pest.Net.DeviceId = 1;
        pest.Net.JoinRoom("Pest", old, "127.0.0.1", server.Port);
        Wait.For("the second guest", () => pest.Net.State == SessionState.Connected, 8_000, server, host, stays, pest);

        host.Net.Kick(3, "out");
        Wait.For("another code", () => host.Net.RoomCode != old, 4_000, server, host, stays, pest);
        Assert.Equal(1, server.RoomCount);
        pest.Net.DeviceId = 2;
        pest.Net.JoinRoom("Somebody else", old, "127.0.0.1", server.Port);
        Wait.For("the refusal", () => pest.Net.State == SessionState.Failed, 8_000, server, host, stays, pest);
        Assert.Contains("earlier lobby", pest.Net.Error);

        // What the server tells somebody with the old code doesn't give the new one away.
        var told = "";
        var listener = new EventBasedNetListener();
        listener.NetworkReceiveEvent += (_, reader, _, _) => told += System.Text.Encoding.ASCII.GetString(reader.GetRemainingBytes());
        var spy = new NetManager(listener);
        spy.Start();
        var ask = new NetDataWriter();
        ask.Put(RelayServer.ConnectMagic);
        ask.Put(old);
        ask.Put("");
        ask.Put(false);
        spy.Connect("127.0.0.1", server.Port, ask);
        Wait.For("the server's answer", () => { spy.PollEvents(); return told.Length > 0; }, 4_000, server, host, stays);
        spy.Stop();
        Assert.DoesNotContain(host.Net.RoomCode, told);

        bad.Cut = true;
        Wait.For("the drop", () => stays.Net.State == SessionState.Reconnecting, 8_000, server, host, stays);
        bad.Cut = false;
        Wait.For("the return", () => stays.Net.State == SessionState.Connected, 8_000, server, host, stays);
        using var friend = JoinRoom(server, host, host.Net.RoomCode, stays);
    }

    /// <summary>After a server hiccup everyone reconnects at once, and the guest's first hello can reach a host line that is dead.</summary>
    [Fact]
    public void A_guest_who_is_back_before_the_host_still_gets_in()
    {
        var patient = Peer.Quick with { ReconnectGraceMs = 40_000, HelloTimeoutMs = 2_000 };
        using var server = Server(nat: false);
        using var hostLine = new BadNetwork(server.Port);
        using var guestLine = new BadNetwork(server.Port);
        using var host = new Peer(patient);
        Assert.True(host.Net.Host("Host", Hello, 0, "127.0.0.1", hostLine.Port));
        Wait.For("a room code", () => host.Net.RoomCode.Length == 6, 4_000, server, host);
        using var a = new Peer(patient);
        a.Net.JoinRoom("Guest", host.Net.RoomCode, "127.0.0.1", guestLine.Port);
        Wait.For("the guest to get in", () => a.Net.State == SessionState.Connected, 8_000, server, host, a);

        guestLine.Cut = true;
        Wait.For("the drop", () => a.Net.State == SessionState.Reconnecting && host.Suspensions.Count > 0, 20_000, server, host, a);
        hostLine.Cut = true;
        guestLine.Cut = false;
        Wait.Run(3_000, server, host, a);
        Assert.Equal(SessionState.Reconnecting, a.Net.State);
        hostLine.Cut = false;
        Wait.For("the return", () => a.Net.State == SessionState.Connected, 25_000, server, host, a);
        a.Say(1, 7);
        Wait.For("the game to go on", () => host.From(2).Contains(7), 3_000, server, host, a);
        Assert.Single(host.Joined);
    }

    [Fact]
    public void A_restarted_server_does_not_end_a_direct_session_and_the_room_comes_back()
    {
        var server = Server(nat: true);
        var port = server.Port;
        using var host = Host("Host", "127.0.0.1", port);
        Wait.For("a room code", () => host.Net.RoomCode.Length == 6, 4_000, server, host);
        using var a = JoinRoom(server, host, host.Net.RoomCode);

        server.Dispose();
        Wait.For("the host to notice", () => host.Net.ServerStatus.Length > 0, 15_000, host, a);
        a.Say(1, 9);
        Wait.For("the game to go on", () => host.From(2).Length == 1, 2_000, host, a);

        using var again = new RelayServer(_ => { });
        Assert.True(again.Start(port));
        Wait.For("a room on the new server", () => again.RoomCount == 1 && host.Net.ServerStatus.Length == 0, 15_000, again, host, a);
    }

    [Fact]
    public void A_wrong_code_and_a_missing_server_fail_with_a_reason()
    {
        using var server = Server(nat: true);
        using var a = new Peer();
        a.Net.JoinRoom("Guest", "ZZZZZZ", "127.0.0.1", server.Port);
        Wait.For("the refusal", () => a.Net.State == SessionState.Failed, 6_000, server, a);
        Assert.Equal("No room with that code.", a.Net.Error);

        a.Net.JoinRoom("Guest", "ZZZZZZ", "", 1);
        Assert.Equal(SessionState.Failed, a.Net.State);
        Assert.Contains("Room codes need a server", a.Net.Error);
    }

    [Fact]
    public void A_LAN_search_finds_the_host()
    {
        using var host = new Peer();
        host.Net.Host("Finder", Hello, port: 28415);
        using var a = new Peer();
        a.Net.SearchLan(28415);
        Wait.For("the LAN game", () => a.Net.LanGames.Count > 0, 4_000, host, a);
        var game = a.Net.LanGames[0];
        Assert.Equal(("Finder", host.Net.Port, 1, true, true), (game.HostName, game.Port, game.Players, game.Joinable, game.SameVersion));

        a.Net.Join("A", game.Address, game.Port);
        Wait.For("joining it", () => a.Net.State == SessionState.Connected, 6_000, host, a);
    }

    [Theory]
    [InlineData("192.168.1.5", true, "192.168.1.5", 27015)]
    [InlineData(" example.org:28000 ", true, "example.org", 28000)]
    [InlineData("localhost", true, "localhost", 27015)]
    [InlineData("ABC234", false, "", 0)]
    [InlineData("1.2.3.4:99999", false, "", 0)]
    public void Addresses_and_room_codes_are_told_apart(string text, bool isAddress, string host, int port)
    {
        Assert.Equal(isAddress, SessionTransport.TryParseAddress(text, out var h, out var p));
        if (isAddress) Assert.Equal((host, port), (h, p));
    }
}
