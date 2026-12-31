using System.Collections.Generic;
using MemoryPack;

namespace TeamBonk.Common.Messages.GameNetworkMessages
{
    /// <summary>Host to a player who was in this run before: this is where the team is now, load it.</summary>
    [MemoryPackable]
    public partial class RunResumed : IGameNetworkMessage
    {
        public RunStarted Run { get; set; } = new();

        /// <summary>The game's index of the stage.</summary>
        public int Stage { get; set; }

        /// <summary>In place of <see cref="Visit"/>.</summary>
        public const int NotNow = -1, IsOver = -2;

        /// <summary>Counts the stages of this run. Sent back in <see cref="BackInRun"/>, because the team may move on in the meantime.</summary>
        public int Visit { get; set; }

        public uint Character { get; set; }
        public string Skin { get; set; } = "";

        /// <summary>Endless: how many rooms the team has left behind, the room it is in, and the one after it.</summary>
        public int Transitions { get; set; }
        public int Room { get; set; }
        public int NextRoom { get; set; }
        public int Loops { get; set; }
    }

    /// <summary>To the host: my map has loaded, send me what happened on it.</summary>
    [MemoryPackable]
    public partial class BackInRun : IGameNetworkMessage, IFromPlayer
    {
        public uint PlayerId { get; set; }
        uint IFromPlayer.Sender { set => PlayerId = value; }
        public int Visit { get; set; }
    }

    /// <summary>Host to a player who is back, after everything that happened before: what the team shares.</summary>
    [MemoryPackable]
    public partial class CaughtUp : IGameNetworkMessage
    {
        public int Xp { get; set; }
        public int Level { get; set; }
        public int Gold { get; set; }
        public int ChestsBought { get; set; }
        public bool IsPortalOpen { get; set; }

        /// <summary>The round of choices that comes next, see <c>ChoiceRound</c>.</summary>
        public uint ChoiceSession { get; set; }
        public uint ChoiceRound { get; set; }

        /// <summary>By the game's name for them: how many chests, shrines and so on this stage had, and how many are used.</summary>
        public Dictionary<string, (int Total, int Used)> Counters { get; set; } = new();
    }

    /// <summary>Host to the others: this player stands on the map again. Follows their entry in the roster and their character.</summary>
    [MemoryPackable]
    public partial class PlayerBack : IGameNetworkMessage
    {
        public uint ConnectionId { get; set; }
    }

    /// <summary>To the host, from the end screen: the same map again, or no longer.</summary>
    [MemoryPackable]
    public partial class PlayAgain : IGameNetworkMessage, IFromPlayer
    {
        public uint PlayerId { get; set; }
        uint IFromPlayer.Sender { set => PlayerId = value; }
        public bool Yes { get; set; }
    }

    /// <summary>Host to all: who wants to play the same map again. With all of them it is on.</summary>
    [MemoryPackable]
    public partial class PlayAgainVotes : IGameNetworkMessage
    {
        public uint[] Players { get; set; } = System.Array.Empty<uint>();
        public bool IsOn { get; set; }
    }
}
