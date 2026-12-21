using MemoryPack;

namespace TeamBonk.Common.Messages
{
    [MemoryPackable]
    public partial class EnemyExploder : IGameNetworkMessage, IFromPlayer
    {
        public uint EnemyId { get; set; }
        public uint SenderId { get; set; }
        uint IFromPlayer.Sender { set => SenderId = value; }
    }
}
