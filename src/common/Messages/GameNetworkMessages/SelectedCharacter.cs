using MemoryPack;
using System.Collections.Generic;
using TeamBonk.Common.Messages.GameNetworkMessages;

namespace TeamBonk.Common.Messages
{
    [MemoryPackable]
    public partial class SelectedCharacter : IGameNetworkMessage, IFromPlayer
    {
        public uint ConnectionId { get; set; }
        uint IFromPlayer.Sender { set => ConnectionId = value; }
        public uint Character { get; set; }
        public string Skin { get; set; } = "";
        /// <summary>What this player brings to the team's pool.</summary>
        public UnlockSet Unlocks { get; set; } = new();
    }
}
