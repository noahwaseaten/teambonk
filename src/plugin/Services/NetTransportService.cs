using TeamBonk.Common.Messages;
using TeamBonk.Common.Messages.GameNetworkMessages;
using TeamBonk.Common.Net;
using TeamBonk.Configuration;
using Assets.Scripts.Managers;
using Assets.Scripts.Game.Other;
using MemoryPack;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Linq;

namespace TeamBonk.Services
{
    /// <summary>Joins the engine-free <see cref="SessionTransport"/> to the game: roster, message routing, on-screen notices.</summary>
    internal sealed class NetTransportService : INetTransport
    {
        private readonly IPlayerManagerService playerManagerService;
        private readonly HashSet<uint> selectedCharacter = [];

        /// <summary>Lazy: the router depends on <see cref="INetTransport"/>, which is this.</summary>
        private INetMessageRouter router;

        public SessionTransport Session { get; }

        public NetTransportService(IPlayerManagerService playerManagerService)
        {
            this.playerManagerService = playerManagerService;
            Session = new SessionTransport(line => Plugin.Log.LogInfo($"[net] {WithoutAddresses(line)}"));
            Session.AccountsOnly = ModConfig.SteamOnly.Value;
            Session.AppVersion = MyPluginInfo.PLUGIN_VERSION;
            Session.CameWithOtherMods += (name, joined) =>
                Scripts.Modal.LobbyPanel.Tell(joined ? $"{name} joined with different mods" : $"{name} can't join yet: different mods");
            Session.Received += OnReceived;
            Session.PeerJoined += OnPeerJoined;
            Session.PeerReturned += (id, name) =>
            {
                selectedCharacter.Add(id); // known from before
                Helpers.RunReturn.OnReturned(id, name);
            };
            Session.PeerLeft += OnPeerLeft;
            Session.PeerSuspended += OnPeerSuspended;
            Session.Welcomed += OnWelcomed;
            Session.StateChanged += OnStateChanged;
        }

        /// <summary>Players post their log when something is wrong.</summary>
        internal static string WithoutAddresses(string line) => System.Text.RegularExpressions.Regex.Replace(line, @"\b\d{1,3}(\.\d{1,3}){3}\b", "(address)");

        // ---------------------------------------------------------------- session

        public bool Host()
        {
            UseSteam();
            SteamFriends.Instance.ForgetStrangers();
            var seed = Random.Shared.Next(1, int.MaxValue);
            var shared = ModConfig.EnabledSharedExperience.Value;
            var welcome = MemoryPackSerializer.Serialize(new SessionWelcome { Seed = seed, SharedExperience = shared });

            Session.StunServers = ModConfig.InviteServers.Value;
            Session.ReplyService = ModConfig.ReplyService.Value;
            if (!Session.Host(SteamFriends.Instance.OwnName, welcome, ModConfig.HostPort.Value, ModConfig.ServerAddress.Value, ModConfig.ServerPort.Value))
            {
                return false;
            }

            playerManagerService.SetSeed(seed);
            playerManagerService.AddPlayer(Session.LocalId, isHost: true, isSelf: true);
            Plugin.Instance.Mode.EnabledSharedExperience = shared;
            return true;
        }

        public bool JoinFriend(ulong friend, string key = "")
        {
            UseSteam();
            Session.DeviceId = DeviceId();
            SteamFriends.Instance.AskAbout(friend);
            return Session.JoinFriend(SteamFriends.Instance.OwnName, friend, key);
        }

        /// <summary>Only good for recognizing a player whom a host removed: a hash, from which the device cannot be told.</summary>
        private static ulong DeviceId() =>
            BitConverter.ToUInt64(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("TeamBonk " + UnityEngine.SystemInfo.deviceUniqueIdentifier)));

        /// <summary>Guests can come both ways into the same lobby: through Steam, or directly with a code.</summary>
        private void UseSteam()
        {
            Session.Mods = Helpers.OtherMods.Installed();
            SteamFriends.Instance.Prepare();
            Session.Friends = SteamFriends.Instance.IsAvailable ? SteamFriends.Instance : null;
            Session.RelayOnly = ModConfig.RelayOnly.Value;
            Session.AccountsOnly = ModConfig.SteamOnly.Value;
        }

