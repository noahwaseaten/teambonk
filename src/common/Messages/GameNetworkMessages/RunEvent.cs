using MemoryPack;

namespace TeamBonk.Common.Messages.GameNetworkMessages
{
    /// <summary>Host to all: something happened that the game counts for quests, and only the host's game notices by itself.</summary>
    [MemoryPackable]
    public partial class RunEvent : IGameNetworkMessage
    {
        /// <summary>RunEvents.Kind.</summary>
        public byte What { get; set; }

        /// <summary>The game's number for it, like a time in seconds.</summary>
        public float Value { get; set; }

        /// <summary>How many of this kind there were since the session began, with this one.</summary>
        public int Count { get; set; }
    }
}
