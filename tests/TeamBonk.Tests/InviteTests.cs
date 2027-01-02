using System.Net;
using System.Net.Sockets;
using LiteNetLib;
using LiteNetLib.Utils;
using TeamBonk.Common.Net;
using Xunit;

namespace TeamBonk.Tests;

public class InviteTests
{
    [Fact]
    public void Codes_survive_typing_and_mistakes_are_noticed()
    {
        var random = new Random(5);
        for (var i = 0; i < 500; i++)
        {
            var bytes = new byte[4];
            random.NextBytes(bytes);
            var address = new IPEndPoint(new IPAddress(bytes), random.Next(1, 65536));
            var sent = i % 2 == 0 ? "" : InviteCode.NewKey();
            var code = InviteCode.Encode(address, reply: i % 2 == 0, sent);
            Assert.True(InviteCode.TryDecode($" {code.ToLowerInvariant().Replace("-", " ")} ", out var read, out var reply, out var key));
            Assert.Equal((address, i % 2 == 0, sent), (read, reply, key));

            var at = code.Length - 1 - random.Next(4);
            var wrong = code[..at] + (code[at] == '7' ? '8' : '7') + code[(at + 1)..];
            Assert.False(InviteCode.TryDecode(wrong, out _, out _, out _));
        }

        Assert.False(InviteCode.TryDecode("192.168.0.10:27015", out _, out _, out _));
        Assert.False(InviteCode.TryDecode("K7QX2", out _, out _, out _));
        Assert.False(InviteCode.TryDecode(null, out _, out _, out _));
    }

    [Fact]
    public void A_code_is_found_in_a_copied_message()
    {
        for (var i = 0; i < 50; i++)
        {
            var code = InviteCode.Encode(new IPEndPoint(IPAddress.Parse("203.0.113.7"), 27015 + i), reply: i % 2 == 0, i % 2 == 0 ? "" : InviteCode.NewKey());
            Assert.Equal(code, InviteCode.FindIn(code));
            Assert.Equal(code, InviteCode.FindIn($"join me: {code}, we are waiting\n"));
        }

        Assert.Equal("play.example.org:27100", InviteCode.FindIn("play.example.org:27100"));
        Assert.Equal("K7QX2", InviteCode.FindIn("K7QX2"));
    }

    /// <summary>Lets in only who was written to first, like the router in most homes.</summary>
    private static Func<IPEndPoint, bool, bool> HomeRouter()
    {
        var known = new HashSet<int>();
        return (who, incoming) =>
        {
            lock (known)
            {
                return incoming ? known.Contains(who.Port) : known.Add(who.Port) || true;
            }
        };
    }

    [Fact]
    public void Two_players_behind_routers_meet_with_an_invite_and_a_reply_and_no_server()
    {
        using var stun = new FakeStun();
        using var host = new Peer();
        using var guest = new Peer();
        foreach (var peer in new[] { host, guest })
        {
            peer.Net.StunServers = $"127.0.0.1:{stun.Port}";
            peer.Net.Router = HomeRouter();
        }

        Assert.True(host.Net.Host("Host", new byte[] { 1 }, port: 0));
        Wait.For("the invite", () => host.Net.PublicCode.Length > 0, 5_000, host);
        Assert.StartsWith("TB-", host.Net.PublicCode);

        Assert.True(guest.Net.JoinInvite("Guest", host.Net.PublicCode));
        Wait.For("the reply", () => guest.Net.PublicCode.Length > 0, 5_000, host, guest);
        Assert.StartsWith("RE-", guest.Net.PublicCode);

        // The host's router still refuses the guest.
        Wait.Run(2_000, host, guest);
        Assert.Equal(SessionState.Connecting, guest.Net.State);

        Assert.False(host.Net.AcceptReply(host.Net.PublicCode));
        Assert.True(host.Net.AcceptReply(guest.Net.PublicCode));
        Wait.For("the guest to get in", () => guest.Net.State == SessionState.Connected && host.Joined.Count == 1, 8_000, host, guest);

        host.Say(2, 42);
        guest.Say(1, 43);
        Wait.For("messages both ways", () => guest.Got.Count == 1 && host.Got.Count == 1, 3_000, host, guest);
        Assert.False(host.Net.IsHardToReach);
    }

