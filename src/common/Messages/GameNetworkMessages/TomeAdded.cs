using MemoryPack;

namespace TeamBonk.Common.Messages
{
    [MemoryPackable]
    public partial class TomeAdded : IGameNetworkMessage, IFromPlayer
    {
        public int Tome { get; set; }
        public uint OwnerId { get; set; }
        uint IFromPlayer.Sender { set => OwnerId = value; }
        public List<StatModifierModel> Upgrades { get; set; }
        public int Rarity { get; set; }
    }
}
