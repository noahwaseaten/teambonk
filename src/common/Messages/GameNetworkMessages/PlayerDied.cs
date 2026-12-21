using MemoryPack;

namespace TeamBonk.Common.Messages
{
    [MemoryPackable]
    public partial class PlayerDied : IGameNetworkMessage
    {
        public uint PlayerId { get; set; }
    }
}
