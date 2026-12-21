using MemoryPack;

namespace TeamBonk.Common.Messages
{
    [MemoryPackable]
    public partial class ClientInGameReady : IGameNetworkMessage, IFromPlayer
    {
        public uint ConnectionId { get; set; }
        uint IFromPlayer.Sender { set => ConnectionId = value; }
    }
}
