using TeamBonk.Services;
using Xunit;

namespace TeamBonk
{
    /// <summary>Stands in for the plugin's logger.</summary>
    internal static class Plugin
    {
        internal static readonly SilentLog Log = new();

        internal sealed class SilentLog
        {
            public void LogInfo(object _) { }
            public void LogWarning(object _) { }
        }
    }
}

namespace TeamBonk.Tests
{
    /// <summary>The gate between loading a stage and starting it.</summary>
    public class ReadinessTests
    {
        [Fact]
        public void A_stage_starts_only_when_everyone_has_loaded_it()
        {
            var gate = new ReadinessService();
            var (session, round) = gate.OpenRound([1, 2, 3]);
            Assert.True(gate.TryMarkReady(1, session, round));
            Assert.True(gate.TryMarkReady(2, session, round));
            Assert.True(gate.TryMarkReady(2, session, round)); // said twice
            Assert.False(gate.AreAllParticipantsReady());
            Assert.Equal([3u], gate.MissingParticipants());

            Assert.True(gate.TryMarkReady(3, session, round));
            Assert.True(gate.AreAllParticipantsReady());
        }

        [Fact]
        public void A_report_for_the_last_stage_does_not_start_the_next()
        {
            var gate = new ReadinessService();
            var first = gate.OpenRound([1, 2]);
            gate.CloseRound();
            Assert.False(gate.AreAllParticipantsReady());

            var second = gate.OpenRound([1, 2]);
            gate.TryMarkReady(1, second.SessionId, second.RoundId);
            Assert.False(gate.TryMarkReady(2, first.SessionId, first.RoundId));
            Assert.False(gate.AreAllParticipantsReady());
        }

        [Fact]
        public void A_player_who_leaves_while_loading_holds_nobody_up()
        {
            var gate = new ReadinessService();
            var (session, round) = gate.OpenRound([1, 2]);
            gate.TryMarkReady(1, session, round);
            gate.RemoveParticipant(2);
            Assert.True(gate.AreAllParticipantsReady());
        }

        [Fact]
        public void The_second_run_of_a_lobby_does_not_accept_reports_of_the_first()
        {
            var gate = new ReadinessService();
            var old = gate.OpenRound([1, 2]);
            gate.ResetSession();
            gate.OpenRound([1, 2]);
            Assert.False(gate.TryMarkReady(2, old.SessionId, old.RoundId));
        }
    }
}
