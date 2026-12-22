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
        /// <summary>Digs and souls so far, from 0 again after 255: a change is shown on every screen.</summary>
        public byte Digs { get; set; }
        public byte Souls { get; set; }
        /// <summary>Four well timed digs in a row, counted the same way.</summary>
        public byte Bonks { get; set; }
        /// <summary>Tenths of a second left to dig somebody out while everybody is down; otherwise 0.</summary>
        public byte LastStand { get; set; }
    }
}