    [Fact]
    public void The_reply_finds_its_own_way_through_the_message_service()
    {
        using var stun = new FakeStun();
        using var service = new FakeNtfy();
        using var host = new Peer();
        using var guest = new Peer();
        foreach (var peer in new[] { host, guest })
        {
            peer.Net.StunServers = $"127.0.0.1:{stun.Port}";
            peer.Net.ReplyService = service.Address;
            peer.Net.Router = HomeRouter();
        }

        Assert.True(host.Net.Host("Host", new byte[] { 1 }, port: 0));
        Wait.For("the host to listen", () => service.Listeners == 1, 5_000, host);
        Assert.True(guest.Net.JoinInvite("Guest", host.Net.PublicCode));
        Assert.False(guest.Net.NeedsReplyByHand);
        Wait.For("the guest to get in", () => guest.Net.State == SessionState.Connected && host.Joined.Count == 1, 8_000, host, guest);
    }

    /// <summary>Hands every message on to whoever listens at the same address, like ntfy.</summary>
    private sealed class FakeNtfy : IDisposable
    {
        private readonly HttpListener http = new();
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, HttpListenerResponse> listening = new();
        public string Address { get; }
        public int Listeners => listening.Count;

        public FakeNtfy()
        {
            using (var free = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            {
                Address = $"http://localhost:{((IPEndPoint)free.Client.LocalEndPoint!).Port}/";
            }

            http.Prefixes.Add(Address);
            http.Start();
            _ = Task.Run(async () =>
            {
                while (http.IsListening)
                {
                    var call = await http.GetContextAsync();
                    var path = call.Request.Url!.AbsolutePath;
                    if (call.Request.HttpMethod == "GET")
                    {
                        call.Response.SendChunked = true;
                        call.Response.OutputStream.Write("\n"u8);
                        call.Response.OutputStream.Flush();
                        listening[path] = call.Response;
                        continue;
                    }

                    using var body = new StreamReader(call.Request.InputStream);
                    var text = System.Text.Encoding.ASCII.GetBytes(body.ReadToEnd() + "\n");
                    if (listening.TryGetValue(path + "/raw", out var listener))
                    {
                        listener.OutputStream.Write(text);
                        listener.OutputStream.Flush();
                    }

                    call.Response.Close();
                }
            });
        }

        public void Dispose() => http.Abort();
    }

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("192.168.1.5", true)]
    [InlineData("172.20.0.3", true)]
    [InlineData("26.10.20.30", true)]
    [InlineData("172.32.0.3", false)]
    [InlineData("84.115.1.2", false)]
    public void Only_a_near_address_needs_no_code(string address, bool nearby) =>
        Assert.Equal(nearby, SessionTransport.IsNearby(IPAddress.Parse(address)));

    [Fact]
    public void Every_lobby_has_a_new_code_and_a_removed_player_stays_out()
    {
        using var stun = new FakeStun();
        using var host = new Peer();
        host.Net.StunServers = $"127.0.0.1:{stun.Port}";
        var codes = new HashSet<string>();
        for (var i = 0; i < 3; i++)
        {
            Assert.True(host.Net.Host("Host", new byte[] { 1 }, port: 0));
            Wait.For("the invite", () => host.Net.PublicCode.Length > 0, 5_000, host);
            codes.Add(host.Net.PublicCode[^4..]);
        }

        Assert.Equal(3, codes.Count);
        using var guest = new Peer();
        guest.Net.Join("Guest", "127.0.0.1", host.Net.Port);
        Wait.For("the guest to get in", () => guest.Net.State == SessionState.Connected, 5_000, host, guest);
        host.Net.Kick(2, "out");
        Assert.DoesNotContain(host.Net.PublicCode[^4..], codes);
        Wait.For("the guest to hear it", () => guest.Net.State == SessionState.Failed, 3_000, host, guest);
        guest.Net.Join("Guest", "127.0.0.1", host.Net.Port);
        Wait.For("the guest to be refused", () => guest.Net.State == SessionState.Failed, 5_000, host, guest);
        Assert.Contains("removed you", guest.Net.Error);
    }

