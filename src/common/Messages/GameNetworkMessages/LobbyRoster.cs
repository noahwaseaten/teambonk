using MemoryPack;
using System.Collections.Generic;

namespace TeamBonk.Common.Messages.GameNetworkMessages
{
    /// <summary>ReliableOrdered (carries strings). Resent periodically for late joiners.</summary>
    [MemoryPackable]
    public partial class LobbyRoster : IGameNetworkMessage
    {
        public List<LobbyRosterEntry> Entries { get; set; } = new();
    }

    /// <summary>
    /// Who came through Steam, and as whom: for their pictures. Beside the roster, not in it: an older version skips a message it does
    /// not know, but cannot read one that has grown.
    /// </summary>
    [MemoryPackable]
    public partial class PlayerAccounts : IGameNetworkMessage
    {
        public Dictionary<uint, ulong> Accounts { get; set; } = new();
    }

    [MemoryPackable]
    public partial class LobbyRosterEntry
    {
        public uint ConnectionId { get; set; }
        public string Name { get; set; }
    }
}
