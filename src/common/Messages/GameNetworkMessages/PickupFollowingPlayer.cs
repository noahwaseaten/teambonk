using MemoryPack;

namespace TeamBonk.Common.Messages
{
    [MemoryPackable]
    public partial class PickupFollowingPlayer : IGameNetworkMessage, IFromPlayer
    {
        public uint PickupId { get; set; }
        public uint PlayerId { get; set; }
        uint IFromPlayer.Sender { set => PlayerId = value; }
    }
}
