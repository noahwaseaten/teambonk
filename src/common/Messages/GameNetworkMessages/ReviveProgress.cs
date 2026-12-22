using MemoryPack;

namespace TeamBonk.Common.Messages
{
    /// <summary>Host to guests, a few times a second: how far a fallen player's grave is charged.</summary>
    [MemoryPackable]
    public partial class ReviveProgress : IGameNetworkMessage
    {
        public uint OwnerId { get; set; }
        public byte Percent { get; set; }
        /// <summary>Players standing in the ring.</summary>
        public byte Helpers { get; set; }
    }
}
