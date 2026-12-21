using TeamBonk.Common.Models;
using MemoryPack;

namespace TeamBonk.Common.Messages
{
    [MemoryPackable]
    public partial class ProjectilesUpdate : IGameNetworkMessage
    {
        public ICollection<Projectile> Projectiles { get; set; } = new List<Projectile>();
    }
}
