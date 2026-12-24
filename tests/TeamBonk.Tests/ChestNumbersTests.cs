using TeamBonk.Services;
using Xunit;

namespace TeamBonk.Tests
{
    public class ChestNumbersTests
    {
        [Fact]
        public void The_host_takes_only_chests_that_were_there_and_each_once()
        {
            var chests = new ChestNumbers();
            Assert.False(chests.TryOpen(0, isHost: true, 0));
            Assert.Equal(0u, chests.Next());
            Assert.Equal(1u, chests.Next());
            Assert.False(chests.TryOpen(2, isHost: true, 0));
            Assert.True(chests.TryOpen(1, isHost: true, 0));
            Assert.False(chests.TryOpen(1, isHost: true, 0));
            chests.Open(0); // the host's own player was faster
            Assert.False(chests.TryOpen(0, isHost: true, 0));
        }

        [Fact]
        public void A_closed_chest_of_the_last_stage_counts_once_and_not_for_long()
        {
            var chests = new ChestNumbers();
            for (var i = 0; i < 5; i++)
            {
                chests.Next();
            }

            chests.Open(0);
            chests.NextStage(1000);
            chests.NextStage(1000);
            Assert.False(chests.TryOpen(0, isHost: true, 1001)); // was opened there
            Assert.True(chests.TryOpen(1, isHost: true, 1001));
            Assert.False(chests.TryOpen(1, isHost: true, 1001));
            Assert.False(chests.TryOpen(2, isHost: true, 31_000));

            chests.Next();
            chests.Next();
            Assert.True(chests.TryOpen(1, isHost: true, 31_000)); // the new stage's own number 1 is another chest
            chests.NextStage(40_000);
            Assert.False(chests.TryOpen(4, isHost: true, 40_001)); // two stages ago
        }

        [Fact]
        public void A_guest_opens_what_the_host_says_once_a_stage()
        {
            var chests = new ChestNumbers();
            Assert.True(chests.TryOpen(7, isHost: false, 0));
            Assert.False(chests.TryOpen(7, isHost: false, 0));
            chests.NextStage(0);
            Assert.True(chests.TryOpen(7, isHost: false, 0));
        }
    }
}
