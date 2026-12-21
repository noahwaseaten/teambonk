using MemoryPack;
using System.Collections.Generic;

namespace TeamBonk.Common.Messages.GameNetworkMessages
{
    /// <summary>
    /// Every peer applies the host's settings, never its own. Sent just before <c>RunStarted</c> on the same ReliableOrdered channel.
    /// <b>Positional on the wire:</b> a new field must bump <see cref="Protocol.Version"/>.
    /// </summary>
    [MemoryPackable]
    public partial class LobbySettings : IGameNetworkMessage
    {
        /// <summary>Lifts the game's 80-projectile ceiling on a zero-interval volley.</summary>
        public bool NoProjectileCap { get; set; }

        /// <summary>docs/netplay/18.</summary>
        public bool EndlessEnabled { get; set; }

        /// <summary>Pause and shared XP.</summary>
        public bool SharedExperience { get; set; }

        public bool NoEnemyCap { get; set; }

        public bool SkipChestAnimation { get; set; }

        /// <summary>A second player speeds a charge shrine up; a third adds nothing.</summary>
        public bool ShrineDuoBoost { get; set; }

        /// <summary>How long one player may hold up the others.</summary>
        public int ChoiceSeconds { get; set; } = 30;

        /// <summary>Everything any player has unlocked; empty when the host does not share unlocks.</summary>
        public UnlockSet TeamUnlocks { get; set; } = new();
    }

    /// <summary>Weapon, tome and item ids that can turn up in a run.</summary>
    [MemoryPackable]
    public partial class UnlockSet
    {
        public HashSet<int> Weapons { get; set; } = new();
        public HashSet<int> Tomes { get; set; } = new();
        public HashSet<int> Items { get; set; } = new();

        public void Add(UnlockSet other)
        {
            Weapons.UnionWith(other.Weapons);
            Tomes.UnionWith(other.Tomes);
            Items.UnionWith(other.Items);
        }
    }
}
