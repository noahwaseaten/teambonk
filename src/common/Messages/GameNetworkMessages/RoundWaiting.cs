using MemoryPack;

namespace TeamBonk.Common.Messages
{
    /// <summary>Host to guests, whenever somebody is done choosing: who the team is still waiting for.</summary>
    [MemoryPackable]
    public partial class RoundWaiting : IGameNetworkMessage
    {
        public uint RoundId { get; set; }
        public uint[] WaitingFor { get; set; } = System.Array.Empty<uint>();
    }
}
