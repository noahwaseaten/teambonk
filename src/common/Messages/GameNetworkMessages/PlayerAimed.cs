using MemoryPack;

namespace TeamBonk.Common.Messages
{
    /// <summary>To the host, which fires everyone's weapons: the enemy that a player aims at, sent when it changes. See AimLock.</summary>
    [MemoryPackable]
    public partial class PlayerAimed : IGameNetworkMessage, IFromPlayer
    {
        public uint OwnerId { get; set; }

        /// <summary>0 for none.</summary>
        public uint EnemyId { get; set; }

        uint IFromPlayer.Sender { set => OwnerId = value; }
    }
}
