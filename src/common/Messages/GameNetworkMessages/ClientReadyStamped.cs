using MemoryPack;

namespace TeamBonk.Common.Messages.GameNetworkMessages
{
    /// <summary>
    /// Replaces <see cref="ClientInGameReady"/> (tag 1). Carries <see cref="ConnectionId"/>: the relay path has no trusted sender identity.
    /// New type, not new fields on tag 1: MemoryPack is positional.
    /// </summary>
    [MemoryPackable]
    public partial class ClientReadyStamped : IGameNetworkMessage, IFromPlayer
    {
        public uint ConnectionId { get; set; }
        uint IFromPlayer.Sender { set => ConnectionId = value; }

        public uint SessionId { get; set; }

        public uint RoundId { get; set; }
    }
}