    [Fact]
    public void Nobody_can_try_every_code()
    {
        using var stun = new FakeStun();
        using var host = new Peer(new SessionTimings { HelloTimeoutMs = 1_000 });
        host.Net.StunServers = $"127.0.0.1:{stun.Port}";
        host.Net.TrustNearby = false;
        Assert.True(host.Net.Host("Host", new byte[] { 1 }, port: 0));
        Wait.For("the invite", () => host.Net.PublicCode.Length > 0, 5_000, host);
        Assert.True(InviteCode.TryDecode(host.Net.PublicCode, out _, out _, out var right));

        // One connection gets one answer, however often it asks, and is closed.
        var answers = 0;
        var closed = false;
        var listener = new EventBasedNetListener();
        listener.NetworkReceiveEvent += (_, _, _, _) => answers++;
        listener.PeerDisconnectedEvent += (_, _) => closed = true;
        var stranger = new NetManager(listener);
        stranger.Start();
        var hello = new NetDataWriter();
        hello.Put((byte)FrameKind.Hello);
        hello.Put(TeamBonk.Common.Protocol.Version);
        hello.Put("Stranger");
        hello.Put(0ul);
        hello.Put(0u);
        hello.Put("????");
        hello.Put(7ul);
        var knock = new NetDataWriter();
        knock.Put("TBNK1");
        var peer = stranger.Connect("127.0.0.1", host.Net.Port, knock);
        for (var until = Environment.TickCount64 + 4_000; !closed && Environment.TickCount64 < until; Thread.Sleep(5))
        {
            stranger.PollEvents();
            host.Net.Poll();
            peer.Send(hello, DeliveryMethod.ReliableOrdered);
        }

        stranger.Stop();
        Assert.True(closed);
        Assert.Equal(1, answers);

        void Try(string key, SessionState expected)
        {
            using var guest = new Peer();
            var address = new IPEndPoint(IPAddress.Loopback, host.Net.Port);
            Assert.True(guest.Net.JoinInvite("Guest", InviteCode.Encode(address, reply: false, key)));
            Wait.For($"{expected}", () => guest.Net.State == expected, 5_000, host, guest);
        }

        var wrong = right == "AAAA" ? "BBBB" : "AAAA";
        for (var i = 0; i < 8; i++)
        {
            Try(wrong, SessionState.Failed);
        }

        Try(right, SessionState.Connected); // nine wrong ones so far
        Try(wrong, SessionState.Failed);
        Try(right, SessionState.Failed);
    }

    [Fact]
    public void Wrong_codes_and_hidden_addresses_are_refused_with_a_reason()
    {
        var address = new IPEndPoint(IPAddress.Loopback, 5000);
        using var guest = new Peer();
        Assert.False(guest.Net.JoinInvite("Guest", InviteCode.Encode(address, reply: true)));
        Assert.Contains("reply code", guest.Net.Error);
        Assert.False(guest.Net.JoinInvite("Guest", "TB-00000-0000-000"));
        Assert.Contains("isn't right", guest.Net.Error);

        guest.Net.RelayOnly = true;
        Assert.False(guest.Net.JoinInvite("Guest", InviteCode.Encode(address, reply: false, InviteCode.NewKey())));
        Assert.Contains("RelayOnly", guest.Net.Error);
    }

    /// <summary>Tells everyone the address it sees.</summary>
    private sealed class FakeStun : IDisposable
    {
        private readonly UdpClient socket = new(new IPEndPoint(IPAddress.Loopback, 0));
        public int Port => ((IPEndPoint)socket.Client.LocalEndPoint!).Port;

        public FakeStun() => _ = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    var ask = await socket.ReceiveAsync();
                    Assert.Equal(20, ask.Buffer.Length);
                    var answer = new byte[32];
                    ask.Buffer.CopyTo(answer, 0);
                    answer[0] = 1; answer[1] = 1; answer[3] = 12;
                    answer[21] = 0x20; answer[23] = 8; answer[25] = 1;
                    answer[26] = (byte)(ask.RemoteEndPoint.Port >> 8 ^ 0x21);
                    answer[27] = (byte)(ask.RemoteEndPoint.Port ^ 0x12);
                    var ip = ask.RemoteEndPoint.Address.GetAddressBytes();
                    for (var i = 0; i < 4; i++) answer[28 + i] = (byte)(ip[i] ^ ask.Buffer[4 + i]);
                    await socket.SendAsync(answer, 32, ask.RemoteEndPoint);
                }
            }
            catch (Exception ex) when (ex is ObjectDisposedException or SocketException)
            {
            }
        });

        public void Dispose() => socket.Dispose();
    }
}
