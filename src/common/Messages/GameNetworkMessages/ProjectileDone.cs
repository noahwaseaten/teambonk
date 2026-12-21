using MemoryPack;

namespace TeamBonk.Common.Messages
{
    [MemoryPackable]
    public partial class ProjectileDone : IGameNetworkMessage, IFromPlayer
    {
        public uint ProjectileId { get; set; }
        public uint SenderConnectionId { get; set; }
        uint IFromPlayer.Sender { set => SenderConnectionId = value; }
    }
}
