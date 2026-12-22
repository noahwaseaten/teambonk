using MemoryPack;

namespace TeamBonk.Common.Messages
{
    /// <summary>Guest to host: an answer, or with <see cref="VoteId"/> 0 the question itself.</summary>
    [MemoryPackable]
    public partial class VoteCast : IGameNetworkMessage, IFromPlayer
    {
        public uint OwnerId { get; set; }
        public byte VoteId { get; set; }
        /// <summary>Only with the question.</summary>
        public byte Topic { get; set; }
        /// <summary>Only with the question: where the thing stands, to tell one shrine from another.</summary>
        public float X { get; set; }
        public float Z { get; set; }
        public bool Yes { get; set; }
        uint IFromPlayer.Sender { set => OwnerId = value; }
    }
}
