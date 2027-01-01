using MemoryPack;

namespace TeamBonk.Common.Messages
{
    public enum SuggestionStep : byte
    {
        Ask,
        TakeBack,

        /// <summary>Only from the host: not now.</summary>
        Decline,
    }

    /// <summary>A guest would like one of the host's options to be different. A yes needs no message: the host's options change.</summary>
    [MemoryPackable]
    public partial class RuleSuggested : IGameNetworkMessage, IFromPlayer
    {
        public uint OwnerId { get; set; }

        /// <summary>Its place in the list of options.</summary>
        public byte Rule { get; set; }

        public bool On { get; set; }
        public SuggestionStep Step { get; set; }
        uint IFromPlayer.Sender { set => OwnerId = value; }
    }
}
