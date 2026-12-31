using System.Text.Json;
using TeamBonk.Common.Messages.GameNetworkMessages;
using Xunit;

namespace TeamBonk.Tests
{
    public class PlayerRunStatsTests
    {
        [Fact]
        public void A_damage_list_from_another_computer_is_cut_to_what_fits_together()
        {
            var list = new PlayerDamage { Sources = new[] { "Bow" }, Damage = new[] { 5d }, Levels = null };
            list.Clean();
            Assert.Empty(list.Sources);

            list = new PlayerDamage { Sources = new[] { "<b>Bow", null, "Aura" }, Damage = new[] { double.NaN, 5d }, Levels = new[] { -1, 3, 4 } };
            list.Clean();
            Assert.Equal(new[] { "bBow", "" }, list.Sources);
            Assert.Equal(new[] { 0d, 5d }, list.Damage);
            Assert.Equal(new[] { 0, 3 }, list.Levels);
        }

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
