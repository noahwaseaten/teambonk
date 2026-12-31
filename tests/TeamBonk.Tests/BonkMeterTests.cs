using MemoryPack;
using TeamBonk.Common.Messages;
using TeamBonk.Common;
using TeamBonk.Common.Messages.GameNetworkMessages;
using Xunit;

namespace TeamBonk.Tests
{
    public class BonkMeterTests
    {
        /// <summary>Seconds until it is ready.</summary>
        private static float Fill(int players, float killsPerSecond)
        {
            var meter = new BonkMeter();
            var (seconds, owed) = (0f, 0f);
            while (!meter.IsReady && seconds < 3_600f)
            {
                for (owed += killsPerSecond / 30f; owed >= 1f; owed--)
                {
                    meter.OnKill(isElite: false);
                }

                meter.Tick(1f / 30f, players);
                seconds += 1f / 30f;
            }

            return seconds;
        }

        [Theory]
        [InlineData(2, 5.2f)] // kills per second in runs that were really played
        [InlineData(3, 6.4f)]
        [InlineData(4, 9.2f)]
        public void ARealRunFillsItInAboutThreeMinutes(int players, float killsPerSecond) => Assert.InRange(Fill(players, killsPerSecond), 140f, 200f);

        [Theory]
        [InlineData(2)]
        [InlineData(6)]
        public void ACrowdDoesNotFillItFasterThanTheLimit(int players) => Assert.InRange(Fill(players, 500f), 99f, 102f);

        [Fact]
        public void OneNukeDoesNotFillIt()
        {
            var meter = new BonkMeter();
            for (var i = 0; i < 2_000; i++)
            {
                meter.OnKill(isElite: false);
            }

            for (var i = 0; i < 600; i++)
            {
                meter.Tick(0.1f, 2);
            }

            Assert.InRange(meter.Charge, 0.005f, 0.02f);
        }

        [Fact]
        public void MorePlayersHitHarderButBossesKeepNearlyAll()
        {
            for (var joined = 1; joined < 4; joined++)
            {
                Assert.True(BonkMeter.Radius(joined + 1) > BonkMeter.Radius(joined));
                Assert.True(BonkMeter.Share(joined + 1, false, true) > BonkMeter.Share(joined, false, true));
                Assert.True(BonkMeter.Share(joined + 1, true, false) > BonkMeter.Share(joined, true, false));
            }

            Assert.Equal(1f, BonkMeter.Share(2, false, false));
            Assert.InRange(BonkMeter.Share(6, false, true), 0.079f, 0.081f);
            Assert.True(BonkMeter.Share(6, true, true) < 0.1f); // a boss that is an elite too is a boss
        }

        [Fact]
        public void TheMessageArrivesAsItWasSent()
        {
            IGameNetworkMessage sent = new BonkState { Joined = new uint[] { 3, 1 }, Places = new System.Numerics.Vector3[] { new(1, 2, 3), new(4, 5, 6) }, HasEveryone = true };
            var got = Assert.IsType<BonkState>(MemoryPackSerializer.Deserialize<IGameNetworkMessage>(MemoryPackSerializer.Serialize(sent)));
            Assert.Equal(new uint[] { 3, 1 }, got.Joined);
            Assert.Equal(new System.Numerics.Vector3(4, 5, 6), got.Places[1]);
            Assert.True(got.HasEveryone);
        }
    }
}
