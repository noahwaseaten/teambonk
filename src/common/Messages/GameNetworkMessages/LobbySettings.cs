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
        /// <summary>Lifts the game's 80-projectile ceiling on a zero-interval volley. Always, except in <see cref="OriginalGame"/>.</summary>
        public bool NoProjectileCap { get; set; } = true;

        /// <summary>
        /// Nothing that the game itself does not have, apart from what a team cannot play without. Read from the old switch above, so that
        /// versions from before it can still read the message.
        /// </summary>
        [MemoryPackIgnore]
        public bool OriginalGame => !NoProjectileCap;

        /// <summary>docs/netplay/18.</summary>
        public bool EndlessEnabled { get; set; }

        /// <summary>The same XP and gold for all. The team also stops to choose its rewards, unless <see cref="NeverPause"/>.</summary>
        public bool SharedExperience { get; set; }

        public bool NoEnemyCap { get; set; }

        public bool SkipChestAnimation { get; set; }

        /// <summary>A second player speeds a charge shrine up; a third adds nothing.</summary>
        public bool ShrineDuoBoost { get; set; }

        /// <summary>How long one player may hold up the others.</summary>
        public int ChoiceSeconds { get; set; } = 30;

        /// <summary>Everything any player has unlocked; empty when the host does not share unlocks.</summary>
        public UnlockSet TeamUnlocks { get; set; } = new();

        /// <summary>On the first stage everyone is offered the same.</summary>
        public bool SameStart { get; set; }

        /// <summary>One item per player and stage may change hands.</summary>
        public bool ItemTrading { get; set; }

        /// <summary>Rewards wait until their player opens them, and the game goes on.</summary>
        public bool NeverPause { get; set; }

        /// <summary>Shared XP and pauses stay, and so do instant chests, which are a setting of the game itself: they are how to play it, not what is in it.</summary>
        public void MakeOriginal()
        {
            NoProjectileCap = EndlessEnabled = ShrineDuoBoost = SameStart = ItemTrading = false;
            TeamUnlocks = new();
        }
    }

    /// <summary>Weapon, tome and item ids that can turn up in a run.</summary>
    [MemoryPackable]
    public partial class UnlockSet
    {
        public HashSet<int> Weapons { get; set; } = new();
        public HashSet<int> Tomes { get; set; } = new();
        public HashSet<int> Items { get; set; } = new();

        /// <summary>Far above what the game has; keeps a broken or hostile peer from flooding the pool.</summary>
        private const int MaxIds = 500;

        /// <summary>Safe on a set that came off the wire: missing lists and nonsense ids are dropped.</summary>
        public void Add(UnlockSet other)
        {
            Merge(Weapons, other?.Weapons);
            Merge(Tomes, other?.Tomes);
            Merge(Items, other?.Items);
        }

        private static void Merge(HashSet<int> mine, HashSet<int> theirs)
        {
            if (theirs == null)
            {
                return;
            }

            foreach (var id in theirs)
            {
                if (id >= 0 && id < MaxIds)
                {
                    mine.Add(id);
                }
            }
        }
    }
}
