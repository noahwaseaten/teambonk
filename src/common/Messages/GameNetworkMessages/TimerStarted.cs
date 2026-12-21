using MemoryPack;

namespace TeamBonk.Common.Messages.GameNetworkMessages
{
    [MemoryPackable]
    public partial class TimerStarted : IGameNetworkMessage, IFromPlayer
    {
        public bool IsDungeonTimer { get; set; }
        public uint SenderId { get; set; }
        uint IFromPlayer.Sender { set => SenderId = value; }
    }
}
