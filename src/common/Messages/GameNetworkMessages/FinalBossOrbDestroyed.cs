using MemoryPack;

namespace TeamBonk.Common.Messages
{
    [MemoryPackable]
    public partial class FinalBossOrbDestroyed : IGameNetworkMessage, IFromPlayer
    {
        public uint OrbId { get; set; }
        public uint SenderId { get; set; }
        uint IFromPlayer.Sender { set => SenderId = value; }
    }
}
