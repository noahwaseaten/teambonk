using MemoryPack;

namespace TeamBonk.Common.Messages
{
    [MemoryPackable]
    public partial class PickupApplied : IGameNetworkMessage, IFromPlayer
    {
        public uint PickupId { get; set; }
        public uint OwnerId { get; set; }
        uint IFromPlayer.Sender { set => OwnerId = value; }
    }
}
