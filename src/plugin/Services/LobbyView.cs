using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace TeamBonk.Services
{
    public readonly struct LobbyMemberView(uint connectionId, string name, bool isHost, bool isLocal, bool isReady, uint character, string skin, bool isStillInRun = false)
    {
        public uint ConnectionId { get; } = connectionId;
        public string Name { get; } = name;
        public bool IsHost { get; } = isHost;
        public bool IsLocal { get; } = isLocal;

        /// <summary>Lobby readiness, not <c>Player.IsReady</c>, which is about loading a level. Of the host: choosing the map.</summary>
        public bool IsReady { get; } = isReady;
        public uint Character { get; } = character;
        public string Skin { get; } = skin;

        /// <summary>See <see cref="Common.Models.Player.IsStillInRun"/>.</summary>
        public bool IsStillInRun { get; } = isStillInRun;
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

        /// <summary>At least one guest, and every one of them ready.</summary>
        bool AreGuestsReady { get; }

        void ToggleLocalReady();

        void ResetReadyState();

        /// <summary>Guest: goes up when the host opens or changes the lobby, and wants our character again.</summary>
        int RosterVersion { get; }

        /// <summary>What to give to friends: a code with its server, or an address. Empty for guests.</summary>
        string Invite { get; }

        /// <summary>Host: tells the guests that the map screen is open, or closed again.</summary>
        void SetChoosingMap(bool choosing);

        /// <summary>Host, on confirming the map: false while somebody is not ready, otherwise nobody can join any more.</summary>
        bool TryLockForRun();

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

            netTransport.Introduced += BroadcastReadyState;
        }

        private void OnLobbyReadyChanged(Common.Messages.GameNetworkMessages.LobbyReadyChanged changed) =>
            ApplyClientReady(changed.ConnectionId, changed.IsReady);

        private void OnLobbyReadyState(Common.Messages.GameNetworkMessages.LobbyReadyState state) =>
            ApplyHostState(state.Entries);

        /// <summary>Client: who is here, from the host. Leavers arrive as <c>PlayerDisconnected</c>.</summary>
        private void OnLobbyRoster(Common.Messages.GameNetworkMessages.LobbyRoster roster)
        {
            RosterVersion++;
            foreach (var entry in roster.Entries)
            {
                var name = Common.Net.SessionTransport.CleanName(entry.Name);
                var isHost = entry.ConnectionId == Common.Net.SessionTransport.HostId;
                if (!playerManagerService.AddPlayer(entry.ConnectionId, isHost, isSelf: false, name))
                {
                    playerManagerService.GetPlayer(entry.ConnectionId).Name = name;
                }
            }
        }

        public int RosterVersion { get; private set; }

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
                .Select(p => new LobbyMemberView(p.ConnectionId, p.Name, p.IsHost, p.ConnectionId == localId, IsReady(p.ConnectionId), p.Character, p.Skin, p.IsStillInRun))
#if DEBUG
                .Concat(Enumerable.Range(0, TestFriends).Select(i => new LobbyMemberView(100u + (uint)i, new[] { "Theo", "Mia", "A very long name", "Sam", "Jo" }[i],
                    false, false, i != 1, new uint[] { 4, 1, 7, 12, 20 }[i], "")))
#endif
                .ToList();
        }

#if DEBUG
        /// <summary>Test harness only: this many friends who are not there.</summary>
        internal static int TestFriends;
#endif

        public bool IsLocalPlayerReady
        {
            get
            {
                var local = playerManagerService.GetLocalPlayer();
                return local != null && IsReady(local.ConnectionId);
            }
        }

        public bool AreGuestsReady
        {
            get
            {
                var guests = playerManagerService.GetAllPlayers().Where(p => !p.IsHost).ToList();
                return guests.Count > 0 && guests.All(p => IsReady(p.ConnectionId));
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

        public void SetChoosingMap(bool choosing)
        {
            var local = playerManagerService.GetLocalPlayer();
            if (netTransport.IsHost() == true && local != null)
            {
                readyByConnectionId[local.ConnectionId] = choosing;
                BroadcastReadyState();
            }
        }

        public bool TryLockForRun()
        {
            if (netTransport.IsHost() != true || !AreGuestsReady)
            {
                return false;
            }

            netTransport.Lock();
            return true;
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
