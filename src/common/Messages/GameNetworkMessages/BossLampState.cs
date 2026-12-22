using MemoryPack;

namespace TeamBonk.Common.Messages.GameNetworkMessages
{
    /// <summary>A lamp in the Ghost King's arena went on or out. From a guest: its bar filled first.</summary>
    [MemoryPackable]
    public partial class BossLampState : IGameNetworkMessage
    {
        public uint LampNetplayId { get; set; }
        public bool IsOn { get; set; }
    }
}
