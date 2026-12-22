using MemoryPack;

namespace TeamBonk.Common.Messages
{
    /// <summary>Guest to host: a fallen player pressed jump to dig themselves out.</summary>
    [MemoryPackable]
    public partial class GraveDug : IGameNetworkMessage, IFromPlayer
    {
        public uint OwnerId { get; set; }
        /// <summary>Pressed while the marker was on the green.</summary>
        public bool Hit { get; set; }
        uint IFromPlayer.Sender { set => OwnerId = value; }
    }
}
