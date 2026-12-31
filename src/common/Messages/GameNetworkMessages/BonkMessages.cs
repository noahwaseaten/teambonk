using System.Numerics;
using MemoryPack;

namespace TeamBonk.Common.Messages.GameNetworkMessages
{
    /// <summary>To the host: starts the Team Bonk, or joins the one that has been started.</summary>
    [MemoryPackable]
    public partial class BonkPressed : IGameNetworkMessage, IFromPlayer
    {
        public uint OwnerId { get; set; }

        uint IFromPlayer.Sender { set => OwnerId = value; }
    }

    /// <summary>From the host, whenever somebody joins and when it lands.</summary>
    [MemoryPackable]
    public partial class BonkState : IGameNetworkMessage
    {
        /// <summary>The first one started it.</summary>
        public uint[] Joined { get; set; } = System.Array.Empty<uint>();

        public float SecondsLeft { get; set; }

        /// <summary>Set once it lands: where each of them is.</summary>
        public Vector3[] Places { get; set; } = System.Array.Empty<Vector3>();

        public bool HasEveryone { get; set; }
    }
}
