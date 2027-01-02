using TeamBonk.Common.Models;
using MemoryPack;

namespace TeamBonk.Common.Messages
{
    public enum Find : byte
    {
        Cage,
        CageKey,
        Banana,
        Unlock,

        /// <summary>In the crypt, the plate that opens a way.</summary>
        Plate,
    }

    /// <summary>A player took something that belongs to a quest. It counts for the whole team. By its place, because not all of them have an id.</summary>
    [MemoryPackable]
    public partial class FoundForTeam : IGameNetworkMessage, IFromPlayer
    {
        public uint OwnerId { get; set; }
        public Find What { get; set; }
        public QuantizedVector3 Position { get; set; } = new();
        uint IFromPlayer.Sender { set => OwnerId = value; }
    }
}
