using TeamBonk.Common.Messages;
using TeamBonk.Common.Net;
using System;
using System.Collections.Concurrent;
using System.Linq;
using UnityEngine;

namespace TeamBonk.Services
{
    public interface IEncounterService
    {
        public bool IsClosable();

        public void AddClosedEncounterForPlayer(uint playerId);

        public void ClearClosedEncounters();

        public void Close();
        public void Unclose();

        /// <summary>Host only: tells everyone who is still choosing.</summary>
        void AnnounceWaiting();

        void OnWaiting(RoundWaiting waiting);

        /// <summary>Host only: somebody is done choosing, so the others are being waited for.</summary>
        bool IsUnderWay { get; }

        /// <summary>Has left: nobody waits for them any more.</summary>
        void Forget(uint player);

        /// <summary>Empty while unknown.</summary>
        uint[] WaitingFor { get; }

        /// <summary>For how long the others have been done and waiting for this player. Negative while they are not.</summary>
        float AwaitedSeconds { get; }

        /// <summary>Starts the failsafe clock for this round. Idempotent.</summary>
        public void BeginWaiting();

        public bool IsWaiting { get; }

        public float WaitedSeconds { get; }

        /// <summary>Time in which nobody could choose does not count.</summary>
        void SkipWaiting(float seconds);

        /// <summary>True once a blocked round has outlived <see cref="WaitFailsafeSeconds"/>.</summary>
        public bool HasWaitedTooLong();

        public float WaitFailsafeSeconds { get; }

        /// <summary>The open window is this player's alone (a shop, or a reward owed from while they were dead): it neither
        /// pauses the game nor holds up the others.</summary>
        bool IsPersonal { get; set; }

        /// <summary>Everyone is choosing at the same time, with the game paused.</summary>
        bool IsSharedRound { get; }

        #region Round identity (SE-5)

        /// <summary>0 until known.</summary>
        uint SessionId { get; }

        uint RoundId { get; }

        /// <summary>Host only. Clients learn the session from the first release.</summary>
        void EnsureSession();

        /// <summary>At teardown, so in-flight messages cannot match the next run.</summary>
        void ResetSession();

        /// <summary>A zero <paramref name="sessionId"/> means the sender has not learned it yet.</summary>
        bool IsCurrentStamp(uint sessionId, uint roundId);

        /// <summary>False for an already-applied stamp, so a repeated release cannot close the current window.</summary>
        bool TryApplyRelease(uint sessionId, uint roundId);

        #endregion
    }

    /// <summary><see cref="ChoiceRound"/> plus the clock and the players of the running game. See docs/netplay/07-shared-experience-audit.md.</summary>
    internal class EncounterService(IPlayerManagerService playerManagerService, ILobbySettingsService lobbySettingsService, INetTransport transport) : IEncounterService
    {
        private readonly ChoiceRound round = new();

        // Unscaled: the game is paused while the barrier is up.
        private float waitingSince = -1f;
        private float awaitedSince = -1f;

        public float AwaitedSeconds => awaitedSince < 0f ? -1f : Time.unscaledTime - awaitedSince;

        public float WaitFailsafeSeconds => lobbySettingsService.ChoiceSeconds + 30f;

        public void AddClosedEncounterForPlayer(uint playerId) => round.Report(playerId);

        public void ClearClosedEncounters()
        {
            round.Clear();
            waitingSince = -1f;
            awaitedSince = -1f;
            WaitingFor = [];
        }

        public uint[] WaitingFor { get; private set; } = [];

        public bool IsUnderWay => round.IsUnderWay;

        public void Forget(uint player) => WaitingFor = WaitingFor.Where(id => id != player).ToArray();

        public void AnnounceWaiting()
        {
            var waiting = new RoundWaiting
            {
                RoundId = round.RoundId,
                WaitingFor = round.Missing(playerManagerService.GetAllPlayers().Select(p => p.ConnectionId), transport.IsSuspended).ToArray(),
            };
            transport.SendToAllClients(waiting, NetDelivery.ReliableOrdered);
            OnWaiting(waiting);
        }

        public void OnWaiting(RoundWaiting waiting)
        {
            if (waiting.RoundId == round.RoundId)
            {
                var isAwaited = (waiting.WaitingFor ?? []).Any(playerManagerService.IsLocalConnectionId);
                awaitedSince = !isAwaited ? -1f : awaitedSince < 0f ? Time.unscaledTime : awaitedSince;
                WaitingFor = waiting.WaitingFor ?? [];
            }
        }

        public bool IsClosable() =>
            round.IsClosable(playerManagerService.GetAllPlayers().Select(p => p.ConnectionId), transport.IsSuspended);

        public void Close() => round.ForceClose = true;

        public void Unclose() => round.ForceClose = false;

        public void BeginWaiting()
        {
            if (waitingSince < 0f)
            {
                waitingSince = Time.unscaledTime;
            }
        }

        public bool IsWaiting => waitingSince >= 0f;

        public float WaitedSeconds => waitingSince < 0f ? 0f : Time.unscaledTime - waitingSince;

        public void SkipWaiting(float seconds) => waitingSince += waitingSince < 0f ? 0f : seconds;

        public bool IsPersonal { get; set; }

        public bool IsSharedRound => !IsPersonal && !lobbySettingsService.NeverPause;

        public bool HasWaitedTooLong() => IsWaiting && WaitedSeconds >= WaitFailsafeSeconds;

        public uint SessionId => round.SessionId;

        public uint RoundId => round.RoundId;

        public void EnsureSession() => round.EnsureSession();

        public void ResetSession()
        {
            IsPersonal = false;
            ClearClosedEncounters();
            round.ResetSession();
        }

        public bool IsCurrentStamp(uint sessionId, uint roundId) => round.IsCurrent(sessionId, roundId);

        public bool TryApplyRelease(uint sessionId, uint roundId) => round.TryRelease(sessionId, roundId);
    }
}
