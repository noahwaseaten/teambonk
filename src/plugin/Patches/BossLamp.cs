using HarmonyLib;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using MonoMod.Utils;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(BossLamp))]
    internal static class BossLampPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IGameBalanceService gameBalanceService = Plugin.Services.GetService<IGameBalanceService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();

        [HarmonyPostfix]
        [HarmonyPatch(nameof(BossLamp.Awake))]
        public static void Awake_Postfix(BossLamp __instance)
        {
            if (!synchronizationService.HasNetplaySessionInitialized())
            {
                return;
            }

            __instance.chargeTime = gameBalanceService.GetBossLampRequiredCharge();
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(BossLamp.OnTriggerEnter))]
        public static bool OnTriggerEnter_Prefix(BossLamp __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            if (!Plugin.CAN_SEND_MESSAGES)
            {
                return true;
            }

            var lampNetplayId = DynamicData.For(__instance.gameObject).Get<uint?>("netplayId");

            if (lampNetplayId.HasValue)
            {
                return synchronizationService.OnStartingToChargingLamp(lampNetplayId.Value);
            }
            else
            {
                Plugin.Log.LogWarning("Lamp has no netplay id set!");
            }

            return true;
        }

        /// <summary>Again at every start: whoever is the last one standing does not pay for the teammates who are down.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(BossLamp.OnTriggerEnter))]
        public static void OnTriggerEnter_Postfix(BossLamp __instance)
        {
            if (synchronizationService.HasNetplaySessionStarted())
            {
                __instance.chargeTime = gameBalanceService.GetBossLampRequiredCharge();
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(BossLamp.OnTriggerExit))]
        public static bool OnTriggerExit_Prefix(BossLamp __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }
            if (!Plugin.CAN_SEND_MESSAGES)
            {
                return true;
            }
            var lampNetplayId = DynamicData.For(__instance.gameObject).Get<uint?>("netplayId");
            if (lampNetplayId.HasValue)
            {
                return synchronizationService.OnStoppingChargingLamp(lampNetplayId.Value);
            }
            else
            {
                Plugin.Log.LogWarning("Lamp has no netplay id set!");
            }
            return true;
        }
    }
}
