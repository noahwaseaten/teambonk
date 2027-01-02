using System.Collections.Generic;
using TeamBonk.Common.Models;
using MemoryPack;

namespace TeamBonk.Common.Messages
{
    /// <summary>Every tornado there is, a few times a second. One that is missing is gone.</summary>
    [MemoryPackable]
    public partial class TornadoesMoved : IGameNetworkMessage
    {
        public List<TornadoModel> Tornadoes { get; set; } = new();
    }

    [MemoryPackable]
    public partial class TornadoModel
    {
        public uint Id { get; set; }
        public QuantizedVector3 Position { get; set; } = new();

        /// <summary>1 is its full size; they grow when they come and shrink when they go.</summary>
        public float Size { get; set; } = 1f;
    }
}
