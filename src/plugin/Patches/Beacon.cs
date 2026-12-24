using Assets.Scripts.Inventory.Stats;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Menu.Shop;
using HarmonyLib;
using TeamBonk.Helpers;
using TeamBonk.Patches.Items;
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

        /// <summary>The teammate whose Beacons count, the same on every machine. Null if they are this player's own, or nobody has one.</summary>
        private static (uint Id, ItemInventory Items)? TeammateWithBeacons()
        {
            var own = GameManager.Instance?.player?.inventory?.itemInventory;
            if (own == null || !synchronizationService.HasNetplaySessionStarted())
            {
                return null;
            }

            var best = playerManagerService.GetAllPlayers().ToList()
                .Select(p => (Id: p.ConnectionId, Items: playerManagerService.IsLocalConnectionId(p.ConnectionId)
                    ? own
                    : playerManagerService.FindPlayerInventory(p.ConnectionId)?.itemInventory))
                .Where(p => p.Items != null && p.Items.GetAmount(EItem.Beacon) > 0)
                .OrderByDescending(p => p.Items.GetAmount(EItem.Beacon)).ThenBy(p => p.Id).FirstOrDefault();
            return best.Items == null || playerManagerService.IsLocalConnectionId(best.Id) ? null : best;
        }

        /// <summary>A teammate got or lost one. The rings only listen to this player's own items.</summary>
        internal static void Refresh()
        {
            foreach (var ring in Il2CppFindHelper.FindAll<HealingZone>())
            {
                if (ring != null && ring.gameObject.activeInHierarchy)
                {
                    ring.RefreshStats();
                }
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ChargeShrine), nameof(ChargeShrine.Complete))]
        public static void Complete_Postfix(ChargeShrine __instance, bool __runOriginal)
        {
#if DEBUG
            Plugin.Log.LogInfo($"[beacon] shrine done, ran {__runOriginal}, zone {__instance.healingZone?.activeSelf}, teammate {TeammateWithBeacons()?.Id}, "
                + string.Join(" ", playerManagerService.GetAllPlayers().ToList().Select(p => $"{p.ConnectionId}:{playerManagerService.FindPlayerInventory(p.ConnectionId)?.itemInventory?.GetAmount(EItem.Beacon)}")));
#endif
            if (__runOriginal && __instance.healingZone != null && !__instance.healingZone.activeSelf && TeammateWithBeacons() != null)
            {
                // As the game does for its own: under the shrine it takes over the shrine's scale, 25 times too big to be seen as a ring.
                __instance.healingZone.transform.SetParent(null, true);
                __instance.healingZone.SetActive(true);
            }
        }

        /// <summary>
        /// Healing goes by the Beacons, the ring's width by its owner's Size too. For this one call both are the teammate's: with this
        /// player's Size the ring was as wide as their own build, and nobody saw the same one.
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(typeof(HealingZone), nameof(HealingZone.RefreshStats))]
        public static void RefreshStats_Prefix(out ItemInventory __state)
        {
            __state = null;
            var teammate = TeammateWithBeacons();
            if (teammate != null)
            {
                var inventory = GameManager.Instance.player.inventory;
                __state = inventory.itemInventory;
                inventory.itemInventory = teammate.Value.Items;
                TeammateCombatStats.SizeOwner = teammate.Value.Id;
            }
        }

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(HealingZone), nameof(HealingZone.RefreshStats))]
        public static void RefreshStats_Finalizer(HealingZone __instance, ItemInventory __state)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            var inventory = GameManager.Instance.player.inventory;
            Plugin.Log.LogDebug($"[beacon] ring: radius {__instance.radius:F1}, heals {__instance.healPerInterval:F3} every {__instance.healInterval:F1} s, "
                + $"{inventory.itemInventory.GetAmount(EItem.Beacon)} Beacon(s) of {TeammateCombatStats.SizeOwner?.ToString() ?? "this player"}, "
                + $"size {PlayerStats.GetStat(EStat.SizeMultiplier):F2}, scale {__instance.transform.lossyScale.x:F1}.");
            TeammateCombatStats.SizeOwner = null;
            if (__state != null)
            {
                inventory.itemInventory = __state;
            }
        }
    }
}
