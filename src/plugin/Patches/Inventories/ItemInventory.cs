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


        [HarmonyPostfix]
        [HarmonyPatch(nameof(ItemInventory.AddItem), [typeof(EItem)])]
        public static void AddItem_Postfix(EItem eItem)
        {
            Interactables.ChestAnimationSkipPatches.NoteItem(eItem);
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (!Plugin.CAN_SEND_MESSAGES)
            {
                return;
            }

            synchronizationService.OnItemAdded(eItem);
            if (eItem == EItem.Medkit)
            {
                Helpers.ReviveSpeed.NoteMedkit();
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(ItemInventory.RemoveItem))]
        public static void RemoveItem_Postfix(EItem eItem)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (!Plugin.CAN_SEND_MESSAGES)
            {
                return;
            }

            synchronizationService.OnItemRemoved(eItem);
        }
    }
}
