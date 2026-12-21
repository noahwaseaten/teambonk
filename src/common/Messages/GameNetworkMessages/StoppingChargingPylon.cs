using MemoryPack;

namespace TeamBonk.Common.Messages
{
    [MemoryPackable]
    public partial class StoppingChargingPylon : IGameNetworkMessage, IFromPlayer
    {
        public uint PylonNetplayId;
        public uint PlayerChargingId;
        uint IFromPlayer.Sender { set => PlayerChargingId = value; }
    }
}
