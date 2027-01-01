using Assets.Scripts.Inventory__Items__Pickups;
using HarmonyLib;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using UnityEngine;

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

        private static int blockedHits;

        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerHealth.Damage))]
        public static bool Damage_Prefix(PlayerHealth __instance, out float __state)
        {
            __state = float.NaN;
            if (playerManagerService.IsRemotePlayerHealth(__instance))
            {
                return true;
            }

            if (!Helpers.Protection.IsActive)
            {
                __state = AllOf(__instance);
                return true;
            }

            if (++blockedHits % 25 == 1)
            {
                Plugin.Log.LogInfo($"[protection] {blockedHits} hit(s) stopped so far.");
            }

            return false;
        }

        private static float AllOf(PlayerHealth health) => Mathf.Max(0f, health.hp) + Mathf.Max(0f, health.shield) + Mathf.Max(0f, health.overheal);

        /// <summary>For the end screen: what it cost them, after armour and with the shield.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(PlayerHealth.Damage))]
        public static void Damage_Postfix(PlayerHealth __instance, float __state)
        {
            if (!float.IsNaN(__state))
            {
                Helpers.TeamStats.DamageTaken += Mathf.Max(0f, __state - AllOf(__instance));
            }
        }

        /// <summary>From the local player's death until they are revived.</summary>
        internal static bool IsLocalPlayerDown;

        /// <summary>The run is lost, so nobody is alive in it any more, whatever was still on its way: they would go on fighting until the end screen.</summary>
        internal static void StayDead()
        {
            IsLocalPlayerDown = true;
            if (GameManager.Instance?.player?.inventory?.playerHealth is { } health)
            {
                health.hp = 0;
            }
        }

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

    /// <summary>
    /// The bar listens to every player's health, and showed a teammate's numbers whenever theirs changed.
    /// Hook only UpdateBars: with OnDamageTaken and the other listeners hooked too, the first hit crashed the runtime.
    /// </summary>
    [HarmonyPatch(typeof(HealthUI))]
    internal static class HealthUIPatches
    {
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();

        [HarmonyPrefix]
        [HarmonyPatch(nameof(HealthUI.UpdateBars))]
        public static bool OwnHealthOnly(PlayerHealth ph) => ph == null || !playerManagerService.IsRemotePlayerHealth(ph);
    }
}
