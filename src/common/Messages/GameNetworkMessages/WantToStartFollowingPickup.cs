using MemoryPack;

namespace TeamBonk.Common.Messages.GameNetworkMessages
{
    [MemoryPackable]
    public partial class WantToStartFollowingPickup : IGameNetworkMessage, IFromPlayer
    {
        public uint PickupId { get; set; }
        public uint OwnerId { get; set; }
        uint IFromPlayer.Sender { set => OwnerId = value; }
    }
}