        /// <summary>Now and then: what friends on Steam see of this lobby.</summary>
        public void ShowToFriends()
        {
            if (Session.IsHost)
            {
                SteamFriends.Instance.ShowLobby(Session.PeerIds.Count() + 1, Session.MaxPlayers, !Session.Locked);
            }

            SteamFriends.Instance.ShowGroup(AccountOf(SessionTransport.HostId), playerManagerService.GetAllPlayers().Count());
        }

        /// <summary>Guest: the others' Steam accounts, as told by the host.</summary>
        private Dictionary<uint, ulong> accounts = [];

        /// <summary>0: not here through Steam, or not known (an older version of the mod).</summary>
        public ulong AccountOf(uint id) => id == Session.LocalId ? SteamFriends.Instance.OwnAccount
            : Session.IsHost || id == SessionTransport.HostId ? Session.AccountOf(id)
            : accounts.GetValueOrDefault(id);

        private void SendAccounts() => SendToAllClients(new PlayerAccounts
        {
            Accounts = playerManagerService.GetAllPlayers().Select(p => p.ConnectionId).Where(id => AccountOf(id) != 0).ToDictionary(id => id, AccountOf),
        }, NetDelivery.ReliableOrdered);

        /// <summary><paramref name="target"/> is a Steam code, a room code, or an address with an optional port.</summary>
        public bool Join(string target)
        {
            if (InviteCode.TryDecodeAccount(target, out var account, out var key))
            {
                return JoinFriend(account, key);
            }

            UseSteam();
            var name = SteamFriends.Instance.OwnName;
            Session.DeviceId = DeviceId();
            Session.StunServers = ModConfig.InviteServers.Value;
            Session.ReplyService = ModConfig.ReplyService.Value;

            if (target.StartsWith("TB-", StringComparison.OrdinalIgnoreCase) || target.StartsWith("RE-", StringComparison.OrdinalIgnoreCase))
            {
                return Session.JoinInvite(name, target);
            }

            // A copied invite names its own server.
            var server = ModConfig.ServerAddress.Value;
            var port = ModConfig.ServerPort.Value;
            var at = target.IndexOf('@');
            if (at > 0 && SessionTransport.TryParseAddress(target[(at + 1)..], out var inviteServer, out var invitePort, Common.Net.RelayServer.DefaultPort))
            {
                (server, port) = (inviteServer, invitePort);
                target = target[..at];
            }
            else if (SessionTransport.TryParseAddress(target, out var host, out var hostPort))
            {
                return Session.Join(name, host, hostPort);
            }

            return Session.JoinRoom(name, target, server, port);
        }

        /// <summary>What the host gives to friends: the code with its server, or an address on this network.</summary>
        private string localAddress;

        /// <summary>The invite has no address in it.</summary>
        public bool IsSteamInvite => Session.AccountsOnly;

        public string Invite => Session.AccountsOnly
            ? Session.IsHost ? InviteCode.EncodeAccount(SteamFriends.Instance.OwnAccount, Session.JoinKey) : ""
            : Session.RoomCode.Length > 0
            ? $"{Session.RoomCode}@{ModConfig.ServerAddress.Value}:{ModConfig.ServerPort.Value}"
            : Session.PublicCode.Length > 0 ? Session.PublicCode
            : Session.IsHost ? $"{localAddress ??= SessionTransport.LocalAddress}:{Session.Port}" : "";

        /// <summary>Host: the run is starting; from here only returning players get in.</summary>
        public void Lock()
        {
            Session.Locked = true;
            ShowToFriends();
        }

        public void Reset()
        {
            selectedCharacter.Clear();
            lostLinks.Clear();
            localAddress = null;
            lastState = SessionState.Idle;
            accounts.Clear();
            SteamFriends.Instance.HideLobby();
            SteamFriends.Instance.ShowGroup(0, 0);
            Session.Stop();
        }

