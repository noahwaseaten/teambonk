using MemoryPack;

namespace TeamBonk.Common.Messages.GameNetworkMessages
{
    /// <summary>What one player has done in this run so far. Each player counts their own; the end screen compares them.</summary>
    [MemoryPackable]
    public partial class PlayerRunStats : IGameNetworkMessage, IFromPlayer
    {
        public uint PlayerId { get; set; }
        uint IFromPlayer.Sender { set => PlayerId = value; }

        public double Damage { get; set; }
        public int Kills { get; set; }
        public int Elites { get; set; }
        /// <summary>Mini-bosses included.</summary>
        public int Bosses { get; set; }
        public double BossDamage { get; set; }
        public double BiggestHit { get; set; }
        public int Crits { get; set; }
        public int Revives { get; set; }
        public int Downs { get; set; }
        /// <summary>The weapon, item or effect that did the most damage, by the game's internal name.</summary>
        public string BestSource { get; set; } = "";
        public double BestDamage { get; set; }
    }
}
