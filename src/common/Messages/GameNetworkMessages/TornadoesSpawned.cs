using MemoryPack;

namespace TeamBonk.Common.Messages
{
    [MemoryPackable]
    public partial class TornadoesSpawned : IGameNetworkMessage
    {
        public int Amount { get; set; }
    }
}
