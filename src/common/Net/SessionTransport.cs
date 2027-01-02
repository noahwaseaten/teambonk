using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using LiteNetLib;
using LiteNetLib.Utils;

namespace TeamBonk.Common.Net
{
    public enum SessionState
    {
        Idle,
        Connecting,
        Connected,
        /// <summary>The link dropped; retrying inside the grace window without losing the session.</summary>
        Reconnecting,
        Failed,
    }

    public sealed record SessionTimings
    {
        public int LinkTimeoutMs { get; init; } = 7_000;
        /// <summary>How long a dropped player keeps their place: long enough for a router to restart.</summary>
        public int ReconnectGraceMs { get; init; } = 120_000;
        public int RetryMs { get; init; } = 2_000;
        public int ConnectTimeoutMs { get; init; } = 15_000;
        /// <summary>The first way through Steam's network can take a while to find.</summary>
        public int FriendConnectTimeoutMs { get; init; } = 30_000;
        /// <summary>Head start for a direct or punched link before the relay is used.</summary>
        public int DirectHeadStartMs { get; init; } = 3_500;
        public int HelloTimeoutMs { get; init; } = 6_000;
        public int AckMs { get; init; } = 250;
        public int PingMs { get; init; } = 1_000;
    }

    public sealed record LanGame(string Address, int Port, string HostName, int Players, int MaxPlayers, bool Joinable, bool SameVersion)
    {
        internal long SeenAt { get; init; }
    }

    /// <summary>
    /// A co-op session over LiteNetLib with no engine dependency. The host assigns every identity, so direct, NAT-punched and
    /// relayed players are the same thing above this class. Events are raised from <see cref="Poll"/> on its calling thread.
    /// </summary>
    public sealed class SessionTransport : IDisposable
    {
        public const int DefaultPort = 27015;
        /// <summary>Ports a LAN search covers, so several copies on one PC are found.</summary>
        public const int LanPortSpan = 4;
        public const uint HostId = 1;
        public const int MaxNameLength = 24;

        private const string PeerMagic = "TBNK1";
        private const string LanAsk = "TBLAN?";
        private const string LanHere = "TBLAN!";

        /// <summary>
        /// One way to reach a peer: its own connection, a slot behind the relay server, or a friend. For a friend the slot is a number
        /// the guest makes up for each attempt, so that nothing left over from an earlier one is mistaken for the present.
        /// </summary>
        private readonly record struct Link(NetPeer? Peer, uint Slot, bool Relayed, ulong Friend = 0);

        private sealed class Remote
        {
            public uint Id;
            public string Name = "";
            public ulong Account;
            public ulong Token;
            public readonly HashSet<string> KnownAs = new();
            public Link? Link;
            public readonly ReliableChannel Channel = new();
            public readonly object Gate = new();
            public long SuspendedAt;
            public long LastAckAt;
            public long LastPingAt;
            public int RttMs = -1;
        }

        private readonly Action<string> log;
        private readonly SessionTimings timings;
        private readonly EventBasedNetListener listener = new();
        private readonly EventBasedNatPunchListener nat = new();
        private readonly ConcurrentDictionary<uint, Remote> remotes = new();
        private readonly Dictionary<Link, uint> idByLink = new();
        private readonly Dictionary<Link, long> awaitingHello = new();
        private readonly Dictionary<string, LanGame> lanGames = new();
        private NetManager? net;

        // Host
        private byte[] welcome = Array.Empty<byte>();
        private uint nextId = HostId + 1;

        // Rendezvous server
        private NetPeer? server;
        private string serverHost = "";
        private int serverPort;
        private string roomSecret = "";
        private long nextServerTryAt;
        private bool relayReady;

        // Client
        private string directHost = "";
        private int directPort;
        private NetPeer? directPeer;
        private long connectDeadline;
        private long nextTryAt;
        private long relayAllowedAt;
        /// <summary>Once a hello went through the relay a late direct link must not introduce the same player twice.</summary>
        private bool helloOnRelay;
        private ulong resumeToken;

        /// <summary>Guest: proves to this host, and only to this one, whose place in the run this is. Worth saving for the case of a crash.</summary>
        public ulong Place => resumeToken;

        /// <summary>Guest, before joining: the <see cref="Place"/> of the run to go back to, or 0.</summary>
        public ulong ReturnTo { get; set; }
        private Task<IPAddress?>? lookup;
        private bool lookupIsServer;

        public SessionTransport(Action<string> log, SessionTimings? timings = null)
        {
            this.log = log;
            this.timings = timings ?? new SessionTimings();

            listener.ConnectionRequestEvent += OnConnectionRequest;
            listener.PeerConnectedEvent += OnPeerConnected;
            listener.PeerDisconnectedEvent += OnPeerDisconnected;
            listener.NetworkReceiveEvent += OnReceive;
            listener.NetworkReceiveUnconnectedEvent += OnUnconnected;
            nat.NatIntroductionSuccess += OnNatSuccess;
        }

        public SessionState State { get; private set; } = SessionState.Idle;
        public bool IsHost { get; private set; }
        public uint LocalId { get; private set; }
        public string LocalName { get; private set; } = "Player";
        public string Error { get; private set; } = "";
        public string RoomCode { get; private set; } = "";
        /// <summary>Why there is no room code, when there is none.</summary>
        public string ServerStatus { get; private set; } = "";
        public int Port => net?.LocalPort ?? 0;
        /// <summary>
        /// This computer's address on the network that leads outside. The first address in the list is often a VPN's or a virtual
        /// machine's, which friends cannot reach. Connecting a UDP socket only picks the route; nothing is sent.
        /// </summary>
        public static string LocalAddress
        {
            get
            {
                try
                {
                    using var probe = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                    probe.Connect(IPAddress.Parse("192.0.2.1"), 9);
                    return ((IPEndPoint)probe.LocalEndPoint!).Address.ToString();
                }
                catch (SocketException)
                {
                    return NetUtils.GetLocalIp(LocalAddrType.IPv4); // no network at all
                }
            }
        }

        public int MaxPlayers { get; set; } = 6;
        /// <summary>Host: set once the run starts. Only returning players are let in afterwards.</summary>
        public bool Locked
        {
            get => locked;
            set
            {
                locked = value;
                gone.Clear();
            }
        }

        private bool locked;

        /// <summary>Host: who was in this run and is not any more. They can come back to it, under the same id.</summary>
        private readonly List<Remote> gone = new();
        /// <summary>Never use a direct or punched link (tests, or players who want to hide their address).</summary>
        public bool RelayOnly { get; set; }

        /// <summary>
        /// Everything goes through <see cref="Friends"/>: no address is asked for, shown, searched or listened on, so nobody in the lobby
        /// can learn anybody's. Set before hosting or joining.
        /// </summary>
        public bool AccountsOnly { get; set; }

        /// <summary>Host: what a player who is not a friend needs to get in.</summary>
        public string JoinKey => IsHost ? joinKey : "";

        private string NewJoinKey() => InviteCode.NewKey(AccountsOnly ? InviteCode.AccountKeyLength : InviteCode.KeyLength);

        // ---------------------------------------------------------------- invites without a server

