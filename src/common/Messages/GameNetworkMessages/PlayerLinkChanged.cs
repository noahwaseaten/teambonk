using MemoryPack;

namespace TeamBonk.Common.Messages
{
    /// <summary>Host to guests: another player lost their connection and their place is being held, or they are back.</summary>
    [MemoryPackable]
    public partial class PlayerLinkChanged : IGameNetworkMessage
    {
        public uint ConnectionId { get; set; }
        public bool Lost { get; set; }
    }
}
