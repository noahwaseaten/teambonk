using MemoryPack;

namespace TeamBonk.Common.Messages
{
    [MemoryPackable]
    public partial class StartingChargingShrine : IGameNetworkMessage, IFromPlayer
    {
        public uint ShrineNetplayId;
        public uint PlayerChargingId;
        uint IFromPlayer.Sender { set => PlayerChargingId = value; }
    }
}
