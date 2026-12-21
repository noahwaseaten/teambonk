using Assets.Scripts.Actors.Player;
using TeamBonk.Common.Messages;

namespace TeamBonk.Extensions
{
    public static class MyPlayerExtensions
    {
        public static AnimatorState GetAnimatorState(this MyPlayer player)
        {
            var state = new AnimatorState();

            if (player == null || player.playerRenderer == null || player.playerRenderer.animator == null)
            {
                return state;
            }

            var animator = player.playerRenderer.animator;


            return new AnimatorState
            {
                AegisShields = (byte)System.Math.Clamp(Patches.ConstantAttacks.AegisAttackPatches.LocalShields, 0, 255),
                IsGrounded = animator.GetBool("grounded"),
                IsMoving = animator.GetBool("moving"),
                IsIdle = animator.GetBool("idle"),
                IsGrinding = animator.GetBool("grinding"),
                IsJumping = animator.GetBool("jumping")
            };
        }
    }
}
