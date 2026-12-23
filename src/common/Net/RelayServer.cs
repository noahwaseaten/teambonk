using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using LiteNetLib;
using LiteNetLib.Utils;

namespace TeamBonk.Common.Net
{
    public enum RelayOp : byte
    {
        /// <summary>To the host: code, secret. To a client: its slot, NAT token.</summary>
        Ready = 1,
        /// <summary>To the host: slot, NAT token.</summary>
        ClientArrived = 2,
        /// <summary>To the host: slot.</summary>
        ClientLeft = 3,
        /// <summary>To a client: the host's own connection to the server dropped.</summary>
        HostLeft = 4,
        /// <summary>Both ways: slot, payload. A client's slot is always 0, the host.</summary>
        Data = 5,
        /// <summary>From the host, who removed somebody: the room needs another code. Answered with Ready.</summary>
        NewCode = 6,
    }

    /// <summary>
    /// Room codes, NAT introduction and relay fallback on one UDP port. It never looks inside game traffic and only ever
    /// forwards between a room's host and that room's clients.
    /// </summary>
    public sealed class RelayServer : IDisposable
    {
        public const string ConnectMagic = "TBRS1";
        public const int DefaultPort = 27100;

        private const int MaxRooms = 2000;
        private const int MaxClientsPerRoom = 8;
        private const int MaxConnectionsPerAddress = 32;
        private const int MaxOldCodes = 8;
        private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

        private sealed class Room
        {
            /// <summary>For NAT tokens, which every client sees: they must not tell the code.</summary>
            public readonly string Id = Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
            public string Code = "";
            /// <summary>Still lead here, for players who lost their connection. The host lets nobody new in with one.</summary>
            public readonly Queue<string> OldCodes = new();
            public string Secret = "";
            public NetPeer? Host;
            public long HostLostAt;
            public uint NextSlot = 1;
            public readonly Dictionary<uint, NetPeer> Clients = new();
        }

        private sealed class Member
        {
            public Room Room = null!;
            public uint Slot;
        }

        private readonly record struct NatHalf(IPEndPoint Local, IPEndPoint Remote, long At);

        private readonly Dictionary<string, Room> rooms = new();
        private readonly Dictionary<string, Room> oldCodes = new();
        private readonly HashSet<string> roomIds = new();
        private readonly Dictionary<string, NatHalf> natWaiting = new();
        private readonly EventBasedNetListener listener = new();
        private readonly EventBasedNatPunchListener nat = new();
        private readonly NetManager net;
        private readonly Action<string> log;

        /// <summary>How long a room outlives its host's connection, so the host can reclaim the same code.</summary>
        public int HostGraceMs { get; init; } = 60_000;

        /// <summary>Test hook: behave like a NAT that can never be punched.</summary>
        public bool DisableNatIntroduction { get; set; }

        public int RoomCount => rooms.Count;
        public long RelayedBytes { get; private set; }
        public int Port => net.LocalPort;
        public NetManager Net => net;

        public RelayServer(Action<string> log)
        {
            this.log = log;
            net = new NetManager(listener) { NatPunchEnabled = true, UpdateTime = 2, DisconnectTimeout = 10_000, IPv6Enabled = false };

            listener.ConnectionRequestEvent += OnConnectionRequest;
            listener.NetworkReceiveEvent += OnReceive;
            listener.PeerDisconnectedEvent += (peer, _) => OnDisconnected(peer);
            nat.NatIntroductionRequest += OnNatRequest;
        }

        public bool Start(int port)
        {
            if (!net.Start(port))
            {
                return false;
            }

            net.NatPunchModule.Init(nat);
            return true;
        }

        public void Poll()
        {
            net.PollEvents();
            net.NatPunchModule.PollEvents();

            var now = Environment.TickCount64;
            foreach (var room in rooms.Values.Where(r => r.Host == null && now - r.HostLostAt > HostGraceMs).ToList())
            {
                Close(room, "host did not return");
            }

            foreach (var key in natWaiting.Where(w => now - w.Value.At > 10_000).Select(w => w.Key).ToList())
            {
                natWaiting.Remove(key);
            }
        }

        public void Dispose() => net.Stop();

        private void OnConnectionRequest(ConnectionRequest request)
        {
            try
            {
                var data = request.Data;
                if (data.GetString(16) != ConnectMagic)
                {
                    Reject(request, "This server speaks a different version. Update TeamBonk or the server.");
                    return;
                }

                if (net.ConnectedPeerList.Count(p => p.Address.Equals(request.RemoteEndPoint.Address)) >= MaxConnectionsPerAddress)
                {
                    Reject(request, "Too many connections from your address.");
                    return;
                }

                var code = data.GetString(16).ToUpperInvariant();
                var secret = data.GetString(64);
                var isHost = data.GetBool();
                var room = rooms.GetValueOrDefault(code) ?? oldCodes.GetValueOrDefault(code);

                if (isHost)
                {
                    AcceptHost(request, room, secret);
                }
                else
                {
                    AcceptClient(request, room);
                }
            }
            catch (Exception ex)
            {
                // Untrusted input: a malformed request must never take the server down.
                log($"bad connection request from {request.RemoteEndPoint}: {ex.Message}");
                request.RejectForce();
            }
        }

        private void AcceptHost(ConnectionRequest request, Room? room, string secret)
        {
            if (room != null && room.Secret != secret)
            {
                Reject(request, "That room belongs to someone else.");
                return;
            }

            if (room == null)
            {
                if (rooms.Count >= MaxRooms)
                {
                    Reject(request, "The server is full.");
                    return;
                }

                room = new Room { Code = NewCode(), Secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)) };
                rooms[room.Code] = room;
                roomIds.Add(room.Id);
            }

