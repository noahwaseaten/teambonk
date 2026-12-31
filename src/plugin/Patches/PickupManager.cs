using Assets.Scripts.Inventory__Items__Pickups.Pickups;
using HarmonyLib;
using TeamBonk.Helpers;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using MonoMod.Utils;
using UnityEngine;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(PickupManager))]
    internal static class PickupManagerPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly IPickupManagerService pickupManagerService = Plugin.Services.GetService<IPickupManagerService>();

        /// <summary>Host only, unless explicitly allowed.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PickupManager.SpawnPickup))]
        public static bool SpawnPickup_Prefix(ref bool useRandomOffsetPosition)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            useRandomOffsetPosition = false;

            var isServer = synchronizationService.IsServerMode() ?? false;
            if (isServer)
            {
                return true;
            }

            return Plugin.CAN_SPAWN_PICKUPS;
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(PickupManager.SpawnPickup))]
        public static void SpawnPickup_Postfix(Pickup __result, EPickup ePickup, ref Vector3 pos, int value)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (__result == null)
            {
                return;
            }

            var isServer = synchronizationService.IsServerMode() ?? false;

            if (isServer)
            {
                synchronizationService.OnPickupSpawned(__result, ePickup, pos, value);
            }
        }

        /// <summary>Magnet shrines: XP goes to a random alive player, not just the local one.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PickupManager.PickupAllXp))]
        public static bool PickupAllXp_Postfix()
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            var isServer = synchronizationService.IsServerMode() ?? false;
            if (!isServer)
            {
                return false;
            }

            // Without a body here (just joined, about to leave) nobody can be flown to; the orbs go to the others.
            var targets = new System.Collections.Generic.List<(uint Id, Transform Body)>();
            foreach (var player in playerManagerService.GetAllPlayersAlive())
            {
                if (playerManagerService.IsLocalConnectionId(player.ConnectionId))
                {
                    targets.Add((player.ConnectionId, GameManager.Instance.player.transform));
                    continue;
                }

                var netPlayer = playerManagerService.GetNetPlayerByNetplayId(player.ConnectionId);
                if (netPlayer != null && netPlayer.Model != null)
                {
                    targets.Add((player.ConnectionId, netPlayer.Model.transform));
                }
            }

            if (targets.Count == 0)
            {
                return false;
            }

            foreach ((var pickupId, var pickup) in pickupManagerService.GetAllPickupXp())
            {
                var (id, body) = targets[Random.Range(0, targets.Count)];
                DynamicData.For(pickup).Set("ownerId", id);
                pickup.StartFollowingPlayer(body);
                synchronizationService.SendPickupFollowingPlayer(id, pickupId);
            }

            return false;
        }
    }
}
