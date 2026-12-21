using MemoryPack;

namespace TeamBonk.Common.Messages.GameNetworkMessages
{
    [MemoryPackable]
    public partial class StartingChargingLamp : IGameNetworkMessage, IFromPlayer
    {
        public uint LampNetplayId { get; set; }
        public uint PlayerChargingId { get; set; }
        uint IFromPlayer.Sender { set => PlayerChargingId = value; }
    }
}
