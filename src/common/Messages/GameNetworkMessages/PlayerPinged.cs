using TeamBonk.Common.Models;
using MemoryPack;

namespace TeamBonk.Common.Messages
{
    /// <summary>"Look here." What stands there, everyone's own game knows; an enemy has to be named, because it moves.</summary>
    [MemoryPackable]
    public partial class PlayerPinged : IGameNetworkMessage, IFromPlayer
    {
        public uint OwnerId { get; set; }
        public QuantizedVector3 Position { get; set; } = new();

        /// <summary>0 when it is not an enemy.</summary>
        public uint EnemyId { get; set; }

        uint IFromPlayer.Sender { set => OwnerId = value; }
    }
}
