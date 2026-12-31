using MemoryPack;

namespace TeamBonk.Common.Messages.GameNetworkMessages
{
    /// <summary>What one player did their damage with, the most first. Sent every few seconds and when the run is over.</summary>
    [MemoryPackable]
    public partial class PlayerDamage : IGameNetworkMessage, IFromPlayer
    {
        public const int Most = 12;

        public uint PlayerId { get; set; }
        uint IFromPlayer.Sender { set => PlayerId = value; }

        /// <summary>The game's internal names of weapons, items and effects.</summary>
        public string[] Sources { get; set; } = System.Array.Empty<string>();
        public double[] Damage { get; set; } = System.Array.Empty<double>();
        public int[] Levels { get; set; } = System.Array.Empty<int>();

        /// <summary>For what comes from another computer.</summary>
        public void Clean()
        {
            Sources ??= System.Array.Empty<string>();
            Damage ??= System.Array.Empty<double>();
            Levels ??= System.Array.Empty<int>();
            var count = System.Math.Min(Most, System.Math.Min(Sources.Length, System.Math.Min(Damage.Length, Levels.Length)));
            var (sources, damage, levels) = (new string[count], new double[count], new int[count]);
            for (var i = 0; i < count; i++)
            {
                var source = (Sources[i] ?? "").Replace("<", "").Replace(">", "");
                sources[i] = source.Length > 40 ? source.Substring(0, 40) : source;
                damage[i] = double.IsFinite(Damage[i]) && Damage[i] > 0d ? Damage[i] : 0d;
                levels[i] = System.Math.Clamp(Levels[i], 0, 9999);
            }

            (Sources, Damage, Levels) = (sources, damage, levels);
        }
    }
}
