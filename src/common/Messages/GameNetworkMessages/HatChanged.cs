using MemoryPack;

namespace TeamBonk.Common.Messages.GameNetworkMessages
{
    [MemoryPackable]
    public partial class HatChanged : IGameNetworkMessage, IFromPlayer
    {
        public uint OwnerId { get; set; }
        uint IFromPlayer.Sender { set => OwnerId = value; }
        public int EHat { get; set; }
    }
}
