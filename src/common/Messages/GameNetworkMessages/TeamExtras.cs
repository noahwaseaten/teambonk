using MemoryPack;

namespace TeamBonk.Common.Messages
{
    /// <summary>Right behind <c>LobbySettings</c>, which has no room for more. All on for a guest whose host does not send it.</summary>
    [MemoryPackable]
    public partial class TeamExtras : IGameNetworkMessage
    {
        public bool TeamBonk { get; set; } = true;
        public bool LastStands { get; set; } = true;
        public bool HarderSwarm { get; set; } = true;
    }
}
