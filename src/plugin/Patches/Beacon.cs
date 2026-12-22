using Assets.Scripts.Inventory__Items__Pickups.Items;
using HarmonyLib;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using System.Linq;

namespace TeamBonk.Patches
{
    /// <summary>
    /// A finished charge shrine heals whoever stands at it, if they own a Beacon. Every machine asked only its own player, so the ring
    /// was there for one and not for the others. The team's best Beacon counts for everybody now, by the game's own numbers.
    /// </summary>
    [HarmonyPatch]
    internal static class BeaconPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();

        /// <summary>The items of the teammate with more Beacons than anyone, this player included. Null if there is none.</summary>
        private static ItemInventory BetterBeacons()
        {
            var own = GameManager.Instance?.player?.inventory?.itemInventory;
            if (own == null || !synchronizationService.HasNetplaySessionStarted())
            {
                return null;
            }

            var best = playerManagerService.GetAllPlayers().ToList()
                .Where(p => !playerManagerService.IsLocalConnectionId(p.ConnectionId))
                .Select(p => playerManagerService.FindPlayerInventory(p.ConnectionId)?.itemInventory)
                .Where(items => items != null)
                .OrderByDescending(items => items.GetAmount(EItem.Beacon)).FirstOrDefault();
            return best != null && best.GetAmount(EItem.Beacon) > own.GetAmount(EItem.Beacon) ? best : null;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ChargeShrine), nameof(ChargeShrine.Complete))]
        public static void Complete_Postfix(ChargeShrine __instance, bool __runOriginal)
        {
            if (__runOriginal && __instance.healingZone != null && !__instance.healingZone.activeSelf && BetterBeacons() != null)
            {
                __instance.healingZone.SetActive(true);
            }
        }

        /// <summary>Size and healing are worked out here from the player's items, so for this one call those are the teammate's.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(typeof(HealingZone), nameof(HealingZone.RefreshStats))]
        public static void RefreshStats_Prefix(out ItemInventory __state)
        {
            __state = null;
            var better = BetterBeacons();
            if (better != null)
            {
                var inventory = GameManager.Instance.player.inventory;
                __state = inventory.itemInventory;
                inventory.itemInventory = better;
            }
        }

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(HealingZone), nameof(HealingZone.RefreshStats))]
        public static void RefreshStats_Finalizer(ItemInventory __state)
        {
            if (__state != null)
            {
                GameManager.Instance.player.inventory.itemInventory = __state;
            }
        }
    }
}
