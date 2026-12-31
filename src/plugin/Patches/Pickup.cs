using Assets.Scripts.Inventory__Items__Pickups.Pickups;
using HarmonyLib;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using MonoMod.Utils;
using UnityEngine;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(Pickup))]
    internal static class PickupPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly IPickupManagerService pickupManagerService = Plugin.Services.GetService<IPickupManagerService>();

        /// <summary>
        /// Whoever picks one of these up picks it up for the team, like the game's own freeze and magnet do here. They fall as often as
        /// for one player, so in a big team most would otherwise go without. Health stays with whoever took it.
        /// </summary>
        internal static bool IsForTeam(EPickup pickup) => IsForAll(pickup) || (pickup is EPickup.Rage or EPickup.Haste or EPickup.Shield or EPickup.Stonks
            && !Plugin.Services.GetRequiredService<ILobbySettingsService>().OriginalGame);

        /// <summary>One world, one freeze: these reach everybody in the original game too.</summary>
        internal static bool IsForAll(EPickup pickup) => pickup is EPickup.Time or EPickup.Magnet;

        /// <summary>Set while a teammate's pickup is given to this player.</summary>
        internal static bool IsGivenByTeam;

        /// <summary>Applies only pickups the local player owns (those for the whole team and shared XP excepted).</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(Pickup.ApplyPickup))]
        public static bool ApplyPickup_Prefix(Pickup __instance, ref bool? __state)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }
            __state = true;

            if (IsGivenByTeam)
            {
                return true;
            }

            var dynPickup = DynamicData.For(__instance);
            var ownerId = dynPickup.Get<uint?>("ownerId");
            if (ownerId.HasValue)
            {
                var isRemote = playerManagerService.IsRemoteConnectionId(ownerId.Value);

                if (isRemote && IsForTeam(__instance.ePickup))
                {
                    __state = null; // it stays until its owner says that they have it: that is when everyone gets it, once
                    return false;
                }

                if (isRemote)
                {
                    __state = false;


                    return false;
                }
            }

            return true;
        }


        [HarmonyPostfix]
        [HarmonyPatch(nameof(Pickup.ApplyPickup))]
        public static void ApplyPickup_Postfix(Pickup __instance, bool? __state)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (__state.HasValue && !__state.Value)
            {
                DynamicData.For(__instance).Data.Clear();
                PickupManager.Instance.DespawnPickup(__instance);
                return;
            }

            var dynPickup = DynamicData.For(__instance);
            var ownerId = dynPickup.Get<uint?>("ownerId");
            if (ownerId.HasValue && playerManagerService.IsRemoteConnectionId(ownerId.Value))
            {
                return;
            }

            if (!Plugin.CAN_SEND_MESSAGES)
            {
                return;
            }

            synchronizationService.OnPickupApplied(__instance);
        }

        /// <summary>Follows if owned, else asks the host; skipped while a request is pending (e.g. a pot).</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(Pickup.StartFollowingPlayer))]
        public static bool StartFollowingPlayer_Prefix(Pickup __instance, ref Transform target)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            var netplayerId = playerManagerService.PeakNetplayerPositionRequest();
            if (netplayerId.HasValue)
            {
                var model = playerManagerService.GetNetPlayerByNetplayId(netplayerId.Value)?.Model;
                if (model != null)
                {
                    target = model.transform;
                }

                return true;
            }

            __instance.pickedUp = false;

            var dynInstance = DynamicData.For(__instance);

            var ownerId = dynInstance.Get<uint?>("ownerId");
            if (ownerId.HasValue)
            {
                return true;
            }

            var hasSent = dynInstance.Get<bool?>("hasSentAlready");
            if (hasSent.HasValue && hasSent.Value)
            {
                return false;
            }

            synchronizationService.OnWantToStartFollowingPickup(__instance);
            return false;
        }
    }
}