        /// <summary>"host:port" of public STUN servers, separated by commas. Empty: no invite codes, and nobody outside is asked.</summary>
        public string StunServers { get; set; } = "";
        /// <summary>An ntfy server that carries reply codes, see <see cref="ReplyMailbox"/>. Empty: players send them by hand.</summary>
        public string ReplyService { get; set; } = "";
        /// <summary>Tests: stands in for a home router. See <see cref="StunLayer.Router"/>.</summary>
        public Func<IPEndPoint, bool, bool>? Router { get; set; }

        /// <summary>Host: the invite for friends. Guest: the reply the host needs. Empty until our public address is known.</summary>
        public string PublicCode => UsesPublicCode && stun?.Address is { } address ? InviteCode.Encode(address, reply: !IsHost, IsHost ? joinKey : "") : "";

        /// <summary>This connection probably cannot be reached directly, whatever codes are exchanged.</summary>
        public bool IsHardToReach => UsesPublicCode && stun?.Varies == true;

        /// <summary>Guest: an invite code is being used, so the host may have to enter our reply.</summary>
        public bool IsJoiningByInvite { get; private set; }

        /// <summary>Guest: the host should be in by now if the reply had reached them, so offer to send it by hand.</summary>
        public bool NeedsReplyByHand => IsJoiningByInvite && State == SessionState.Connecting
            && (ReplyService.Length == 0 || Now > connectDeadline - InviteWaitMs + ReplyByHandAfterMs);

        private bool UsesPublicCode => !AccountsOnly && net != null && StunServers.Length > 0 && (IsHost ? serverHost.Length == 0 : IsJoiningByInvite);

        /// <summary>
        /// Host: what an invite of this lobby proves. Guest: the one we were given. An address hardly ever changes, so knowing it from
        /// an earlier evening must not be enough.
        /// </summary>
        private string joinKey = "";

        /// <summary>Host: removed by hand, so not wanted back in this lobby.</summary>
        private readonly HashSet<string> removed = new();

        /// <summary>Guest: the same for every route and every start of the game, so that a removed player stays out by any of them.</summary>
        public ulong DeviceId { get; set; }

        /// <summary>What a player says about their device is only added to what they cannot choose: their Steam account or address.</summary>
        private static IEnumerable<string> WhoIs(Link link, ulong device)
        {
            if (device != 0)
            {
                yield return $"device {device}";
            }

            if (link.Friend != 0)
            {
                yield return $"friend {link.Friend}";
            }
            else if (!link.Relayed)
            {
                yield return link.Peer!.Address.ToString();
            }
        }

        /// <summary>Four letters are only safe while nobody can try them all. Enough for a friend who pastes an old code a few times.</summary>
        private const int MaxWrongKeys = 10;
        private readonly Dictionary<string, int> wrongKeys = new();
        private static string Knocker(Link link) => link.Friend != 0 ? $"friend {link.Friend}" : link.Relayed ? $"slot {link.Slot}" : link.Peer!.Address.ToString();

        /// <summary>Somebody who was turned away this often is not even answered any more.</summary>
        private bool IsIgnored(Link link) => wrongKeys.GetValueOrDefault(Knocker(link)) >= MaxWrongKeys;

        private void CountRefusal(Link link) => wrongKeys[Knocker(link)] = wrongKeys.GetValueOrDefault(Knocker(link)) + 1;

        /// <summary>Host: when an account was last turned away. Each new attempt counts as another line, and those must not pile up.</summary>
        private readonly Dictionary<ulong, long> quietUntil = new();
        private const int QuietMs = 1_000;

        /// <summary>However much somebody sends, a frame of the game ends. The rest waits.</summary>
        private const int MaxMessagesPerPoll = 2_000;

        /// <summary>What another computer says is drawn as rich text, like names.</summary>
        private static string Plain(string text) => text.Replace("<", "").Replace(">", "").Trim();

        /// <summary>Host: a removed player knows this room code, so it lets nobody in until the server has given out another.</summary>
        private string burntCode = "";

        /// <summary>Test hook: treat the own computer like a stranger.</summary>
        public bool TrustNearby { get; set; } = true;

        /// <summary>Friends and the own network speak for themselves. Without invite codes an address is all there is.</summary>
        private bool MayKnock(Link link, string key) =>
            link.Friend != 0 ? Friends!.IsFriend(link.Friend) || (AccountsOnly && key == joinKey && !IsIgnored(link)) : // the key in an IP code is shorter
            (!link.Relayed && (StunServers.Length == 0 || (TrustNearby && IsNearby(link.Peer!.Address)))) ||
            (!IsIgnored(link) && ((key == joinKey && !link.Relayed) || (RoomCode.Length > 0 && key == RoomCode && key != burntCode)));

        /// <summary>The own computer, a home network, or a VPN that friends share.</summary>
        public static bool IsNearby(IPAddress address)
        {
            var b = address.MapToIPv4().GetAddressBytes();
            return b[0] is 127 or 10 or 25 or 26 || (b[0] == 192 && b[1] == 168) || (b[0] == 172 && b[1] is >= 16 and < 32) || (b[0] == 169 && b[1] == 254)
                || (b[0] == 100 && b[1] is >= 64 and < 128);
        }

        /// <summary>Long enough to send a code through a chat and back.</summary>
        private const int InviteWaitMs = 300_000;
        private const int ReplyByHandAfterMs = 12_000;
        private const int RepeatReplyMs = 20_000;
        private const int MaxReplies = 16;
        private StunLayer? stun;
        private Task<List<IPEndPoint>>? stunLookup;
        private long nextStunAt;
        private long nextPunchAt;
        private readonly List<IPEndPoint> replies = new();
        private ReplyMailbox? mailbox;
        /// <summary>Host: the invite the mailbox belongs to. Guest: the invite being used.</summary>
        private string usedInvite = "";
        private long nextReplyAt;

        /// <summary>Guest: join by the host's invite code.</summary>
        public bool JoinInvite(string name, string code)
        {
            if (!BeginJoin(name))
            {
                return false;
            }

            if (!InviteCode.TryDecode(code, out var address, out var reply, out var key) || reply)
            {
                Fail(reply ? "That's a reply code. The host enters it in the lobby." : "That invite code isn't right. Copy it again.");
                return false;
            }

            if (RelayOnly)
            {
                Fail("Invite codes show the host your IP address, which RelayOnly in your config forbids.");
                return false;
            }

            IsJoiningByInvite = true;
            directHost = address.Address.ToString();
            directPort = address.Port;
            usedInvite = InviteCode.Encode(address, reply: false, key);
            joinKey = key;
            connectDeadline = Now + InviteWaitMs;
            return true;
        }

        /// <summary>Host: a friend's reply code. From now on our router lets them in.</summary>
        public bool AcceptReply(string code)
        {
            if (!IsHost || !InviteCode.TryDecode(code, out var address, out var reply, out _) || !reply)
            {
                return false;
            }

            if (!replies.Contains(address))
            {
                if (replies.Count >= MaxReplies)
                {
                    replies.RemoveAt(0);
                }

                replies.Add(address);
                log("a friend's reply arrived, opening the way for them");
            }

            nextPunchAt = 0;
            return true;
        }

