using MemoryPack;

namespace TeamBonk.Common.Models
{
    [MemoryPackable]
    public partial class QuantizedRotation
    {
        public ushort QuantizedYaw { get; set; }
    }
}
