using MemoryPack;

namespace TeamBonk.Common.Messages
{
    [MemoryPackable]
    public partial class WeaponAdded : IGameNetworkMessage, IFromPlayer
    {
        public int Weapon { get; set; }
        public uint OwnerId { get; set; }
        uint IFromPlayer.Sender { set => OwnerId = value; }

        public IEnumerable<StatModifierModel> Upgrades { get; set; }
    }

    [MemoryPackable]
    public partial class StatModifierModel
    {
        public int StatType { get; set; }
        public float Value { get; set; }
        public int ModificationType { get; set; }
    }
}