        private void PollPublicAddress()
        {
            if (UsesPublicCode)
            {
                stunLookup ??= Task.Run(() => StunServers.Split(',').Select(ResolveStun).OfType<IPEndPoint>().ToList());
                if (stunLookup.IsCompletedSuccessfully && Now >= nextStunAt)
                {
                    // Again now and then: a router forgets an address that is not used.
                    nextStunAt = Now + (stun!.Address == null ? 1_000 : 15_000);
                    foreach (var one in stunLookup.Result)
                    {
                        net!.SendUnconnectedMessage(stun.Question(), one);
                    }
                }
            }

            if (ReplyService.Length > 0 && PublicCode is { Length: > 0 } code)
            {
                if (!IsHost && State is (SessionState.Connecting or SessionState.Reconnecting) && Now >= nextReplyAt)
                {
                    nextReplyAt = Now + RepeatReplyMs;
                    ReplyMailbox.Post(ReplyService, usedInvite, code);
                }
                else if (IsHost && code != usedInvite)
                {
                    usedInvite = code;
                    mailbox?.Dispose();
                    mailbox = new ReplyMailbox(ReplyService, code);
                }
            }

            while (mailbox != null && mailbox.TryTake(out var arrived))
            {
                AcceptReply(arrived);
            }

            // All session long: a guest who drops out comes back the same way.
            if (replies.Count > 0 && Now >= nextPunchAt)
            {
                nextPunchAt = Now + 1_000;
                var hello = new NetDataWriter();
                hello.Put("TBOPEN");
                foreach (var guest in replies)
                {
                    net!.SendUnconnectedMessage(hello, guest);
                }
            }
        }

        private static IPEndPoint? ResolveStun(string server)
        {
            try
            {
                return TryParseAddress(server, out var host, out var port, 3478)
                    && Dns.GetHostAddresses(host).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) is { } address
                    ? new IPEndPoint(address, port) : null;
            }
            catch (SocketException)
            {
                return null;
            }
        }

        /// <summary>Sender id, payload. The segment is only valid during the call.</summary>
        public event Action<uint, ArraySegment<byte>>? Received;
        /// <summary>Host only.</summary>
        public event Action<uint, string>? PeerJoined;
        /// <summary>Host: somebody who was in this run before, with the id they had then. Nobody has heard of them yet, and they of nothing.</summary>
        public event Action<uint, string>? PeerReturned;
        /// <summary>Host only: gone for good. Id, reason.</summary>
        public event Action<uint, string>? PeerLeft;
        /// <summary>Host: a player's link dropped (true) or came back (false).</summary>
        public event Action<uint, bool>? PeerSuspended;
        /// <summary>Client: accepted, with the host's welcome payload. Not raised again on a resume.</summary>
        public event Action<byte[]>? Welcomed;
        public event Action? StateChanged;
        /// <summary>Host: this player's mods differ. False when that keeps them out for now.</summary>
        public event Action<string, bool>? CameWithOtherMods;

        /// <summary>What this player has installed. Set before hosting or joining.</summary>
        public IReadOnlyList<ModEntry> Mods { get; set; } = Array.Empty<ModEntry>();
        /// <summary>Guest: join although mods differ. Never helps when something is missing that a mod adds to the game.</summary>
        public bool AcceptsOtherMods { get; set; }
        /// <summary>Guest: what the host has, when it turned this player away because of it.</summary>
        public IReadOnlyList<ModEntry>? HostMods { get; private set; }
        /// <summary>Of the mod, for people. <see cref="Protocol.Version"/> is what decides.</summary>
        public string AppVersion { get; set; } = "";

        public IEnumerable<uint> PeerIds => remotes.Keys;
        public bool IsSuspended(uint id) => remotes.TryGetValue(id, out var r) && r.Link == null;
        public string NameOf(uint id) => remotes.TryGetValue(id, out var r) ? r.Name : "";
        /// <summary>Their Steam account, as Steam itself says. 0: they came with a code or an address.</summary>
        public ulong AccountOf(uint id) => remotes.TryGetValue(id, out var r) ? r.Account : 0;
        public int RttMs(uint id) => remotes.TryGetValue(id, out var r) && r.Link != null ? r.RttMs : -1;
        public int UnackedCount(uint id) => remotes.TryGetValue(id, out var r) ? r.Channel.Pending : 0;
        public string LinkKind(uint id) => !remotes.TryGetValue(id, out var r) || r.Link is not { } l ? "none" : l.Relayed ? "relay" : l.Friend != 0 ? "friend" : "direct";

        public IReadOnlyList<LanGame> LanGames
        {
            get
            {
                var cutoff = Environment.TickCount64 - 4_000;
                return lanGames.Values.Where(g => g.SeenAt >= cutoff).OrderBy(g => g.HostName).ToList();
            }
        }

        // ---------------------------------------------------------------- lifecycle

        /// <summary>Opens the socket. Hosting tries the well-known port first so LAN search and direct join work.</summary>
        private bool Open(int firstPort)
        {
            if (net != null)
            {
                return true;
            }

            for (var i = 0; i < 16; i++)
            {
                var layer = new StunLayer { Router = Router };
                var candidate = new NetManager(listener, layer)
                {
                    UnconnectedMessagesEnabled = !AccountsOnly,
                    BroadcastReceiveEnabled = !AccountsOnly,
                    NatPunchEnabled = !AccountsOnly,
                    IPv6Enabled = false,
                    EnableStatistics = true,
                    UpdateTime = 5,
                    DisconnectTimeout = timings.LinkTimeoutMs,
                    ReconnectDelay = 300,
                    MaxConnectAttempts = 8,
                };

                // The socket is not used then, and only this computer could reach it.
                if (AccountsOnly ? candidate.Start(IPAddress.Loopback, IPAddress.IPv6Loopback, 0) : candidate.Start(firstPort == 0 ? 0 : firstPort + i))
                {
                    candidate.NatPunchModule.Init(nat);
                    net = candidate;
                    stun = layer;
                    return true;
                }
            }

            Fail("Couldn't open a network port.");
            return false;
        }

        /// <summary><paramref name="server"/> may be empty: LAN and direct join only, no room code.</summary>
        public bool Host(string name, byte[] welcomePayload, int port = DefaultPort, string server = "", int serverPort = RelayServer.DefaultPort)
        {
            Stop();
            if (AccountsOnly && Friends == null)
            {
                Fail(NoSteam);
                return false;
            }

            if (!Open(port))
            {
                return false;
            }

            IsHost = true;
            LocalId = HostId;
            LocalName = CleanName(name);
            joinKey = NewJoinKey();
            welcome = welcomePayload;
            SetServer(AccountsOnly ? "" : server, serverPort);
            SetState(SessionState.Connected);
            log(AccountsOnly ? "hosting for Steam players only" : $"hosting on UDP {Port}{(server.Length > 0 ? $", asking {server}:{serverPort} for a room code" : ", no server configured")}");
            return true;
        }

        // ---------------------------------------------------------------- friends

        /// <summary>Null: there is no such service, and only addresses and codes work.</summary>
        public IFriendNetwork? Friends { get; set; }

        /// <summary>Guest: the host, and the attempt that is under way.</summary>
        private Link friendLink;
        private long nextFriendCheckAt;

        private const string NoSteam = "Steam isn't running. Start it, or turn Steam only off in Settings.";

        /// <summary>Guest: join a friend's lobby, or anybody's with the key from their invite.</summary>
        public bool JoinFriend(string name, ulong friend, string key = "")
        {
            if (Friends == null)
            {
                Stop();
                Fail(NoSteam);
                return false;
            }

            if (!BeginJoin(name, byAddress: false))
            {
                return false;
            }

            friendLink = new Link(null, 0, false, friend);
            joinKey = key;
            connectDeadline = Now + timings.FriendConnectTimeoutMs;
            return true;
        }

