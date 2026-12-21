using MemoryPack;

namespace TeamBonk.Common.Messages.GameNetworkMessages
{
    /// <summary>
    /// Do not merge with <c>ClientReadyStamped</c> (level loaded); conflating them hangs the lobby.
    /// Not a <c>Player</c> field: MemoryPack is positional.
    /// </summary>
    [MemoryPackable]
    public partial class LobbyReadyChanged : IGameNetworkMessage, IFromPlayer
    {
        public uint ConnectionId { get; set; }
        uint IFromPlayer.Sender { set => ConnectionId = value; }

        public bool IsReady { get; set; }
    }
}
