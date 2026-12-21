using MemoryPack;

namespace TeamBonk.Common.Messages
{
    [MemoryPackable]
    public partial class StartedSwarmEvent : IGameNetworkMessage
    {
        public float Duration;
    }
}