        /// <summary>The name that the service knows them by, or else what they say.</summary>
        private string TrueName(Link link, string claimed) =>
            link.Friend != 0 && Friends!.NameOf(link.Friend) is { Length: > 0 } known ? CleanName(known) : claimed;

        private void PollFriends()
        {
            if (Friends == null)
            {
                return;
            }

            for (var i = 0; i < MaxMessagesPerPoll && net != null && Friends.TryReceive(out var from, out var message); i++)
            {
                if (message.Length < 5)
                {
                    continue;
                }

                var link = new Link(null, BitConverter.ToUInt32(message, 0), false, from);
                if (IsHost ? !idByLink.ContainsKey(link) && (IsIgnored(link) || Now < quietUntil.GetValueOrDefault(from)) : link != friendLink)
                {
                    continue; // turned away too often or just now, or an answer to an earlier attempt
                }

                try
                {
                    OnFrame(link, new ArraySegment<byte>(message, 4, message.Length - 4));
                }
                catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or InvalidOperationException)
                {
                    log($"discarded a malformed message from a friend: {ex.Message}");
                    if (IsHost && !idByLink.ContainsKey(link))
                    {
                        CountRefusal(link);
                    }
                }
            }

            if (net == null || Now < nextFriendCheckAt)
            {
                return;
            }

            nextFriendCheckAt = Now + 500;
            if (IsHost)
            {
                Friends.LetIn(who => !IsIgnored(new Link(null, 0, false, who)));
            }

