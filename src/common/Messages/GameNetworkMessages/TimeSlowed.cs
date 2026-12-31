using MemoryPack;

namespace TeamBonk.Common.Messages
{
    /// <summary>A Za Warudo or a Speed Boi went off. The enemies are the host's, so time has to change for everybody.</summary>
    [MemoryPackable]
    public partial class TimeSlowed : IGameNetworkMessage, IFromPlayer
    {
        public uint OwnerId { get; set; }

        public float Seconds { get; set; }

        /// <summary>0: it stands still.</summary>
        public float Speed { get; set; }

        uint IFromPlayer.Sender { set => OwnerId = value; }
    }
}
