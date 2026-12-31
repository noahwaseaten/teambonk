using TeamBonk.Common.Messages;
using MemoryPack;

namespace TeamBonk.Common.Models
{
    [MemoryPackable]
    public partial class Player
    {
        public uint ConnectionId;
        public bool IsHost = false;
        public uint Character = 0;
        public string Skin = "";
        public bool IsReady = false;
        public string Name = "Player";
        public QuantizedVector3 Position = new();
        public AnimatorState AnimatorState { get; set; } = new();
        public MovementState MovementState { get; set; } = new();

        public InventoryInfo Inventory { get; set; } = new();

        public uint Hp = 100;
        public uint MaxHp = 100;
        public uint Shield = 0;
        public uint MaxShield = 0;

        /// <summary><c>EHat</c>, on the record so avatars built later (late join, rebuild) get it.</summary>
        public uint Hat = 0;

        /// <summary>Host only; never part of the frequent player updates.</summary>
        [MemoryPackIgnore]
        public Messages.GameNetworkMessages.UnlockSet Unlocks = new();

        /// <summary>The lobby is open again, and they have yet to come back to it from the end screen.</summary>
        [MemoryPackIgnore]
        public bool IsStillInRun;

    }
}
