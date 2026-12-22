using MemoryPack;

namespace TeamBonk.Common.Messages
{
    /// <summary>A player is about to take everyone to the next stage; the others get a moment to finish what they are doing.</summary>
    [MemoryPackable]
    public partial class DepartureStarted : IGameNetworkMessage, IFromPlayer
    {
        public uint OwnerId { get; set; }
        uint IFromPlayer.Sender { set => OwnerId = value; }
    }
}