        /// <summary>After a run: the same people meet in the same lobby. Everyone forgets the others here, and players come back one by one,
        /// so each of them is told anew who is there; see <see cref="Introduce"/>.</summary>
        public void ReopenLobby()
        {
            selectedCharacter.Clear();
            if (Session.IsHost)
            {
                Session.Locked = false;
                playerManagerService.SetSeed(Random.Shared.Next(1, int.MaxValue));
                playerManagerService.AddPlayer(Session.LocalId, isHost: true, isSelf: true);
                foreach (var id in Session.PeerIds)
                {
                    playerManagerService.AddPlayer(id, isHost: false, isSelf: false, Session.NameOf(id));
                }

                // Guests who are back already tell us their character when they see this.
                SendRoster();
            }
            else
            {
                AddHostAndSelf();
            }
        }

        private void AddHostAndSelf()
        {
            playerManagerService.AddPlayer(SessionTransport.HostId, isHost: true, isSelf: false, Session.NameOf(SessionTransport.HostId));
            playerManagerService.AddPlayer(Session.LocalId, isHost: false, isSelf: true);

            // The host settles duplicate names.
            playerManagerService.GetLocalPlayer().Name = Session.LocalName;
        }

        private void OnWelcomed(byte[] payload)
        {
            var welcome = MemoryPackSerializer.Deserialize<SessionWelcome>(payload);
            playerManagerService.SetSeed(welcome.Seed);
            AddHostAndSelf();
            Plugin.Instance.Mode.EnabledSharedExperience = welcome.SharedExperience;
            SteamFriends.Instance.PlayedWith(AccountOf(SessionTransport.HostId));
        }

        private void OnPeerJoined(uint id, string name)
        {
            playerManagerService.AddPlayer(id, isHost: false, isSelf: false, name);
            Introduce(id);
            SteamFriends.Instance.PlayedWith(AccountOf(id));
            Plugin.StartNotification(("TeamBonk", "PlayerJoined"), ("TeamBonk", "PlayerJoined_Description"), [name]);
        }

        /// <summary>Host: a player came into the lobby and has yet to hear of the others' characters and readiness.</summary>
        internal event Action Introduced;

        private void Introduce(uint id)
        {
            foreach (var stranger in playerManagerService.GetAllPlayers().Where(p => !p.IsHost && !Session.PeerIds.Contains(p.ConnectionId)).ToList())
            {
                Plugin.Log.LogWarning($"[lobby] {stranger.ConnectionId} is in the list but not connected; removed.");
                OnPeerLeft(stranger.ConnectionId, "not connected");
            }

            // Whoever comes back from the end screen after the host was sent the roster too early, and has forgotten it since.
            SendRoster();
            foreach (var other in playerManagerService.GetAllPlayers().Where(p => p.ConnectionId != id && (p.IsHost || selectedCharacter.Contains(p.ConnectionId))))
            {
                SendToClient(id, new SelectedCharacter { ConnectionId = other.ConnectionId, Character = other.Character, Skin = other.Skin });
            }

            Introduced?.Invoke();
        }

        private void OnPeerLeft(uint id, string reason)
        {
            selectedCharacter.Remove(id);
            if (!Helpers.RunReturn.OnLeft(id))
            {
                return;
            }

            var message = new PlayerDisconnected { ConnectionId = id };
            SendToAllClients(message, NetDelivery.ReliableOrdered);
            if (Session.Locked)
            {
                EventManager.OnPlayerDisconnected(message); // in turn with what they did last
            }
            else
            {
                EventManager.OnPeerLeft(message);
            }
        }

        private void OnPeerSuspended(uint id, bool suspended)
        {
            var message = new PlayerLinkChanged { ConnectionId = id, Lost = suspended };
            SendToAllClientsExcept(id, message);
            OnPlayerLinkChanged(message);
            EventManager.OnPlayerSuspended(id, suspended);
        }

        /// <summary>Guest: the others whose connection is gone at the moment, as told by the host.</summary>
        private readonly HashSet<uint> lostLinks = [];

        private void OnPlayerLinkChanged(PlayerLinkChanged change)
        {
            if (change.Lost)
            {
                lostLinks.Add(change.ConnectionId);
            }
            else
            {
                lostLinks.Remove(change.ConnectionId);
            }

            Plugin.StartNotification(
                ("TeamBonk", change.Lost ? "PlayerLinkLost" : "PlayerLinkBack"),
                ("TeamBonk", change.Lost ? "PlayerLinkLost_Description" : "PlayerLinkBack_Description"),
                [Session.IsHost ? Session.NameOf(change.ConnectionId) : playerManagerService.GetPlayer(change.ConnectionId)?.Name ?? ""]);
        }

