using TeamBonk.Common.Models;
using MemoryPack;

namespace TeamBonk.Common.Messages.GameNetworkMessages
{
    [MemoryPackable]
    public partial class PlayerRespawned : IGameNetworkMessage
    {
        public uint OwnerId { get; set; }
        public QuantizedVector3 Position { get; set; }
        /// <summary>Percent of the full health to return with.</summary>
        public byte Health { get; set; }
    }
}
