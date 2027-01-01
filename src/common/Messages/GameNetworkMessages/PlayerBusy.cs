using MemoryPack;

namespace TeamBonk.Common.Messages
{
    public enum Busy : byte
    {
        No,
        /// <summary>The pause menu.</summary>
        Menu,
        /// <summary>A window that only this player has, such as a shop.</summary>
        Shop,
        /// <summary>Did not choose in time and has not touched anything since.</summary>
        Away,
        /// <summary>Choosing alone what came while they were down. The game stands still for everyone meanwhile.</summary>
        Choosing,
        /// <summary>Choosing a reward while the game goes on.</summary>
        Picking,
        /// <summary>In a window of a round that stops everyone. It is known from the start that way, and not when the first one is done.</summary>
        Round,
    }

    /// <summary>What keeps a player from fighting, sent when it changes. Everyone needs it: see TeamBreak.</summary>
    [MemoryPackable]
    public partial class PlayerBusy : IGameNetworkMessage, IFromPlayer
    {
        public uint OwnerId { get; set; }
        public Busy With { get; set; }
        uint IFromPlayer.Sender { set => OwnerId = value; }
    }
}
