using MemoryPack;

namespace TeamBonk.Common.Messages.GameNetworkMessages
{
    /// <summary>One player hands an item to another, who adds it. Both changes then reach everyone as usual (ItemRemoved, ItemAdded).</summary>
    [MemoryPackable]
    public partial class ItemGiven : IGameNetworkMessage, IFromPlayer
    {
        public uint OwnerId { get; set; }
        uint IFromPlayer.Sender { set => OwnerId = value; }

        public uint ToId { get; set; }
        public int EItem { get; set; }
    }
}
