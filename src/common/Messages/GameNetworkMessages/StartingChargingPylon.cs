using MemoryPack;

namespace TeamBonk.Common.Messages
{
    [MemoryPackable]
    public partial class StartingChargingPylon : IGameNetworkMessage
    {
        public uint PylonNetplayId;
        public uint PlayerChargingId;
    }
}
