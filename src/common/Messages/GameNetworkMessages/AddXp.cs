using MemoryPack;

namespace TeamBonk.Common.Messages.GameNetworkMessages
{
    [MemoryPackable]
    public partial class AddXp : IGameNetworkMessage, IFromPlayer
    {
        public int Amount { get; set; }
        public uint OwnerId { get; set; }
        uint IFromPlayer.Sender { set => OwnerId = value; }
        public float LeftOverXp { get; set; }
        public int Xp { get; set; }
    }
}
