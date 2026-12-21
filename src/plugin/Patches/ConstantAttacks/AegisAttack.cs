using Assets.Scripts.Inventory__Items__Pickups.Weapons;
﻿using Assets.Scripts.Game.Combat.ConstantAttacks;
using HarmonyLib;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using MonoMod.Utils;

namespace TeamBonk.Patches.ConstantAttacks
{
    [HarmonyPatch(typeof(AegisAttack))]
    internal static class AegisAttackPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();

        /// <summary>What teammates are told; 0 until the local player owns an Aegis.</summary>
        internal static int LocalShields { get; private set; }

        /// <summary>Blocks FixedUpdate for remote players' Aegis.</summary>

        [HarmonyPrefix]
        [HarmonyPatch(nameof(AegisAttack.FixedUpdate))]
        public static bool FixedUpdate_Prefix(AegisAttack __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            var ownerId = DynamicData.For(__instance).Get<uint?>("ownerId");
            if (!ownerId.HasValue)
            {
                LocalShields = __instance.currentAmount;
                return true;
            }

            var playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
            var ownerPlayer = playerManagerService.GetPlayer(ownerId.Value);
            var localPlayer = playerManagerService.GetLocalPlayer();
            var isLocal = ownerPlayer.ConnectionId == localPlayer.ConnectionId;

            if (isLocal)
            {
                LocalShields = __instance.currentAmount;
            }
            else
            {
                ShowRemoteShieldCount(__instance, ownerPlayer.AnimatorState.AegisShields);
            }

            return isLocal;
        }

        /// <summary>
        /// OB-1: FixedUpdate stays blocked: AmplifyShield (VA 0x1804A43D0) raises the static A_Regen on the local player.
        /// The count comes from the owner.
        /// </summary>
        private static void ShowRemoteShieldCount(AegisAttack aegis, int shields)
        {
            var weaponBase = aegis.weaponBase;
            var renderer = aegis.aegisRenderer;
            if (weaponBase == null || renderer == null)
            {
                return;
            }

            if (aegis.currentAmount == shields)
            {
                return;
            }

            aegis.currentAmount = shields;
            renderer.SetAmount(shields);
        }
    }
}
