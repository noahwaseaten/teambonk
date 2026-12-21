using MemoryPack;

namespace TeamBonk.Common.Models
{
    [MemoryPackable]
    public partial class EnemyModel
    {
        public uint Id { get; set; }

        public float Hp { get; set; }

        public QuantizedVector3 Position { get; set; } = new();

        public QuantizedRotation Yaw { get; set; } = new();

        /// <summary>The game's EDebuff flags (poisoned, frozen, burning...), so clients see them too.</summary>
        public byte Debuffs { get; set; }
    }

}
