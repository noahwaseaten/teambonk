using TeamBonk.Common.Models;
using MemoryPack;

namespace TeamBonk.Common.Messages
{
    /// <summary>"Look here." What is there, everyone's own game knows.</summary>
    [MemoryPackable]
    public partial class PlayerPinged : IGameNetworkMessage, IFromPlayer
    {
        public uint OwnerId { get; set; }
        public QuantizedVector3 Position { get; set; } = new();
        uint IFromPlayer.Sender { set => OwnerId = value; }
    }
}
