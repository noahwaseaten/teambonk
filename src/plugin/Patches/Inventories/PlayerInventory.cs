using HarmonyLib;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches.Inventories
{
    [HarmonyPatch(typeof(PlayerInventory))]
    internal static class PlayerInventoryPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();

        /// <summary>No inventory tick (projectiles) when dead; status effects only.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerInventory.PhysicsTick))]
        public static bool PhysicsTick_Prefix(PlayerInventory __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            if (GameManager.Instance.player.inventory != null && __instance == GameManager.Instance.player.inventory && GameManager.Instance.player.IsDead())
            {
                __instance.statusEffects.Tick();
                return false;
            }

            return true;
        }

        /// <summary>Shared XP: gold gains only.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(PlayerInventory.ChangeGold))]
        public static void ChangeGold_Postfix(PlayerInventory __instance, int amount)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (!synchronizationService.IsSharedExperienceEnabled())
            {
                return;
            }

#if DEBUG
            Plugin.Log.LogInfo($"[gold] {amount:+#;-#;0} -> {__instance.goldInt}{(Plugin.CAN_SEND_MESSAGES ? "" : " (applied from the network)")}");
#endif

            if (!Plugin.CAN_SEND_MESSAGES)
            {
                return;
            }

            if (amount < 0)
            {
                return;
            }

            synchronizationService.OnChangeGold(amount);
        }
    }
}
