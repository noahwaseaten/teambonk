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

        /// <summary>Shrines that finished with two or more players in them.</summary>
        public int SharedShrines { get; set; }
        /// <summary>Chests this player opened after a teammate had pointed at them.</summary>
        public int PointedChests { get; set; }
        /// <summary>The run is over for this player, and these numbers are the last.</summary>
        public bool IsFinal { get; set; }

        /// <summary>Comes another way, because versions before 3.1 do not know it.</summary>
        [MemoryPackIgnore]
        public double DamageTaken { get; set; }

        /// <summary>For what comes from another computer: it is shown, compared and written to a file.</summary>
        public void Clean()
        {
            static int Count(int value) => System.Math.Clamp(value, 0, 100_000_000); // six of them still fit in an int
            static double Number(double value) => double.IsFinite(value) && value > 0d ? value : 0d;
            Damage = Number(Damage);
            BossDamage = Number(BossDamage);
            BiggestHit = Number(BiggestHit);
            BestDamage = Number(BestDamage);
            DamageTaken = Number(DamageTaken);
            Kills = Count(Kills);
            Elites = Count(Elites);
            Bosses = Count(Bosses);
            Crits = Count(Crits);
            Revives = Count(Revives);
            Downs = Count(Downs);
            SharedShrines = Count(SharedShrines);
            PointedChests = Count(PointedChests);
            var source = (BestSource ?? "").Replace("<", "").Replace(">", "");
            BestSource = source.Length > 40 ? source.Substring(0, 40) : source;
        }
    }
}