        private SessionState lastState = SessionState.Idle;

        private void OnStateChanged()
        {
            var previous = lastState;
            lastState = Session.State;
            if (Session.State == SessionState.Reconnecting)
            {
                Plugin.StartNotification(("TeamBonk", "Reconnecting"), ("TeamBonk", "Reconnecting_Description"), []);
                Protect(ReconnectProtectionSeconds, "Reconnecting, nothing can hurt you:");
            }
            else if (Session.State == SessionState.Connected && previous == SessionState.Reconnecting)
            {
                Plugin.StartNotification(("TeamBonk", "Reconnected"), ("TeamBonk", "Reconnected_Description"), []);
                Protect(BackProtectionSeconds, "Protected");
            }
        }

        /// <summary>As long as the host holds the place (<see cref="SessionTimings.ReconnectGraceMs"/>).</summary>
        private static readonly float ReconnectProtectionSeconds = new SessionTimings().ReconnectGraceMs / 1000f;

        /// <summary>The enemies jump to where they really are.</summary>
        private const float BackProtectionSeconds = 5f;

        private static void Protect(float seconds, string reason)
        {
            var player = GameManager.Instance == null ? null : GameManager.Instance.player;
            if (player != null && !player.IsDead() && Plugin.Services.GetRequiredService<ISynchronizationService>().HasNetplaySessionStarted())
            {
                Helpers.Protection.Restart(seconds, reason: reason);
            }
        }

        /// <summary>Who is in the session, from the only peer that knows.</summary>
        public void SendRoster()
        {
            if (!Session.IsHost)
            {
                return;
            }

            SendToAllClients(new LobbyRoster
            {
                Entries = playerManagerService.GetAllPlayers()
                    .Select(p => new LobbyRosterEntry { ConnectionId = p.ConnectionId, Name = p.Name })
                    .ToList(),
            }, NetDelivery.ReliableOrdered);
            SendAccounts();
        }

        // ---------------------------------------------------------------- receive

        private int unreadable;

        private void OnReceived(uint from, ArraySegment<byte> payload)
        {
            IGameNetworkMessage message;
            try
            {
                message = MemoryPackSerializer.Deserialize<IGameNetworkMessage>(payload);
            }
            catch (Exception ex)
            {
                // From a newer version, or broken. Some come several times a second.
                if (unreadable++ % 200 == 0)
                {
                    Plugin.Log.LogWarning($"[net] Unreadable message from {from} ({unreadable} so far): {ex.Message}");
                }

                return;
            }

            try
            {
                if (Session.IsHost && message is IFromPlayer claimed)
                {
                    claimed.Sender = from;
                }

                if (message is SelectedCharacter selected && Session.IsHost)
                {
                    OnSelectedCharacter(selected);
                    return;
                }

                if (message is PlayerDisconnected gone)
                {
                    lostLinks.Remove(gone.ConnectionId); // whoever gets their number next is there
                }

                if (message is PlayerLinkChanged linkChanged && !Session.IsHost)
                {
                    OnPlayerLinkChanged(linkChanged);
                    return;
                }

                if (message is PlayerAccounts told && !Session.IsHost)
                {
                    accounts = told.Accounts ?? [];
                    return;
                }

                router ??= Plugin.Services.GetRequiredService<INetMessageRouter>();
                if (message == null || !router.Route(message, Session.IsHost))
                {
                    Plugin.Log.LogWarning($"[net] No handler for {message?.GetType().Name ?? "an empty message"} from {from}.");
                }
            }
            catch (Exception ex)
            {
                // One bad message must not stop the rest of the poll.
                Plugin.Log.LogError($"[net] {message?.GetType().Name} from {from} failed: {ex}");
            }
        }

