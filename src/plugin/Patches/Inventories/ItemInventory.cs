using Assets.Scripts.Inventory__Items__Pickups.Items;
using HarmonyLib;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches.Inventories
{
    [HarmonyPatch(typeof(ItemInventory))]
    internal static class ItemInventoryPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();


        /// <summary>
        /// This player's own, whatever led to it. Not <c>CAN_SEND_MESSAGES</c>: that is off while a teammate's chest opens for this player
        /// too, and what came out of those chests the others never heard of.
        /// </summary>
        private static bool IsMine(ItemInventory items) => synchronizationService.HasNetplaySessionStarted()
            && GameManager.Instance?.player?.inventory?.itemInventory is { } mine && mine.Pointer == items.Pointer;

        /// <summary>The overload with a count (0x180442180) only calls this one (0x1804421C0), once for each.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(ItemInventory.AddItem), [typeof(EItem)])]
        public static void AddItem_Postfix(ItemInventory __instance, EItem eItem)
        {
            Interactables.ChestAnimationSkipPatches.NoteItem(eItem);
            if (IsMine(__instance))
            {
                synchronizationService.OnItemAdded(eItem);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(ItemInventory.RemoveItem))]
        public static void RemoveItem_Postfix(ItemInventory __instance, EItem eItem)
        {
            if (IsMine(__instance))
            {
                synchronizationService.OnItemRemoved(eItem);
            }
        }
    }
}
