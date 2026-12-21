using TeamBonk.Common.Messages;
using TeamBonk.Common.Messages.GameNetworkMessages;
using TeamBonk.Common.Net;
using TeamBonk.Configuration;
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

        /// <summary>Client: true from the moment the host's link drops until it is back.</summary>
        public bool IsReconnecting => Session.State == SessionState.Reconnecting;

        public NetTransportService(IPlayerManagerService playerManagerService)
        {
            this.playerManagerService = playerManagerService;
            Session = new SessionTransport(line => Plugin.Log.LogInfo($"[net] {line}"));
            Session.Received += OnReceived;
            Session.PeerJoined += OnPeerJoined;
            Session.PeerLeft += OnPeerLeft;
            Session.PeerSuspended += OnPeerSuspended;
            Session.Welcomed += OnWelcomed;
            Session.StateChanged += OnStateChanged;
        }

        // ---------------------------------------------------------------- session

        public bool Host()
        {
            var seed = Random.Shared.Next(1, int.MaxValue);
            var shared = ModConfig.EnabledSharedExperience.Value;
            var welcome = MemoryPackSerializer.Serialize(new SessionWelcome { Seed = seed, SharedExperience = shared });

            if (!Session.Host(ModConfig.PlayerName.Value, welcome, ModConfig.HostPort.Value, ModConfig.ServerAddress.Value, ModConfig.ServerPort.Value))
            {
                return false;
            }

            playerManagerService.SetSeed(seed);
            playerManagerService.AddPlayer(Session.LocalId, isHost: true, isSelf: true);
            Plugin.Instance.Mode.EnabledSharedExperience = shared;
            return true;
        }

        /// <summary><paramref name="target"/> is a room code, or an address with an optional port.</summary>
        public bool Join(string target)
        {
            var name = ModConfig.PlayerName.Value;
            return SessionTransport.TryParseAddress(target, out var host, out var port)
                ? Session.Join(name, host, port)
                : Session.JoinRoom(name, target, ModConfig.ServerAddress.Value, ModConfig.ServerPort.Value);
        }

        /// <summary>Host: the run is starting; from here only returning players get in.</summary>
        public void Lock() => Session.Locked = true;

        public void Reset()
        {
            selectedCharacter.Clear();
            lastState = SessionState.Idle;
            Session.Stop();
        }

        private void OnWelcomed(byte[] payload)
        {
            var welcome = MemoryPackSerializer.Deserialize<SessionWelcome>(payload);
            playerManagerService.SetSeed(welcome.Seed);
            playerManagerService.AddPlayer(SessionTransport.HostId, isHost: true, isSelf: false, Session.NameOf(SessionTransport.HostId));
            playerManagerService.AddPlayer(Session.LocalId, isHost: false, isSelf: true);

            // The host settles duplicate names.
            playerManagerService.GetLocalPlayer().Name = Session.LocalName;
            Plugin.Instance.Mode.EnabledSharedExperience = welcome.SharedExperience;
        }

        private void OnPeerJoined(uint id, string name)
        {
            playerManagerService.AddPlayer(id, isHost: false, isSelf: false, name);
            SendRoster();
            Plugin.StartNotification(("TeamBonk", "FriendliesClientJoinSuccess"), ("TeamBonk", "FriendliesClientJoinSuccessDesc"), [name]);
        }

        private void OnPeerLeft(uint id, string reason)
        {
            selectedCharacter.Remove(id);

            var message = new PlayerDisconnected { ConnectionId = id };
            SendToAllClients(message, NetDelivery.ReliableOrdered);
            EventManager.OnPlayerDisconnected(message);
        }

        private void OnPeerSuspended(uint id, bool suspended)
        {
            var name = Session.NameOf(id);
            Plugin.StartNotification(
                ("TeamBonk", suspended ? "PlayerLinkLost" : "PlayerLinkBack"),
                ("TeamBonk", suspended ? "PlayerLinkLost_Description" : "PlayerLinkBack_Description"),
                [name]);
            EventManager.OnPlayerSuspended(id, suspended);
        }

        private SessionState lastState = SessionState.Idle;

        private void OnStateChanged()
        {
            var previous = lastState;
            lastState = Session.State == SessionState.Idle ? lastState : Session.State;

            // The lobby panel reports a failed join; losing a session that was running is announced here.
            if (Session.State == SessionState.Failed && previous is SessionState.Connected or SessionState.Reconnecting)
            {
                Plugin.StartNotification(
                    ("TeamBonk", "HostDisconnected"),
                    ("TeamBonk", "SessionEnded_Description"),
                    [Session.Error],
                    AudioManager.Instance?.uiAbort,
                    item: Assets.Scripts.Inventory__Items__Pickups.Items.EItem.BobDead);
                Plugin.GoToMainMenu();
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
        }

        // ---------------------------------------------------------------- receive

        private void OnReceived(uint from, ArraySegment<byte> payload)
        {
            IGameNetworkMessage message;
            try
            {
                message = MemoryPackSerializer.Deserialize<IGameNetworkMessage>(payload);
            }
            catch (MemoryPackSerializationException ex)
            {
                Plugin.Log.LogWarning($"[net] Unreadable message from {from}: {ex.Message}");
                return;
            }

            try
            {
                if (message is SelectedCharacter selected && Session.IsHost)
                {
                    OnSelectedCharacter(selected);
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

            selectedCharacter.Add(selected.ConnectionId);
            player.Character = selected.Character;
            player.Skin = selected.Skin;
            playerManagerService.UpdatePlayer(player);

            SendToAllClientsExcept(selected.ConnectionId, selected);
        }

        // ---------------------------------------------------------------- INetTransport

        public bool? IsHost() => Session.State is SessionState.Idle or SessionState.Failed ? null : Session.IsHost;

        public bool AreAllPeersReady() => Session.IsHost && Session.PeerIds.All(selectedCharacter.Contains);

        public int GetCurrentReadyPeersCount() => Session.IsHost ? Session.PeerIds.Count(selectedCharacter.Contains) : 0;

        public bool IsHandlingConnection() => Session.State is SessionState.Connecting or SessionState.Reconnecting;

        /// <summary>A suspended player does not hold up the others: their messages are replayed when they return.</summary>
        public bool HasAllPeersConnected() => Session.State is SessionState.Connected or SessionState.Reconnecting;

        public int GetLatency(uint connectionId) => Session.RttMs(connectionId);

        public string DescribeLink(uint connectionId) =>
            $"{Session.LinkKind(connectionId)}, rtt {Session.RttMs(connectionId)} ms, {Session.UnackedCount(connectionId)} unconfirmed";

        public void SendToAllClients<T>(T data, NetDelivery delivery) where T : IGameNetworkMessage =>
            Broadcast(MemoryPackSerializer.Serialize<IGameNetworkMessage>(data), delivery, data.GetType().Name, except: null);

        public void SendToAllClients(byte[] data, NetDelivery delivery, string messageTypeName = null) =>
            Broadcast(data, delivery, messageTypeName ?? "(pre-serialized)", except: null);

        public void SendToAllClientsExcept<T>(uint excludedConnectionId, T data) where T : IGameNetworkMessage =>
            Broadcast(MemoryPackSerializer.Serialize<IGameNetworkMessage>(data), NetDelivery.ReliableOrdered, data.GetType().Name, excludedConnectionId);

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
                if (id != except)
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
