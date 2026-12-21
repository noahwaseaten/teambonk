using MemoryPack;

namespace TeamBonk.Common.Messages
{
    [MemoryPackable]
    public partial class PlayerDied : IGameNetworkMessage, IFromPlayer
    {
        public uint PlayerId { get; set; }
        uint IFromPlayer.Sender { set => PlayerId = value; }
    }
}
