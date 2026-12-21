using MemoryPack;

namespace TeamBonk.Common.Messages
{
    [MemoryPackable]
    public partial class ChestOpened : IGameNetworkMessage, IFromPlayer
    {
        public uint ChestId { get; set; }
        public uint OwnerId { get; set; }
        uint IFromPlayer.Sender { set => OwnerId = value; }
    }
}
