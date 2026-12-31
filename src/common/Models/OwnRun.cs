using System;
using System.Collections.Generic;
using MemoryPack;
using TeamBonk.Common.Messages;
using TeamBonk.Common.Messages.GameNetworkMessages;

namespace TeamBonk.Common.Models
{
    /// <summary>What a guest has in the run that goes on, for the case that their game crashes.</summary>
    [MemoryPackable]
    public partial class OwnRun
    {
        /// <summary>Of the run. Anything saved in another run is of no use.</summary>
        public int Seed { get; set; }
        public DateTime At { get; set; }

        /// <summary>How the guest got to the host.</summary>
        public string Invite { get; set; } = "";
        public string HostName { get; set; } = "";

        /// <summary>The secret that gets this place in the run back.</summary>
        public ulong Place { get; set; }

        /// <summary>Weapons, tomes and items in the order they came.</summary>
        public List<IGameNetworkMessage> Build { get; set; } = new();
        public List<StatModifierModel> Permanent { get; set; } = new();
        public Dictionary<string, StatModifierModel> Moving { get; set; } = new();
        public Dictionary<int, List<StatModifierModel>> Items { get; set; } = new();
        public List<StatModifierModel> Passive { get; set; } = new();

        /// <summary>Level ups, chests and shrines they had not chosen from yet.</summary>
        public List<int> Pending { get; set; } = new();

        public int Level { get; set; }
        public int Xp { get; set; }
        public int Gold { get; set; }
        public int Hp { get; set; }
        public int Banishes { get; set; }
        public int Refreshes { get; set; }
        public int Skips { get; set; }

        /// <summary>The game's own counters, and who did the damage.</summary>
        public Dictionary<string, float> Counters { get; set; } = new();
        public Dictionary<string, float> Damage { get; set; } = new();
        public PlayerRunStats Numbers { get; set; } = new();
        public double DamageTaken { get; set; }
    }
}