        private void OnSelectedCharacter(SelectedCharacter selected)
        {
            var player = playerManagerService.GetPlayer(selected.ConnectionId);
            if (player == null)
            {
                return;
            }

            var isNew = selectedCharacter.Add(selected.ConnectionId);
            player.Character = selected.Character;
            player.Skin = selected.Skin;
            player.Unlocks = selected.Unlocks;
            player.IsStillInRun = false;
            playerManagerService.UpdatePlayer(player);

            SendToAllClientsExcept(selected.ConnectionId, selected);

            if (isNew && !Session.Locked)
            {
                Introduce(selected.ConnectionId);
            }
        }

        // ---------------------------------------------------------------- INetTransport

        public bool? IsHost() => Session.State is SessionState.Idle or SessionState.Failed ? null : Session.IsHost;

        public bool AreAllPeersReady() => Session.IsHost && Session.PeerIds.All(selectedCharacter.Contains);

        public bool IsHandlingConnection() => Session.State is SessionState.Connecting or SessionState.Reconnecting;

        /// <summary>A suspended player does not hold up the others: their messages are replayed when they return.</summary>
        public bool HasAllPeersConnected() => Session.State is SessionState.Connected or SessionState.Reconnecting;

        public bool IsSuspended(uint connectionId) => Session.IsHost ? Session.IsSuspended(connectionId) : lostLinks.Contains(connectionId);

        public int GetLatency(uint connectionId) => Session.RttMs(connectionId);

        public string DescribeLink(uint connectionId) =>
            $"{Session.LinkKind(connectionId)}, rtt {Session.RttMs(connectionId)} ms, {Session.UnackedCount(connectionId)} unconfirmed";

        public void SendToAllClients<T>(T data, NetDelivery delivery) where T : IGameNetworkMessage =>
            Broadcast(Noted(data), delivery, data.GetType().Name, except: null);

        /// <summary>Whoever comes back into the run later has to hear of it too.</summary>
        private byte[] Noted<T>(T data) where T : IGameNetworkMessage
        {
            if (Session.IsHost)
            {
                Helpers.RunReturn.Note(data);
            }

            return MemoryPackSerializer.Serialize<IGameNetworkMessage>(data);
        }

        public void SendToAllClients(byte[] data, NetDelivery delivery, string messageTypeName = null) =>
            Broadcast(data, delivery, messageTypeName ?? "(pre-serialized)", except: null);

        public void SendToAllClientsExcept<T>(uint excludedConnectionId, T data) where T : IGameNetworkMessage =>
            Broadcast(Noted(data), NetDelivery.ReliableOrdered, data.GetType().Name, excludedConnectionId);

        public void SendToClient<T>(uint connectionId, T data) where T : IGameNetworkMessage
        {
            if (EnsureHost(data.GetType().Name))
            {
                Send(connectionId, MemoryPackSerializer.Serialize<IGameNetworkMessage>(data), NetDelivery.ReliableOrdered, data.GetType().Name);
            }
        }

        public void SendToHost<T>(T data, NetDelivery? delivery = null) where T : IGameNetworkMessage
        {
            if (Session.IsHost || Session.State is SessionState.Idle or SessionState.Failed)
            {
                return;
            }

            Helpers.OwnRunFile.Note(data);
            Send(SessionTransport.HostId, MemoryPackSerializer.Serialize<IGameNetworkMessage>(data), delivery ?? NetDelivery.ReliableOrdered, data.GetType().Name);
        }

        private void Broadcast(byte[] bytes, NetDelivery delivery, string name, uint? except)
        {
            if (!EnsureHost(name))
            {
                return;
            }

            foreach (var id in Session.PeerIds)
            {
                if (id != except && !Helpers.RunReturn.IsWaiting(id))
                {
                    Send(id, bytes, delivery, name);
                }
            }
        }

        private void Send(uint id, byte[] bytes, NetDelivery delivery, string name)
        {
            Session.Send(id, bytes, reliable: delivery != NetDelivery.Unreliable);
            BandwidthDiagnostics.Record(name, bytes.Length, 1);
        }

        /// <summary>OB-10.</summary>
        private bool EnsureHost(string messageName, [System.Runtime.CompilerServices.CallerMemberName] string method = null)
        {
            if (Session.IsHost)
            {
                return true;
            }

            HostGuardDiagnostics.Record("net", method, messageName);
            return false;
        }
    }
}
