using System;
using System.Collections.Generic;
using System.Linq;

namespace TeamBonk.Common.Net
{
    /// <summary>One round of everybody choosing at once: who is done, and which round a message belongs to. Knows nothing about the
    /// game, so the tests can run it.</summary>
    /// <remarks>The round id is stamped on every report and release, so a late one cannot end the next round (SE-5, OB-4).</remarks>
    public class ChoiceRound
    {
        private readonly HashSet<uint> done = new();
        private long lastReleased = -1;

        /// <summary>0 until known. Made by the host; a client learns it from the first release.</summary>
        public uint SessionId { get; private set; }

        public uint RoundId { get; private set; }

        public bool ForceClose { get; set; }

        public void Report(uint player) => done.Add(player);

        /// <summary>Somebody is done, so somebody waits.</summary>
        public bool IsUnderWay => done.Count > 0;

        public void Clear()
        {
            done.Clear();
            ForceClose = false;
        }

        /// <summary>A player with a broken link does not hold up the rest; they catch up from the replayed messages.</summary>
        public bool IsClosable(IEnumerable<uint> players, Func<uint, bool> isSuspended) =>
            ForceClose || !Missing(players, isSuspended).Any();

        /// <summary>Who the round is still waiting for.</summary>
        public IEnumerable<uint> Missing(IEnumerable<uint> players, Func<uint, bool> isSuspended) =>
            players.Where(p => !done.Contains(p) && !isSuspended(p));

        public void EnsureSession()
        {
            if (SessionId != 0)
            {
                return;
            }

            // 0 means "not learned" on the wire.
            SessionId = Math.Max(1u, (uint)Environment.TickCount);
            RoundId = 0;
            lastReleased = -1;
        }

        /// <summary>At the end of a run, so messages still under way cannot match the next one.</summary>
        public void ResetSession()
        {
            SessionId = 0;
            RoundId = 0;
            lastReleased = -1;
        }

        public bool IsCurrent(uint sessionId, uint roundId) => IsSession(sessionId) && roundId == RoundId;

        /// <summary>False for a release that was already applied, so a repeated one cannot close the current window.</summary>
        public bool TryRelease(uint sessionId, uint roundId)
        {
            if (!IsSession(sessionId) || roundId <= lastReleased)
            {
                return false;
            }

            if (SessionId == 0)
            {
                SessionId = sessionId;
            }

            lastReleased = roundId;

            // Assigned, not incremented, so someone who missed a release is back in step.
            RoundId = roundId + 1;
            return true;
        }

        private bool IsSession(uint sessionId) => sessionId == 0 || SessionId == 0 || sessionId == SessionId;
    }
}
