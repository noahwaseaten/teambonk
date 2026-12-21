using MemoryPack;

namespace TeamBonk.Common.Messages
{
    [MemoryPackable]
    public partial class ChestOpened : IGameNetworkMessage
    {
        public uint ChestId { get; set; }
        public uint OwnerId { get; set; }
    }
}
