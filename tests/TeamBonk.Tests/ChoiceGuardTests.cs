using TeamBonk.Common;
using Xunit;

namespace TeamBonk.Tests
{
    public class ChoiceGuardTests
    {
        /// <summary>Somebody clicks at this pace and stops after a while: how many clicks reach the offers before they stop.</summary>
        [Theory]
        [InlineData(0.12f)]
        [InlineData(0.25f)]
        [InlineData(0.5f)]
        public void ClicksMeantForTheGraveNeverChoose(float pace)
        {
            for (var t = pace; t < 3f; t += pace)
            {
                Assert.False(ChoiceGuard.Opens(t, 0.8f, quiet: pace, wasQuiet: true, clicked: true, wasDigging: true));
            }

            Assert.True(ChoiceGuard.Opens(3.7f, 0.8f, quiet: 0.7f, wasQuiet: true, clicked: false, wasDigging: true));
        }

        [Fact]
        public void EverybodyElseCanClickRightAway() => Assert.True(ChoiceGuard.Opens(0.1f, 0.8f, quiet: 0f, wasQuiet: false, clicked: true, wasDigging: false));

        [Fact]
        public void AStuckButtonLocksNobodyOut() => Assert.True(ChoiceGuard.Opens(5f, 0.8f, quiet: 0f, wasQuiet: false, clicked: false, wasDigging: true));
    }
}
