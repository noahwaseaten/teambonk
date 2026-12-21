using MemoryPack;

namespace TeamBonk.Common.Messages
{
    /// <summary>
    /// A laser or Dragon's Breath started, changed target or stopped. The game picks the target anew on every machine,
    /// so without this a teammate's beam points at one enemy on their screen and another on yours.
    /// </summary>
    [MemoryPackable]
    public partial class AttackAimed : IGameNetworkMessage, IFromPlayer
    {
        public uint OwnerId;
        uint IFromPlayer.Sender { set => OwnerId = value; }
        public int Weapon;
        public bool Firing;
        public uint EnemyId;
    }
}
