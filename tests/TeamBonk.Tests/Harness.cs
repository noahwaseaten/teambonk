using System.Net;
using System.Net.Sockets;
using TeamBonk.Common.Net;
using Xunit;

// Real sockets and real clocks: running these side by side only makes them flaky.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace TeamBonk.Tests;

/// <summary>A bad network between clients and one target: loss, latency, jitter (which reorders) and duplicates.</summary>
public sealed class BadNetwork : IDisposable
{
    private readonly UdpClient front = NewSocket();
    private readonly IPEndPoint target;
    private readonly Dictionary<IPEndPoint, UdpClient> backs = new();
    private readonly PriorityQueue<(UdpClient Via, byte[] Data, IPEndPoint To), long> wire = new();
    private readonly Random random = new(1234);
    private readonly Thread pump;
    private volatile bool stopped;

    public double Loss, Duplicate;
    public int LatencyMs, JitterMs;
    /// <summary>Nothing gets through in either direction.</summary>
    public volatile bool Cut;
    public int Carried, Lost;

    public int Port => ((IPEndPoint)front.Client.LocalEndPoint!).Port;

    public BadNetwork(int targetPort)
    {
        target = new IPEndPoint(IPAddress.Loopback, targetPort);
        pump = new Thread(Run) { IsBackground = true };
        pump.Start();
    }

    private static UdpClient NewSocket()
    {
        var socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        socket.Client.IOControl(-1744830452, new byte[4], null); // SIO_UDP_CONNRESET off: ignore ICMP port unreachable
        return socket;
    }

    private void Run()
    {
        while (!stopped)
        {
            var from = new IPEndPoint(IPAddress.Any, 0);
            while (front.Available > 0)
            {
                var data = front.Receive(ref from);
                if (!backs.TryGetValue(from, out var back))
                {
                    backs[from] = back = NewSocket();
                }

                Carry(back, data, target);
            }

            foreach (var (client, back) in backs)
            {
                while (back.Available > 0)
                {
                    Carry(front, back.Receive(ref from), client);
                }
            }

            while (wire.TryPeek(out var packet, out var due) && due <= Environment.TickCount64)
            {
                wire.Dequeue();
                packet.Via.Send(packet.Data, packet.Data.Length, packet.To);
            }

            Thread.Sleep(1);
        }
    }

    private void Carry(UdpClient via, byte[] data, IPEndPoint to)
    {
        if (Cut || random.NextDouble() < Loss)
        {
            Lost++;
            return;
        }

        Carried++;
        for (var copies = random.NextDouble() < Duplicate ? 2 : 1; copies > 0; copies--)
        {
            wire.Enqueue((via, data, to), Environment.TickCount64 + LatencyMs + random.Next(JitterMs + 1));
        }
    }

    public void Dispose()
    {
        stopped = true;
        pump.Join();
        front.Dispose();
        foreach (var back in backs.Values)
        {
            back.Dispose();
        }
    }
}

/// <summary>One player: a real transport plus everything it was told.</summary>
public sealed class Peer : IDisposable
{
    public readonly SessionTransport Net;
    public readonly List<(uint From, int Value)> Got = new();
    public readonly List<string> Joined = new(), Left = new();
    public readonly List<bool> Suspensions = new();
    public byte[]? Welcome;
    public int WelcomeCount;

    public static readonly SessionTimings Quick = new()
    {
        LinkTimeoutMs = 1_500, ReconnectGraceMs = 6_000, RetryMs = 300, ConnectTimeoutMs = 6_000, FriendConnectTimeoutMs = 6_000, DirectHeadStartMs = 1_000, AckMs = 50, PingMs = 200,
    };

    public Peer(SessionTimings? timings = null)
    {
        Net = new SessionTransport(_ => { }, timings ?? Quick);
        Net.Received += (from, data) => Got.Add((from, BitConverter.ToInt32(data)));
        Net.PeerJoined += (_, name) => Joined.Add(name);
        Net.PeerLeft += (_, reason) => Left.Add(reason);
        Net.PeerSuspended += (_, suspended) => Suspensions.Add(suspended);
        Net.Welcomed += payload => { Welcome = payload; WelcomeCount++; };
    }

    public void Say(uint to, int value, bool reliable = true) => Net.Send(to, BitConverter.GetBytes(value), reliable);
    public int[] From(uint id) => Got.Where(g => g.From == id).Select(g => g.Value).ToArray();
    public void Dispose() => Net.Dispose();
}

public static class Wait
{
    /// <summary>Polls everyone until the condition holds, or fails the test naming what was awaited.</summary>
    public static void For(string what, Func<bool> condition, int ms, params object[] everyone)
    {
        var until = Environment.TickCount64 + ms;
        while (true)
        {
            Poll(everyone);
            if (condition())
            {
                return;
            }

            Assert.True(Environment.TickCount64 < until, $"timed out waiting for: {what}");
            Thread.Sleep(2);
        }
    }

    public static void Run(int ms, params object[] everyone)
    {
        for (var until = Environment.TickCount64 + ms; Environment.TickCount64 < until; Thread.Sleep(2))
        {
            Poll(everyone);
        }
    }

    private static void Poll(object[] everyone)
    {
        foreach (var one in everyone)
        {
            (one as Peer)?.Net.Poll();
            (one as RelayServer)?.Poll();
        }
    }
}