            foreach (var link in idByLink.Keys.Where(l => l.Friend != 0 && Friends.IsBroken(l.Friend)).ToList())
            {
                LinkLost(link, "friend out of reach");
            }
        }

        public bool Join(string name, string host, int port)
        {
            if (!BeginJoin(name))
            {
                return false;
            }

            directHost = host;
            directPort = port;
            return true;
        }

        public bool JoinRoom(string name, string code, string server, int serverPort)
        {
            if (!BeginJoin(name))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(server))
            {
                Fail("Room codes need a server. Join by IP address, or set ServerAddress in the config.");
                return false;
            }

            RoomCode = joinKey = code.Trim().ToUpperInvariant();
            SetServer(server, serverPort);
            return true;
        }

        private bool BeginJoin(string name, bool byAddress = true)
        {
            Stop();
            if (AccountsOnly && byAddress)
            {
                Fail("That's not a Steam code. Copy it again, or turn Steam only off in Settings to use codes with an IP address.");
                return false;
            }

            if (!Open(0))
            {
                return false;
            }

            IsHost = false;
            LocalName = CleanName(name);
            resumeToken = 0;
            connectDeadline = Now + timings.ConnectTimeoutMs;
            SetState(SessionState.Connecting);
            return true;
        }

        private void SetServer(string host, int port)
        {
            serverHost = host.Trim();
            serverPort = port;
            nextServerTryAt = 0;
            ServerStatus = serverHost.Length == 0 ? "No server configured" : "Connecting to the server...";
        }

        /// <summary>Leaves politely, so the others do not wait out the grace window.</summary>
        public void Stop(string reason = "left the game")
        {
            if (net != null)
            {
                foreach (var remote in remotes.Values)
                {
                    if (remote.Link is { } link)
                    {
                        SendControl(link, FrameKind.Bye, w => w.Put(reason));
                    }
                }

                // Closing a connection throws away what is still queued on it, and to relayed peers the frame is all there is.
                if (remotes.Values.Any(remote => remote.Link is { Relayed: true } or { Friend: not 0 }))
                {
                    net.TriggerUpdate();
                    Thread.Sleep(50);
                }

                // Said twice on purpose: the frame reaches relayed peers, the disconnect data covers a lost frame.
                var goodbye = new NetDataWriter();
                goodbye.Put(reason);
                net.DisconnectAll(goodbye.Data, 0, goodbye.Length);
                if (!remotes.IsEmpty)
                {
                    Thread.Sleep(30); // LiteNetLib sends on its own thread
                }

                net.Stop();
                net = null;
            }

            remotes.Clear();
            idByLink.Clear();
            awaitingHello.Clear();
            lanGames.Clear();
            server = null;
            relayReady = helloOnRelay = false;
            directPeer = null;
            lookup = null;
            serverHost = roomSecret = directHost = "";
            RoomCode = Error = ServerStatus = "";
            HostMods = null;
            nextId = HostId + 1;
            LocalId = 0;
            IsHost = Locked = false;
            nextTryAt = nextStunAt = 0;
            stun = null;
            stunLookup = null;
            replies.Clear();
            mailbox?.Dispose();
            mailbox = null;
            usedInvite = "";
            nextReplyAt = 0;
            IsJoiningByInvite = false;
            friendLink = default;
            joinKey = "";
            removed.Clear();
            burntCode = "";
            wrongKeys.Clear();
            quietUntil.Clear();
            nextFriendCheckAt = 0;
            SetState(SessionState.Idle);
        }

        public void Dispose() => Stop();

        /// <summary>Host only.</summary>
        public void Kick(uint id, string reason)
        {
            if (!remotes.TryGetValue(id, out var remote))
            {
                return;
            }

            if (remote.Link is { } link)
            {
                SendControl(link, FrameKind.Refuse, w => w.Put(reason));
            }

            removed.UnionWith(remote.KnownAs); // also when the connection is down right now
            joinKey = NewJoinKey(); // they know the old ones
            burntCode = RoomCode;
            AskForNewCode();

            Drop(remote, reason);
            gone.Remove(remote); // their place is not kept
        }

        private void AskForNewCode()
        {
            if (relayReady && burntCode.Length > 0 && RoomCode == burntCode)
            {
                server?.Send(new[] { (byte)RelayOp.NewCode }, DeliveryMethod.ReliableOrdered);
            }
        }

        // ---------------------------------------------------------------- sending

        /// <summary>Safe from any thread. Reliable messages survive a reconnect; unreliable ones are skipped while suspended.</summary>
        public void Send(uint id, ReadOnlySpan<byte> payload, bool reliable)
        {
            if (!remotes.TryGetValue(id, out var remote))
            {
                return;
            }

            lock (remote.Gate)
            {
                if (reliable)
                {
                    var frame = remote.Channel.Wrap(payload);
                    if (remote.Link is { } link)
                    {
                        SendFrame(link, frame, DeliveryMethod.ReliableOrdered);
                    }
                }
                else if (remote.Link is { } link)
                {
                    var frame = new byte[payload.Length + 1];
                    frame[0] = (byte)FrameKind.Unreliable;
                    payload.CopyTo(frame.AsSpan(1));
                    SendFrame(link, frame, DeliveryMethod.Unreliable);
                }
            }
        }

        private void SendFrame(Link link, byte[] frame, DeliveryMethod method)
        {
            if (link.Friend != 0)
            {
                var message = new byte[frame.Length + 4];
                BitConverter.TryWriteBytes(message, link.Slot);
                frame.CopyTo(message, 4);
                Friends?.Send(link.Friend, message, method != DeliveryMethod.Unreliable || message.Length > MaxUnreliableToFriend);
                return;
            }

            var writer = new NetDataWriter(false, frame.Length + 5);
            if (link.Relayed)
            {
                writer.Put((byte)RelayOp.Data);
                writer.Put(link.Slot);
            }

            writer.Put(frame);

            // Unreliable cannot fragment; a big snapshot goes reliable rather than being thrown away.
            if (method == DeliveryMethod.Unreliable && writer.Length + 5 > link.Peer!.GetMaxSinglePacketSize(method))
            {
                method = DeliveryMethod.ReliableUnordered;
            }

            link.Peer!.Send(writer, method);
        }

        /// <summary>What fits one packet; a bigger message is lost as a whole when any part of it is.</summary>
        private const int MaxUnreliableToFriend = 1_150;

        private void SendControl(Link link, FrameKind kind, Action<NetDataWriter> body, DeliveryMethod method = DeliveryMethod.ReliableOrdered)
        {
            var writer = new NetDataWriter();
            writer.Put((byte)kind);
            body(writer);
            SendFrame(link, writer.CopyData(), method);
        }

        // ---------------------------------------------------------------- polling

        private static long Now => Environment.TickCount64;

        public void Poll()
        {
            var current = net;
            if (current == null)
            {
                return;
            }

            current.PollEvents();
            current.NatPunchModule.PollEvents();

            // A handler may have stopped the session.
            if (net == null)
            {
                return;
            }

            PollFriends();
            if (net == null)
            {
                return;
            }

            FinishLookup();
            KeepServer();
            PollPublicAddress();
            if (IsHost)
            {
                PollHost();
            }
            else if (State is SessionState.Connecting or SessionState.Reconnecting)
            {
                PollConnecting();
            }

            foreach (var (_, remote) in remotes) // not Values, which is a copy with every call
            {
                Maintain(remote);
            }
        }

        private void PollHost()
        {
            foreach (var (link, since) in awaitingHello)
            {
                if (Now - since > timings.HelloTimeoutMs)
                {
                    awaitingHello.Remove(link);
                    CloseLink(link);
                    if (link.Friend != 0 && !idByLink.Keys.Any(l => l.Friend == link.Friend))
                    {
                        Friends?.Close(link.Friend);
                    }
                }
            }

            foreach (var (_, remote) in remotes)
            {
                if (remote.Link == null && Now - remote.SuspendedAt > timings.ReconnectGraceMs)
                {
                    Drop(remote, "lost connection");
                }
                else if (remote.Channel.Overflowed)
                {
                    Drop(remote, "fell too far behind");
                }
            }
        }

        private void PollConnecting()
        {
            if (Now > connectDeadline)
            {
                Fail(State == SessionState.Reconnecting
                    ? "Lost connection to the host."
                    : Error.Length > 0 ? Error : IsJoiningByInvite
                        ? "No direct connection to your friend. Is the code from their open lobby? If it is, host the game yourself."
                    : friendLink.Friend != 0 ? "No answer from the host. Is their lobby still open?"
                    : directHost.Length > 0
                        ? "No answer from that address. Is it right, and is the lobby still open?"
                        : ServerStatus.Length > 0 && server == null ? ServerStatus : "Couldn't reach the host.");
                return;
            }

            if (friendLink.Friend != 0)
            {
                // An attempt gets some time: the first message of all also has to find the way.
                if (Now >= nextTryAt)
                {
                    nextTryAt = Now + (Friends!.IsBroken(friendLink.Friend) ? timings.RetryMs : timings.HelloTimeoutMs / 2);
                    friendLink = friendLink with { Slot = (uint)RandomNumberGenerator.GetInt32(1, int.MaxValue) };
                    SendHello(friendLink);
                }
            }
            else if (directHost.Length > 0)
            {
                if (directPeer == null && lookup == null && Now >= nextTryAt)
                {
                    nextTryAt = Now + timings.RetryMs;
                    Lookup(directHost, isServer: false);
                }
            }
            else if (relayReady && server != null && directPeer == null && Now >= relayAllowedAt)
            {
                // No direct route: talk through the server. Until there is an answer: after a broken line the host may be back later
                // than we are, and one unheard hello would leave us outside. A host that has heard it ignores the rest.
                relayAllowedAt = Now + timings.HelloTimeoutMs / 2;
                if (!helloOnRelay)
                {
                    helloOnRelay = true;
                    log("no direct route to the host, using the relay");
                }

                SendHello(new Link(server, 0, true));
            }
        }

        private void Maintain(Remote remote)
        {
            if (remote.Link is not { } link)
            {
                return;
            }

            if (Now - remote.LastAckAt >= timings.AckMs && remote.Channel.LastReceived != remote.Channel.LastAckSent)
            {
                remote.LastAckAt = Now;
                remote.Channel.MarkAckSent();
                SendControl(link, FrameKind.Ack, w => w.Put(remote.Channel.LastReceived));
            }

            if (Now - remote.LastPingAt >= timings.PingMs)
            {
                remote.LastPingAt = Now;
                SendControl(link, FrameKind.Ping, w => w.Put(Now), DeliveryMethod.Unreliable);
            }
        }

        // ---------------------------------------------------------------- name lookup (never on the calling thread)

        private void Lookup(string host, bool isServer)
        {
            lookupIsServer = isServer;
            lookup = Task.Run(() =>
            {
                try
                {
                    if (IPAddress.TryParse(host, out var literal))
                    {
                        return literal;
                    }

                    return Dns.GetHostAddresses(host).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
                }
                catch (SocketException)
                {
                    return null;
                }
            });
        }

        private void FinishLookup()
        {
            if (lookup is not { IsCompleted: true })
            {
                return;
            }

            var address = lookup.Status == TaskStatus.RanToCompletion ? lookup.Result : null;
            lookup = null;

            if (address == null)
            {
                var name = lookupIsServer ? serverHost : directHost;
                if (lookupIsServer)
                {
                    ServerStatus = $"Server name not found: {name}";
                }
                else
                {
                    Error = $"Address not found: {name}";
                }

                return;
            }

            if (lookupIsServer)
            {
                var writer = new NetDataWriter();
                writer.Put(RelayServer.ConnectMagic);
                writer.Put(RoomCode);
                writer.Put(roomSecret);
                writer.Put(IsHost);
                server = net!.Connect(new IPEndPoint(address, serverPort), writer);
            }
            else
            {
                directPeer = net!.Connect(new IPEndPoint(address, directPort), PeerKey());
            }
        }

        private static NetDataWriter PeerKey()
        {
            var writer = new NetDataWriter();
            writer.Put(PeerMagic);
            return writer;
        }

        /// <summary>Host: keep the room alive for the whole session. Client: only until a direct link exists.</summary>
        private void KeepServer()
        {
            if (serverHost.Length == 0 || server != null || lookup != null || Now < nextServerTryAt)
            {
                return;
            }

            if (!IsHost && State is not (SessionState.Connecting or SessionState.Reconnecting))
            {
                return;
            }

            nextServerTryAt = Now + timings.RetryMs;
            Lookup(serverHost, isServer: true);
        }

        // ---------------------------------------------------------------- LiteNetLib events

        private void OnConnectionRequest(ConnectionRequest request)
        {
            var known = false;
            try
            {
                known = IsHost && !AccountsOnly && request.Data.GetString(16) == PeerMagic;
            }
            catch (Exception)
            {
                // Untrusted bytes.
            }

            if (known && awaitingHello.Count < 32)
            {
                request.Accept();
            }
            else
            {
                request.RejectForce();
            }
        }

        private void OnPeerConnected(NetPeer peer)
        {
            if (ReferenceEquals(peer, server))
            {
                return; // the server speaks first
            }

            var link = new Link(peer, 0, false);
            if (IsHost)
            {
                awaitingHello[link] = Now;
                return;
            }

            // Both the LAN and the public address of a punched host can answer; the first one wins.
            if (helloOnRelay || State is not (SessionState.Connecting or SessionState.Reconnecting) || (directPeer != null && !ReferenceEquals(directPeer, peer)))
            {
                peer.Disconnect();
                return;
            }

            directPeer = peer;
            SendHello(link);
        }

        private void OnNatSuccess(IPEndPoint target, NatAddressType type, string token)
        {
            // Only the client dials; the host's half of the punch just opened its NAT.
            if (net != null && !IsHost && !RelayOnly && !helloOnRelay && directPeer == null && State is (SessionState.Connecting or SessionState.Reconnecting))
            {
                net.Connect(target, PeerKey());
            }
        }

        private void OnPeerDisconnected(NetPeer peer, DisconnectInfo info)
        {
            if (net == null)
            {
                return;
            }

            if (ReferenceEquals(peer, server))
            {
                OnServerLost(info);
                return;
            }

            if (ReferenceEquals(peer, directPeer))
            {
                directPeer = null;
            }

            var link = new Link(peer, 0, false);
            if (info.Reason == DisconnectReason.RemoteConnectionClose
                && info.AdditionalData is { AvailableBytes: > 0 } goodbye
                && idByLink.TryGetValue(link, out var id)
                && remotes.TryGetValue(id, out var remote))
            {
                Leave(remote, goodbye.GetString(200));
                return;
            }

            LinkLost(link, info.Reason.ToString());
        }

        private void OnServerLost(DisconnectInfo info)
        {
            var reason = "";
            if (info.Reason == DisconnectReason.ConnectionRejected && info.AdditionalData is { AvailableBytes: > 0 } data)
            {
                reason = Plain(data.GetString(200));
            }

            var lost = server!;
            server = null;
            relayReady = false;
            nextServerTryAt = Now + timings.RetryMs;

            foreach (var link in idByLink.Keys.Where(l => ReferenceEquals(l.Peer, lost)).ToList())
            {
                LinkLost(link, "relay lost");
            }

            foreach (var link in awaitingHello.Keys.Where(l => ReferenceEquals(l.Peer, lost)).ToList())
            {
                awaitingHello.Remove(link);
            }

            if (IsHost)
            {
                ServerStatus = reason.Length > 0 ? reason : $"No answer from {serverHost}:{serverPort}";
                return;
            }

            if (State is SessionState.Connecting or SessionState.Reconnecting)
            {
                ServerStatus = reason.Length > 0 ? reason : $"No answer from the server at {serverHost}:{serverPort}";

                // While reconnecting the host may simply not be back yet; on a first join the answer is final.
                if (reason.Length > 0 && State == SessionState.Connecting)
                {
                    Fail(reason);
                }
            }
        }

        private void OnReceive(NetPeer peer, NetPacketReader reader, byte channel, DeliveryMethod method)
        {
            // Left over from a session that an earlier packet of this poll has ended.
            if (net == null)
            {
                return;
            }

            try
            {
                var data = reader.GetRemainingBytesSegment();
                if (ReferenceEquals(peer, server))
                {
                    OnServerFrame(peer, data);
                }
                else
                {
                    OnFrame(new Link(peer, 0, false), data);
                }
            }
            catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or InvalidOperationException)
            {
                log($"discarded a malformed packet from {peer.Address}: {ex.Message}");
            }
        }

        private void OnServerFrame(NetPeer peer, ArraySegment<byte> data)
        {
            var reader = new NetDataReader(data.Array, data.Offset, data.Offset + data.Count);
            switch ((RelayOp)reader.GetByte())
            {
                case RelayOp.Ready when IsHost:
                    RoomCode = reader.GetString(16);
                    roomSecret = reader.GetString(64);
                    ServerStatus = "";
                    relayReady = true;
                    log("got a room code");
                    AskForNewCode(); // in case the server was away when somebody was removed
                    StateChanged?.Invoke();
                    break;

                case RelayOp.Ready:
                    reader.GetUInt();
                    relayReady = true;
                    helloOnRelay = false;
                    relayAllowedAt = Now + (RelayOnly ? 0 : timings.DirectHeadStartMs);
                    Punch(reader.GetString(64));
                    break;

                case RelayOp.ClientArrived when IsHost:
                    reader.GetUInt();
                    Punch(reader.GetString(64));
                    break;

                case RelayOp.ClientLeft when IsHost:
                    LinkLost(new Link(peer, reader.GetUInt(), true), "relay link closed");
                    break;

                case RelayOp.HostLeft when !IsHost:
                    LinkLost(new Link(peer, 0, true), "host left the relay");
                    break;

                case RelayOp.Data:
                    var slot = reader.GetUInt();
                    OnFrame(new Link(peer, slot, true), data.Slice(5));
                    break;
            }
        }

        private void Punch(string token)
        {
            if (!RelayOnly && server != null)
            {
                net!.NatPunchModule.SendNatIntroduceRequest(new IPEndPoint(server.Address, serverPort), token);
            }
        }

        // ---------------------------------------------------------------- frames

        private void OnFrame(Link link, ArraySegment<byte> data)
        {
            if (data.Count == 0)
            {
                return;
            }

            var kind = (FrameKind)data[0];
            var body = data.Slice(1);

            if (idByLink.TryGetValue(link, out var id) && remotes.TryGetValue(id, out var remote))
            {
                OnPeerFrame(remote, link, kind, body);
                return;
            }

            var reader = new NetDataReader(body.Array, body.Offset, body.Offset + body.Count);
            if (IsHost && kind == FrameKind.Hello)
            {
                if (!link.Relayed && link.Peer?.Tag != null)
                {
                    return; // refused already, one try per connection
                }

                awaitingHello.Remove(link);
                OnHello(link, reader);
            }
            else if (!IsHost && kind == FrameKind.Welcome)
            {
                OnWelcome(link, reader);
            }
            else if (!IsHost && kind == FrameKind.Refuse)
            {
                var reason = Plain(reader.GetString(200));
                var hostMods = reader.AvailableBytes > 0 ? ModList.Read(reader) : null;
                Fail(reason, hostMods);
            }
        }

        private void OnPeerFrame(Remote remote, Link link, FrameKind kind, ArraySegment<byte> body)
        {
            switch (kind)
            {
                case FrameKind.Unreliable:
                    Received?.Invoke(remote.Id, body);
                    break;

                case FrameKind.Reliable:
                    if (remote.Channel.Accept(BitConverter.ToUInt32(body.AsSpan(0, 4)), out var gap))
                    {
                        Received?.Invoke(remote.Id, body.Slice(4));
                    }
                    else if (gap)
                    {
                        log($"{remote.Name}: reliable stream has a hole, restarting the link");
                        CloseLink(link);
                        LinkLost(link, "stream gap");
                    }

                    break;

                case FrameKind.Ack:
                    lock (remote.Gate)
                    {
                        remote.Channel.OnAck(BitConverter.ToUInt32(body.AsSpan(0, 4)));
                    }

                    break;

                case FrameKind.Ping:
                    var stamp = BitConverter.ToInt64(body.AsSpan(0, 8));
                    SendControl(link, FrameKind.Pong, w => w.Put(stamp), DeliveryMethod.Unreliable);
                    break;

                case FrameKind.Pong:
                    var sample = (int)Math.Clamp(Now - BitConverter.ToInt64(body.AsSpan(0, 8)), 0, 60_000);
                    remote.RttMs = remote.RttMs < 0 ? sample : (remote.RttMs * 3 + sample) / 4;
                    break;

                case FrameKind.Bye:
                case FrameKind.Refuse:
                    var why = new NetDataReader(body.Array, body.Offset, body.Offset + body.Count).GetString(200);
                    why = Plain(why);
                    if (kind == FrameKind.Bye)
                    {
                        Leave(remote, why);
                    }
                    else if (!IsHost)
                    {
                        Fail(why);
                    }

                    break;
            }
        }

        private void SendHello(Link link)
        {
            var lastReceived = remotes.TryGetValue(HostId, out var host) ? host.Channel.LastReceived : 0u;
            SendControl(link, FrameKind.Hello, w =>
            {
                w.Put(Protocol.Version);
                w.Put(LocalName);
                w.Put(resumeToken);
                w.Put(lastReceived);
                w.Put(joinKey);
                w.Put(DeviceId);
                w.Put(ModList.Fingerprint(Mods, content: true));
                w.Put(ModList.Fingerprint(Mods, content: false));
                w.Put(AcceptsOtherMods);
                w.Put(ReturnTo); // TeamBonk 3.0 and before end here
            });
        }

        private void OnHello(Link link, NetDataReader reader)
        {
            var version = reader.GetInt();
            if (version != Protocol.Version)
            {
                Refuse(link, version < Protocol.Version
                    ? $"Your TeamBonk is older than the host's. Update it to {AppVersion} and join again."
                    : $"The host still has TeamBonk {AppVersion}. Ask them to update it, then join again.");
                return;
            }

            var name = TrueName(link, CleanName(reader.GetString(200)));
            var token = reader.GetULong();
            var lastReceived = reader.GetUInt();

            if (token != 0)
            {
                var back = remotes.Values.FirstOrDefault(r => r.Token == token);
                if (back == null)
                {
                    Refuse(link, "Your place in the game has expired.");
                    return;
                }

                Resume(back, link, lastReceived);
                return;
            }

            var key = reader.GetString(16);
            var device = reader.GetULong();
            if (WhoIs(link, device).Any(removed.Contains))
            {
                CountRefusal(link);
                Refuse(link, "The host removed you from this lobby.");
                return;
            }

            var sameContent = reader.GetULong() == ModList.Fingerprint(Mods, content: true);
            var sameMods = reader.GetULong() == ModList.Fingerprint(Mods, content: false);
            var accepts = reader.GetBool();
            var canReturn = reader.AvailableBytes >= sizeof(ulong);
            var place = canReturn ? reader.GetULong() : 0;

            // Their game crashed in the middle of the run. Only the secret from their welcome or their Steam account proves it:
            // every host they ever joined knows their device, and a whole household can share an address.
            var wasHere = Locked && canReturn
                ? gone.Concat(remotes.Values.Where(r => r.Link == null)).FirstOrDefault(r => (place != 0 && r.Token == place) || (link.Friend != 0 && r.Account == link.Friend))
                : null;

            if (wasHere == null && !MayKnock(link, key))
            {
                CountRefusal(link);
                Refuse(link, "That invite is from an earlier lobby. Ask the host for the new code.");
                return;
            }

            // Their game crashed or was restarted, and this is not a second person: their old place is of no use to anyone.
            if (link.Friend != 0 && idByLink.Keys.FirstOrDefault(l => l.Friend == link.Friend) is { Friend: not 0 } earlier && remotes.TryGetValue(idByLink[earlier], out var ghost))
            {
                Drop(ghost, "started over");
                wasHere ??= Locked && canReturn ? ghost : null;
            }

            if (wasHere != null)
            {
                Drop(wasHere, "started over"); // does nothing when they were gone already
            }

            if (Locked && wasHere == null)
            {
                Refuse(link, "That run has already started. Ask the host to come back to the lobby.");
                return;
            }

            if (remotes.Count + 1 >= MaxPlayers)
            {
                Refuse(link, $"That lobby is full. The host allows {MaxPlayers} players.");
                return;
            }

            if (!sameContent || (!sameMods && !accepts))
            {
                Refuse(link, "Your mods are different from the host's.", w => ModList.Write(w, Mods));
                CameWithOtherMods?.Invoke(name, false);
                return;
            }

            var remote = new Remote
            {
                Id = wasHere?.Id ?? nextId++,
                Account = link.Friend,
                Name = UniqueName(name),
                Token = wasHere?.Token ?? BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8)) | 1, // the same again: their game may crash before it has saved another
                Link = link,
            };
            remote.KnownAs.UnionWith(WhoIs(link, device));
            remotes[remote.Id] = remote;
            idByLink[link] = remote.Id;
            SendWelcome(remote, link, resumed: false);
            log($"{remote.Name} {(wasHere == null ? "joined" : "is back in the run")} as {remote.Id} ({LinkKind(remote.Id)})");
            if (wasHere == null)
            {
                PeerJoined?.Invoke(remote.Id, remote.Name);
            }
            else
            {
                gone.RemoveAll(r => r.Id == remote.Id);
                PeerReturned?.Invoke(remote.Id, remote.Name);
            }

            if (!sameMods)
            {
                CameWithOtherMods?.Invoke(remote.Name, true);
            }
        }

        private void Resume(Remote remote, Link link, uint lastReceived)
        {
            // Under the gate: nothing may slip onto the new link ahead of the replay.
            lock (remote.Gate)
            {
                if (remote.Link is { } old)
                {
                    idByLink.Remove(old);
                    CloseLink(old);
                }

                remote.KnownAs.UnionWith(WhoIs(link, 0));
                remote.Channel.OnAck(lastReceived);
                idByLink[link] = remote.Id;
                SendWelcome(remote, link, resumed: true);
                Replay(remote, link);
                remote.Link = link;
            }

            log($"{remote.Name} is back ({LinkKind(remote.Id)})");
            PeerSuspended?.Invoke(remote.Id, false);
        }

        private void Replay(Remote remote, Link link)
        {
            foreach (var frame in remote.Channel.Unacknowledged())
            {
                SendFrame(link, frame, DeliveryMethod.ReliableOrdered);
            }
        }

        private void SendWelcome(Remote remote, Link link, bool resumed) =>
            SendControl(link, FrameKind.Welcome, w =>
            {
                w.Put(remote.Id);
                w.Put(remote.Token);
                w.Put(LocalName);
                w.Put(remote.Name);
                w.Put(resumed);
                w.Put(remote.Channel.LastReceived);
                w.PutBytesWithLength(welcome);
            });

        private void OnWelcome(Link link, NetDataReader reader)
        {
            if (State is not (SessionState.Connecting or SessionState.Reconnecting))
            {
                return;
            }

            var id = reader.GetUInt();
            var token = reader.GetULong();
            var hostName = TrueName(link, CleanName(reader.GetString(200)));
            var ownName = CleanName(reader.GetString(200));
            var resumed = reader.GetBool();
            var lastReceived = reader.GetUInt();
            var payload = reader.GetBytesWithLength();

            if (!remotes.TryGetValue(HostId, out var host))
            {
                host = new Remote { Id = HostId, Name = hostName };
                remotes[HostId] = host;
            }

            lock (host.Gate)
            {
                LocalId = id;
                LocalName = ownName;
                resumeToken = token;
                idByLink[link] = HostId;
                if (resumed)
                {
                    host.Channel.OnAck(lastReceived);
                    Replay(host, link);
                }

                host.Link = link;
                host.Account = link.Friend;
            }

            // The server was only needed to find a direct route.
            if (!link.Relayed && server != null)
            {
                var finished = server;
                server = null;
                relayReady = false;
                finished.Disconnect();
            }

            Error = "";
            log($"{(resumed ? "back in" : "joined")} {hostName}'s game as {id} ({LinkKind(HostId)})");

            if (!resumed)
            {
                Welcomed?.Invoke(payload);
            }

            SetState(SessionState.Connected);
        }

        private void Refuse(Link link, string reason, Action<NetDataWriter>? details = null)
        {
            log($"refused a player: {reason}");
            SendControl(link, FrameKind.Refuse, w =>
            {
                w.Put(reason);
                details?.Invoke(w);
            });
            awaitingHello[link] = Now; // the usual timeout closes it once the reason has been delivered
            if (link.Friend != 0)
            {
                quietUntil[link.Friend] = Now + QuietMs;
            }

            if (!link.Relayed && link.Peer != null)
            {
                link.Peer.Tag = "refused";
            }
        }

        // ---------------------------------------------------------------- losing people

        private void LinkLost(Link link, string why)
        {
            awaitingHello.Remove(link);
            if (!idByLink.Remove(link, out var id) || !remotes.TryGetValue(id, out var remote))
            {
                return;
            }

            lock (remote.Gate)
            {
                remote.Link = null;
                remote.RttMs = -1;
            }

            remote.SuspendedAt = Now;

            if (IsHost)
            {
                log($"{remote.Name} lost connection ({why}), holding their place for {timings.ReconnectGraceMs / 1000}s");
                PeerSuspended?.Invoke(id, true);
                return;
            }

            log($"lost the host ({why}), reconnecting");
            connectDeadline = Now + timings.ReconnectGraceMs;
            nextTryAt = 0;
            nextServerTryAt = 0;
            friendLink = friendLink with { Slot = 0 };

            // A fresh server connection yields a fresh slot and NAT token.
            if (directHost.Length == 0 && server != null)
            {
                var stale = server;
                server = null;
                relayReady = false;
                stale.Disconnect();
            }

            SetState(SessionState.Reconnecting);
        }

        private void Leave(Remote remote, string reason)
        {
            if (IsHost)
            {
                Drop(remote, reason);
            }
            else
            {
                Fail("The host closed the game.");
            }
        }

        private static void CloseLink(Link link)
        {
            if (!link.Relayed)
            {
                link.Peer?.Disconnect();
            }
        }

        private void Drop(Remote remote, string reason)
        {
            if (!remotes.TryRemove(remote.Id, out _))
            {
                return;
            }

            if (remote.Link is { } link)
            {
                idByLink.Remove(link);
                awaitingHello[link] = Now;
            }

            if (Locked)
            {
                gone.Add(remote);
            }

            log($"{remote.Name} ({remote.Id}) is gone: {reason}");
            PeerLeft?.Invoke(remote.Id, reason);
        }

        private void Fail(string reason, List<ModEntry>? hostMods = null)
        {
            log($"session failed: {reason}");
            Stop();
            Error = reason;
            HostMods = hostMods;
            SetState(SessionState.Failed);
        }

        private void SetState(SessionState next)
        {
            if (State != next)
            {
                State = next;
                StateChanged?.Invoke();
            }
        }

        // ---------------------------------------------------------------- LAN search

        /// <summary>Call every second or so while the join screen is open. Results arrive in <see cref="LanGames"/>.</summary>
        public void SearchLan(int basePort = DefaultPort)
        {
            if (AccountsOnly || !Open(0))
            {
                return;
            }

            var writer = new NetDataWriter();
            writer.Put(LanAsk);
            for (var i = 0; i < LanPortSpan; i++)
            {
                net!.SendBroadcast(writer, basePort + i);
            }
        }

        private void OnUnconnected(IPEndPoint from, NetPacketReader reader, UnconnectedMessageType type)
        {
            try
            {
                var tag = reader.GetString(16);
                if (tag == LanAsk && IsHost)
                {
                    var writer = new NetDataWriter();
                    writer.Put(LanHere);
                    writer.Put(Protocol.Version);
                    writer.Put(LocalName);
                    writer.Put(remotes.Count + 1);
                    writer.Put(MaxPlayers);
                    writer.Put(Locked);
                    net!.SendUnconnectedMessage(writer, from);
                }
                else if (tag == LanHere && !IsHost && lanGames.Count < 64)
                {
                    var version = reader.GetInt();
                    var name = CleanName(reader.GetString(200));
                    var players = reader.GetInt();
                    var max = reader.GetInt();
                    var locked = reader.GetBool();
                    var key = $"{from.Address}:{from.Port}";
                    lanGames[key] = new LanGame(from.Address.ToString(), from.Port, name, players, max, !locked && players < max, version == Protocol.Version)
                    {
                        SeenAt = Now,
                    };
                }
            }
            catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or InvalidOperationException)
            {
                // Anyone can send us a datagram.
            }
        }

        // ---------------------------------------------------------------- names

        /// <summary>
        /// Names are drawn as rich text, so markup and control characters go. Fancy letters become plain ones, and what the game's fonts
        /// don't have, turns the text around or piles up over the line goes too.
        /// </summary>
        public static string CleanName(string? name)
        {
            var plain = name ?? "";
            try
            {
                plain = plain.Normalize(System.Text.NormalizationForm.FormKC);
            }
            catch (Exception ex) when (ex is ArgumentException or PlatformNotSupportedException)
            {
                // Broken text: what is wrong with it is dropped below.
            }

            var marks = 0;
            var clean = new string(plain.Where(c =>
            {
                var kind = char.GetUnicodeCategory(c);
                marks = kind is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.EnclosingMark ? marks + 1 : 0;
                return marks <= 2 && c != '<' && c != '>' && kind is not (System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.Format
                    or System.Globalization.UnicodeCategory.Surrogate or System.Globalization.UnicodeCategory.PrivateUse or System.Globalization.UnicodeCategory.OtherNotAssigned
                    or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator);
            }).ToArray()).Trim();
            if (clean.Length > MaxNameLength)
            {
                clean = clean[..MaxNameLength].Trim();
            }

            return clean.Length == 0 ? "Player" : clean;
        }

        private string UniqueName(string name)
        {
            var taken = remotes.Values.Select(r => r.Name).Append(LocalName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var candidate = name;
            for (var i = 2; taken.Contains(candidate); i++)
            {
                candidate = $"{name} {i}";
            }

            return candidate;
        }

        /// <summary>Splits "host", "host:port" into its parts. False for something that is not an address, such as a room code.</summary>
        public static bool TryParseAddress(string text, out string host, out int port, int defaultPort = DefaultPort)
        {
            host = text.Trim();
            port = defaultPort;
            var colon = host.LastIndexOf(':');
            if (colon >= 0)
            {
                if (!int.TryParse(host[(colon + 1)..], out port) || port is < 1 or > 65535)
                {
                    return false;
                }

                host = host[..colon];
            }

            return host.Length > 0 && (colon >= 0 || host.Contains('.') || host.Equals("localhost", StringComparison.OrdinalIgnoreCase));
        }
    }
}
