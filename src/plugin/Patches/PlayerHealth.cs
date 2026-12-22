using Assets.Scripts.Inventory__Items__Pickups;
using HarmonyLib;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(PlayerHealth))]
    internal static class PlayerHealthPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();

        [HarmonyPostfix]
        [HarmonyPatch(nameof(PlayerHealth.PlayerDied))]
        public static void PlayerDied_Postfix(PlayerHealth __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            synchronizationService.OnPlayerDied();
        }

        /// <summary>From the local player's death until they are revived.</summary>
        internal static bool IsLocalPlayerDown;

        /// <summary>A team level-up also reaches the dead. Any health would make the game take them for alive, with no way back.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(PlayerHealth.OnLevelUp))]
        [HarmonyPatch(nameof(PlayerHealth.UpdateMaxValues))]
        [HarmonyPatch(nameof(PlayerHealth.Heal))]
        public static void StayDown_Postfix(PlayerHealth __instance)
        {
            if (IsLocalPlayerDown && !playerManagerService.IsRemotePlayerHealth(__instance))
            {
                __instance.hp = 0;
            }
        }

        /// <summary>A teammate's health comes from the network; healing them here as well would only play effects on the wrong player.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerHealth.Heal))]
        public static bool Heal_Prefix(PlayerHealth __instance, ref int __result)
        {
            if (!synchronizationService.HasNetplaySessionStarted() || !playerManagerService.IsRemotePlayerHealth(__instance))
            {
                return true;
            }

            __result = 0;
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerHealth.Tick))]
        public static bool Tick_Prefix(PlayerHealth __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            var isRemotePlayer = playerManagerService.IsRemotePlayerHealth(__instance);
            if (isRemotePlayer)
            {
                return false;
            }

            return true;
        }
    }

    /// <summary>The bar listens to every player's health, and showed a teammate's numbers whenever theirs changed.</summary>
    [HarmonyPatch(typeof(HealthUI))]
    internal static class HealthUIPatches
    {
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();

        [HarmonyPrefix]
        [HarmonyPatch(nameof(HealthUI.UpdateBars))]
        [HarmonyPatch(nameof(HealthUI.OnHeal))]
        [HarmonyPatch(nameof(HealthUI.OnDamageTaken))]
        [HarmonyPatch(nameof(HealthUI.OnMaxValuesChanged))]
        [HarmonyPatch(nameof(HealthUI.OnOverhealChanged))]
        public static bool OwnHealthOnly(PlayerHealth ph) => ph == null || !playerManagerService.IsRemotePlayerHealth(ph);
    }
}
