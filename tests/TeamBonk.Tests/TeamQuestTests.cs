using System.Linq;
using System.Text.Json;
using TeamBonk.Common;
using TeamBonk.Common.Messages.GameNetworkMessages;
using Xunit;

namespace TeamBonk.Tests
{
    public class TeamQuestTests
    {
        private static TeamQuest Quest(string id) => TeamQuests.All.Single(q => q.Id == id);

        private static RunFacts Run(double damage1 = 100, double damage2 = 100, int kills = 0, int downs = 0, int chests = 0, bool won = false, bool common = true) => new()
        {
            Team = new PlayerRunStats[]
            {
                new() { PlayerId = 1, Damage = damage1, Kills = kills, PointedChests = chests },
                new() { PlayerId = 2, Damage = damage2, Kills = kills, Downs = downs },
            },
            Won = won,
            Tier = 1,
            HasCommonWeapon = common,
        };

        [Fact]
        public void IdsAreUniqueAndRewardsAreLikeTheGames()
        {
            Assert.Equal(TeamQuests.All.Count, TeamQuests.All.Select(q => q.Id).Distinct().Count());
            Assert.All(TeamQuests.All, q => Assert.Contains(q.Silver, new[] { 1, 2, 4, 8 }));
        }

        [Fact]
        public void AQuestIsFinishedOnce()
        {
            var log = new QuestLog();
            log.BeginRun();
            Assert.Empty(log.Update(Run(kills: 2_499), out var changed));
            Assert.True(changed);
            Assert.Equal("kills", Assert.Single(log.Update(Run(kills: 2_500), out _)).Id);
            Assert.Empty(log.Update(Run(kills: 9_000), out _));
            Assert.Empty(log.Update(Run(kills: 9_000), out changed));
            Assert.False(changed);
        }

        [Fact]
        public void AWorseRunTakesNothingAway()
        {
            var log = new QuestLog();
            log.Update(Run(kills: 1_000), out _);
            log.BeginRun();
            log.Update(Run(kills: 10), out _);
            Assert.Equal(2_000, log.ProgressOf(Quest("kills")));
        }

        [Fact]
        public void SomeCountOnFromRunToRun()
        {
            var log = new QuestLog();
            for (var run = 0; run < 3; run++)
            {
                log.BeginRun();
                log.Update(Run(chests: 1), out _);
                log.Update(Run(chests: 2, won: true), out _);
                log.Update(Run(chests: 2, won: true), out _); // the last numbers arrive more than once
            }

            Assert.Equal(6, log.ProgressOf(Quest("pointed-chests")));
            Assert.Equal(3, log.ProgressOf(Quest("wins")));
        }

        [Fact]
        public void WinningConditions()
        {
            var good = new QuestLog().Update(Run(100, 90, won: true, common: false), out _).Select(q => q.Id).ToList();
            Assert.Equal(new[] { "clean-stage", "even", "own-weapons", "clean-win" }, good);
            var bad = new QuestLog().Update(Run(100, 60, downs: 1, won: true), out _);
            Assert.Empty(bad);
            Assert.Empty(new QuestLog().Update(Run(common: false), out _)); // not won
        }

        [Fact]
        public void AloneNothingCounts()
        {
            var run = Run(kills: 9_000, won: true);
            run.Team = run.Team.Take(1).ToList();
            Assert.Empty(new QuestLog().Update(run, out var changed));
            Assert.False(changed);
        }

        [Fact]
        public void AbsurdStatsFromATeammateAreCut()
        {
            var message = new TeamBonk.Common.Messages.GameNetworkMessages.PlayerStatsChanged
            {
                Stats = new() { [16] = 1e30f, [45] = -1e30f, [9] = 1200f, [10] = float.NaN, [11] = float.PositiveInfinity }
            };
            message.Clean(500, 16, 45);

            Assert.Equal(new() { [16] = 500f, [45] = -500f, [9] = 1200f }, message.Stats);
        }

        [Fact]
        public void AbsurdNumbersFromATeammateBreakNothing()
        {
            var run = Run(chests: int.MaxValue, kills: int.MaxValue);
            foreach (var player in run.Team)
            {
                player.PointedChests = player.Downs = int.MaxValue;
                player.Clean();
            }

            Assert.True(run.Team.Sum(p => p.Downs) > 0);
            Assert.Contains("pointed-chests", new QuestLog().Update(run, out _).Select(q => q.Id));
        }

        [Fact]
        public void SilverIsPaidOnceAlsoAfterARestart()
        {
            var log = new QuestLog();
            Assert.False(log.Claim(Quest("kills")));
            log.Update(Run(kills: 5_000), out _);
            Assert.True(log.Claim(Quest("kills")));
            var read = JsonSerializer.Deserialize<QuestLog>(JsonSerializer.Serialize(log));
            Assert.True(read.IsDone(Quest("kills")));
            Assert.False(read.Claim(Quest("kills")));
        }
    }
}
