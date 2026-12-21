using TeamBonk.Common.Models;
using MemoryPack;

namespace TeamBonk.Common.Messages
{
    [MemoryPackable]
    public partial class TumbleWeedsUpdate : IGameNetworkMessage
    {
        public TumbleWeedModel[] TumbleWeeds { get; set; }
    }
}
