using MemoryPack;

namespace TeamBonk.Common.Messages.GameNetworkMessages
{
    /// <summary>
    /// SE-5: "I have chosen", stamped with the round it belongs to.
    /// </summary>
    [MemoryPackable]
    public partial class EncounterClosedStamped : IGameNetworkMessage, IFromPlayer
    {
        public uint OwnerId { get; set; }
        uint IFromPlayer.Sender { set => OwnerId = value; }

        /// <summary>0 until learned from a release.</summary>
        public uint SessionId { get; set; }

        public uint RoundId { get; set; }
    }
}
