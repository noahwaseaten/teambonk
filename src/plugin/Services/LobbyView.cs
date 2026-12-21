using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace TeamBonk.Services
{
    public readonly struct LobbyMemberView(uint connectionId, string name, bool isHost, bool isLocal, bool isReady)
    {
        public uint ConnectionId { get; } = connectionId;
        public string Name { get; } = name;
        public bool IsHost { get; } = isHost;
        public bool IsLocal { get; } = isLocal;

        /// <summary>Lobby readiness; not <c>Player.IsReady</c>, which means level-load readiness.</summary>
        public bool IsReady { get; } = isReady;
    }

    /// <summary>Lets the membership source (roster or Steam lobby) change without touching the panel.</summary>
    public interface ILobbyViewService
    {
        bool IsInLobby { get; }

        string LobbyCode { get; }

        bool IsLocalPlayerHost { get; }

        /// <summary>Host first. Allocates per call: use on a refresh tick, not per frame.</summary>
        IReadOnlyList<LobbyMemberView> GetMembers();

        bool IsLocalPlayerReady { get; }

        bool AreAllMembersReady { get; }

        void ToggleLocalReady();

        void ResetReadyState();

        /// <summary>What to give to friends: a code with its server, or an address. Empty for guests.</summary>
        string Invite { get; }

        void RequestStart();

        void SubscribeToLobbyMessages();
    }

    internal class LobbyViewService(
        IPlayerManagerService playerManagerService,
        NetTransportService netTransport) : ILobbyViewService
    {
        /// <summary>Not on <c>Player</c>: serialized positionally in <c>LobbyUpdates</c>, so a new field breaks the wire.</summary>
        private readonly ConcurrentDictionary<uint, bool> readyByConnectionId = [];

        /// <summary>Optimistic, held until the host agrees. Safe: no decision reads it.</summary>
        private bool? pendingLocalReady;

        /// <summary>TickCount64, not Unity time: read from the network receive thread.</summary>
        private long pendingSinceTicks;

        private const long PendingReadyTimeoutMs = 3000;

        /// <summary>Via <c>EventManager</c>: direct calls from the transport made a DI cycle that deadlocked on launch.</summary>
        public void SubscribeToLobbyMessages()
        {
            EventManager.SubscribeLobbyReadyChangedEvents(OnLobbyReadyChanged);
            EventManager.SubscribeLobbyReadyStateEvents(OnLobbyReadyState);
            EventManager.SubscribeLobbyRosterEvents(OnLobbyRoster);
        }

        private void OnLobbyReadyChanged(Common.Messages.GameNetworkMessages.LobbyReadyChanged changed) =>
            ApplyClientReady(changed.ConnectionId, changed.IsReady);

        private void OnLobbyReadyState(Common.Messages.GameNetworkMessages.LobbyReadyState state) =>
            ApplyHostState(state.Entries);

        /// <summary>Client: who is here, from the host. Leavers arrive as <c>PlayerDisconnected</c>.</summary>
        private void OnLobbyRoster(Common.Messages.GameNetworkMessages.LobbyRoster roster)
        {
            foreach (var entry in roster.Entries)
            {
                var isHost = entry.ConnectionId == Common.Net.SessionTransport.HostId;
                if (!playerManagerService.AddPlayer(entry.ConnectionId, isHost, isSelf: false, entry.Name))
                {
                    playerManagerService.GetPlayer(entry.ConnectionId).Name = entry.Name;
                }
            }
        }

        public bool IsInLobby => netTransport.HasAllPeersConnected();

        public string LobbyCode => netTransport.Session.RoomCode;

        public string Invite => netTransport.Invite;

        public bool IsLocalPlayerHost =>
            Plugin.Instance?.Mode?.Role == Common.Models.Role.Host;

        public IReadOnlyList<LobbyMemberView> GetMembers()
        {
            var localId = playerManagerService.GetLocalPlayer()?.ConnectionId;

            // Stable order so rows don't swap between refreshes.
            return playerManagerService.GetAllPlayers()
                .OrderByDescending(p => p.IsHost)
                .ThenBy(p => p.ConnectionId)
                .Select(p => new LobbyMemberView(p.ConnectionId, p.Name, p.IsHost, p.ConnectionId == localId, IsReady(p.ConnectionId)))
                .ToList();
        }

        public bool IsLocalPlayerReady
        {
            get
            {
                var local = playerManagerService.GetLocalPlayer();
                return local != null && IsReady(local.ConnectionId);
            }
        }

        public bool AreAllMembersReady
        {
            get
            {
                var members = playerManagerService.GetAllPlayers().ToList();

                // Empty is not ready (unlike ReadinessService's barrier).
                return members.Count > 0 && members.All(p => IsReady(p.ConnectionId));
            }
        }

        public void ToggleLocalReady()
        {
            var local = playerManagerService.GetLocalPlayer();
            if (local == null)
            {
                Plugin.Log.LogWarning("[lobby] Cannot toggle readiness: no local player.");
                return;
            }

            var next = !IsReady(local.ConnectionId);

            if (netTransport.IsHost() == true)
            {
                readyByConnectionId[local.ConnectionId] = next;
                BroadcastReadyState();
                return;
            }

            pendingLocalReady = next;
            pendingSinceTicks = Environment.TickCount64;

            netTransport.SendToHost(
                new Common.Messages.GameNetworkMessages.LobbyReadyChanged
                {
                    ConnectionId = local.ConnectionId,
                    IsReady = next,
                },
                NetDelivery.ReliableOrdered);
        }

        public void ResetReadyState()
        {
            readyByConnectionId.Clear();
            pendingLocalReady = null;
        }

        public void RequestStart()
        {
            if (netTransport.IsHost() != true)
            {
                Plugin.Log.LogWarning("[lobby] Only the host can start the lobby.");
                return;
            }

            // Re-check: the button state can be half a second stale.
            if (!AreAllMembersReady)
            {
                Plugin.Log.LogInfo("[lobby] Start ignored: not every member is ready.");
                return;
            }

            Plugin.Log.LogInfo("[lobby] Host started the lobby; advancing every peer to character selection.");

            // From here the character screens are open; a newcomer would be left behind.
            netTransport.Lock();
            netTransport.SendToAllClients(
                new Common.Messages.GameNetworkMessages.LobbyStartRequested(),
                NetDelivery.ReliableOrdered);

            EventManager.OnLobbyStartRequested();
        }

        private void ApplyClientReady(uint connectionId, bool isReady)
        {
            if (netTransport.IsHost() != true)
            {
                return;
            }

            readyByConnectionId[connectionId] = isReady;
            Plugin.Log.LogInfo($"[lobby] {connectionId} is {(isReady ? "ready" : "not ready")}.");

            BroadcastReadyState();
        }

        /// <summary>May run off the main thread, hence the ConcurrentDictionary.</summary>
        private void ApplyHostState(IEnumerable<Common.Messages.GameNetworkMessages.LobbyReadyEntry> entries)
        {
            readyByConnectionId.Clear();

            foreach (var entry in entries)
            {
                readyByConnectionId[entry.ConnectionId] = entry.IsReady;
            }

            ReconcilePendingReady();
        }

        private void ReconcilePendingReady()
        {
            if (!pendingLocalReady.HasValue)
            {
                return;
            }

            var local = playerManagerService.GetLocalPlayer();
            if (local == null)
            {
                pendingLocalReady = null;
                return;
            }

            var hostSaysReady = readyByConnectionId.TryGetValue(local.ConnectionId, out var v) && v;

            if (hostSaysReady == pendingLocalReady.Value)
            {
                pendingLocalReady = null;
                return;
            }

            if (Environment.TickCount64 - pendingSinceTicks >= PendingReadyTimeoutMs)
            {
                Plugin.Log.LogWarning(
                    $"[lobby] Readiness toggle to {pendingLocalReady.Value} was not acknowledged within " +
                    $"{PendingReadyTimeoutMs} ms; accepting the host's value of {hostSaysReady}.");
                pendingLocalReady = null;
            }
        }

        private void BroadcastReadyState()
        {
            if (netTransport.IsHost() != true)
            {
                return;
            }

            var message = new Common.Messages.GameNetworkMessages.LobbyReadyState();

            foreach (var player in playerManagerService.GetAllPlayers())
            {
                message.Entries.Add(new Common.Messages.GameNetworkMessages.LobbyReadyEntry
                {
                    ConnectionId = player.ConnectionId,
                    IsReady = IsReady(player.ConnectionId),
                });
            }

            netTransport.SendToAllClients(message, NetDelivery.ReliableOrdered);
        }

        private bool IsReady(uint connectionId)
        {
            if (pendingLocalReady.HasValue)
            {
                var local = playerManagerService.GetLocalPlayer();
                if (local != null && local.ConnectionId == connectionId)
                {
                    if (Environment.TickCount64 - pendingSinceTicks < PendingReadyTimeoutMs)
                    {
                        return pendingLocalReady.Value;
                    }

                    pendingLocalReady = null;
                }
            }

            return readyByConnectionId.TryGetValue(connectionId, out var ready) && ready;
        }
    }
}
