using MemoryPack;

namespace TeamBonk.Common.Messages
{
    /// <summary>The host's timers, once a second: every copy pauses for a slightly different time, so their own clocks drift apart.</summary>
    [MemoryPackable]
    public partial class RunClock : IGameNetworkMessage
    {
        public int Stage;
        public float StageTimer;
        public float RunTimer;
        public float DifficultyTimer;
        public float FinalSwarmTimer;
        public float CryptTimer;
    }
}
