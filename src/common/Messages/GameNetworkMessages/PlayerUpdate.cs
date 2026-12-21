using TeamBonk.Common.Models;
using MemoryPack;
using System.Numerics;

namespace TeamBonk.Common.Messages
{
    [MemoryPackable]
    public partial class PlayerUpdate : IGameNetworkMessage, IFromPlayer
    {
        public uint ConnectionId { get; set; }
        uint IFromPlayer.Sender { set => ConnectionId = value; }
        public Vector3 Position { get; set; }
        public MovementState MovementState { get; set; } = new();

        public AnimatorState AnimatorState { get; set; } = new();

        public InventoryInfo Inventory { get; set; } = new();

        public string Name { get; set; } = "";
        public uint Hp { get; set; }
        public uint MaxHp { get; set; }
        public uint Shield { get; set; }
        public uint MaxShield { get; set; }
    }

    [MemoryPackable]
    public partial class AnimatorState
    {
        public bool IsGrounded { get; set; }
        public bool IsMoving { get; set; }
        public bool IsIdle { get; set; }
        public bool IsGrinding { get; set; }

        public bool IsJumping { get; set; }

        /// <summary>Aegis shields left, so teammates see them being used up and coming back.</summary>
        public byte AegisShields { get; set; }
    }

    [MemoryPackable]
    public partial class MovementState
    {
        public QuantizedVector2 AxisInput { get; set; } = new();
        public QuantizedVector3 CameraForward { get; set; } = new();
        public QuantizedVector3 CameraRight { get; set; } = new();
    }
}