            var peer = request.Accept();
            var previous = room.Host;
            room.Host = peer;
            peer.Tag = new Member { Room = room, Slot = 0 };
            previous?.Disconnect();

            Send(peer, RelayOp.Ready, w => { w.Put(room.Code); w.Put(room.Secret); });
            log($"room {room.Code}: host connected ({rooms.Count} room(s))");
        }

        private void AcceptClient(ConnectionRequest request, Room? room)
        {
            if (room == null)
            {
                Reject(request, "No room with that code.");
                return;
            }

            if (room.Host == null)
            {
                Reject(request, "The host is not connected right now.");
                return;
            }

            if (room.Clients.Count >= MaxClientsPerRoom)
            {
                Reject(request, "That room is full.");
                return;
            }

            var slot = room.NextSlot++;
            var token = $"{room.Id}:{slot}:{Convert.ToHexString(RandomNumberGenerator.GetBytes(8))}";
            var peer = request.Accept();
            peer.Tag = new Member { Room = room, Slot = slot };
            room.Clients[slot] = peer;

            Send(peer, RelayOp.Ready, w => { w.Put(slot); w.Put(token); });
            Send(room.Host, RelayOp.ClientArrived, w => { w.Put(slot); w.Put(token); });
        }

        private void OnNatRequest(IPEndPoint local, IPEndPoint remote, string token)
        {
            if (DisableNatIntroduction || token.Length > 64 || natWaiting.Count > MaxRooms * 4)
            {
                return;
            }

            // Only tokens this server issued to a live room.
            if (!roomIds.Contains(token.Split(':')[0]))
            {
                return;
            }

            if (!natWaiting.TryGetValue(token, out var other))
            {
                natWaiting[token] = new NatHalf(local, remote, Environment.TickCount64);
                return;
            }

            if (other.Remote.Equals(remote))
            {
                return;
            }

            natWaiting.Remove(token);
            net.NatPunchModule.NatIntroduce(other.Local, other.Remote, local, remote, token);
        }

        private void OnReceive(NetPeer from, NetPacketReader reader, byte channel, DeliveryMethod method)
        {
            if (from.Tag is Member { Slot: 0 } host && reader.AvailableBytes == 1 && (RelayOp)reader.PeekByte() == RelayOp.NewCode)
            {
                ChangeCode(host.Room, from);
                return;
            }

            if (from.Tag is not Member member || reader.AvailableBytes < 5 || (RelayOp)reader.GetByte() != RelayOp.Data)
            {
                return;
            }

            var slot = reader.GetUInt();
            var fromHost = member.Slot == 0;
            var target = fromHost ? member.Room.Clients.GetValueOrDefault(slot) : member.Room.Host;
            if (target == null)
            {
                return;
            }

            // A client cannot claim another slot: the server stamps its own.
            var writer = new NetDataWriter();
            writer.Put((byte)RelayOp.Data);
            writer.Put(fromHost ? 0u : member.Slot);
            writer.Put(reader.GetRemainingBytesSegment());

            if (method == DeliveryMethod.Unreliable && writer.Length > target.GetMaxSinglePacketSize(method))
            {
                method = DeliveryMethod.ReliableUnordered;
            }

            target.Send(writer, method);
            RelayedBytes += writer.Length;
        }

        private void ChangeCode(Room room, NetPeer host)
        {
            if (!ReferenceEquals(room.Host, host))
            {
                return;
            }

            rooms.Remove(room.Code);
            oldCodes[room.Code] = room;
            room.OldCodes.Enqueue(room.Code);
            if (room.OldCodes.Count > MaxOldCodes)
            {
                oldCodes.Remove(room.OldCodes.Dequeue());
            }

            room.Code = NewCode();
            rooms[room.Code] = room;
            Send(host, RelayOp.Ready, w => { w.Put(room.Code); w.Put(room.Secret); });
        }

        private void OnDisconnected(NetPeer peer)
        {
            if (peer.Tag is not Member member)
            {
                return;
            }

            var room = member.Room;
            if (member.Slot != 0)
            {
                room.Clients.Remove(member.Slot);
                if (room.Host != null)
                {
                    Send(room.Host, RelayOp.ClientLeft, w => w.Put(member.Slot));
                }

                return;
            }

            // A reclaimed room already has a new host.
            if (!ReferenceEquals(room.Host, peer))
            {
                return;
            }

            room.Host = null;
            room.HostLostAt = Environment.TickCount64;
            foreach (var client in room.Clients.Values)
            {
                Send(client, RelayOp.HostLeft, _ => { });
            }

            log($"room {room.Code}: host lost, holding the code for {HostGraceMs / 1000}s");
        }

        private void Close(Room room, string why)
        {
            rooms.Remove(room.Code);
            roomIds.Remove(room.Id);
            foreach (var old in room.OldCodes)
            {
                oldCodes.Remove(old);
            }

            foreach (var client in room.Clients.Values.ToList())
            {
                client.Disconnect();
            }

            log($"room {room.Code}: closed, {why} ({rooms.Count} left)");
        }

        private string NewCode()
        {
            while (true)
            {
                var code = string.Concat(Enumerable.Range(0, 6).Select(_ => CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)]));
                if (!rooms.ContainsKey(code) && !oldCodes.ContainsKey(code))
                {
                    return code;
                }
            }
        }

        private static void Send(NetPeer peer, RelayOp op, Action<NetDataWriter> body)
        {
            var writer = new NetDataWriter();
            writer.Put((byte)op);
            body(writer);
            peer.Send(writer, DeliveryMethod.ReliableOrdered);
        }

        private static void Reject(ConnectionRequest request, string reason)
        {
            var writer = new NetDataWriter();
            writer.Put(reason);
            request.Reject(writer);
        }
    }
}
