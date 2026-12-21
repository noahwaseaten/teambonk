using MemoryPack;

namespace TeamBonk.Common.Messages
{
    [MemoryPackable]
    public partial class StormStarted : IGameNetworkMessage
    {
        public float StormOverAtTime { get; set; }
    }
}
