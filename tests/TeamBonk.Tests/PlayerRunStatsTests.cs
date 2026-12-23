using System.Text.Json;
using TeamBonk.Common.Messages.GameNetworkMessages;
using Xunit;

namespace TeamBonk.Tests
{
    public class PlayerRunStatsTests
    {
        [Fact]
        public void NumbersFromAnotherComputerCanBeSavedAndShown()
        {
            var stats = new PlayerRunStats { Damage = double.NaN, BossDamage = double.PositiveInfinity, Kills = -4, Downs = 2, BestSource = "<size=900>" + new string('a', 100) };
            stats.Clean();
            JsonSerializer.Serialize(stats); // throws on NaN and infinity
            Assert.Equal((0d, 0d, 0, 2), (stats.Damage, stats.BossDamage, stats.Kills, stats.Downs));
            Assert.Equal(40, stats.BestSource.Length);
            Assert.DoesNotContain('<', stats.BestSource);
        }
    }
}
