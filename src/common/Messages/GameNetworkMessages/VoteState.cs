using MemoryPack;

namespace TeamBonk.Common.Messages
{
    /// <summary>Host to guests, whenever something changes: the whole vote, so that a lost step cannot matter.</summary>
    [MemoryPackable]
    public partial class VoteState : IGameNetworkMessage
    {
        public byte VoteId { get; set; }
        public byte Topic { get; set; }
        public uint AskedBy { get; set; }
        public uint[] Voters { get; set; } = System.Array.Empty<uint>();
        public uint[] Yes { get; set; } = System.Array.Empty<uint>();
        public uint[] No { get; set; } = System.Array.Empty<uint>();
        /// <summary>Null while the vote is open.</summary>
        public bool? Passed { get; set; }
        public float X { get; set; }
        public float Z { get; set; }
        /// <summary>How many questions come after this one, and who asks the first of them what.</summary>
        public byte Waiting { get; set; }
        public byte NextTopic { get; set; }
        public uint NextBy { get; set; }
    }
}
