using HarmonyLib;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using MonoMod.Utils;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(ChargeShrine))]
    internal static class ChargeShrinePatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();

        [HarmonyPrefix]
        [HarmonyPatch(nameof(ChargeShrine.Awake))]
        public static void Awake_Prefix(ChargeShrine __instance, out bool __state)
        {
#if DEBUG
            __instance.goldChance = System.Environment.GetEnvironmentVariable("TB_GOLD") == "1" ? 0.5f : __instance.goldChance;
#endif
            __state = SameStartPatches.BeginGolden(__instance.transform.position);
        }

        [HarmonyFinalizer]
        [HarmonyPatch(nameof(ChargeShrine.Awake))]
        public static void Awake_Finalizer(bool __state) => SameStartPatches.EndGolden(__state);

        [HarmonyPrefix]
        [HarmonyPatch(nameof(ChargeShrine.OnTriggerEnter))]
        public static bool OnTriggerEnter_Prefix(ChargeShrine __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            if (!Plugin.CAN_SEND_MESSAGES || __instance.completed) // used up: nothing to tell the others
            {
                return true;
            }

            var shrineNetplayId = DynamicData.For(__instance.gameObject).Get<uint?>("netplayId");

            if (shrineNetplayId.HasValue)
            {
                return synchronizationService.OnStartingToChargingShrine(shrineNetplayId.Value);
            }
            else
            {
                Plugin.Log.LogWarning("Charge shrine has no netplay id set!");
            }

            return true;
        }

        /// <summary>
        /// OB-6: only the host completes; each peer fills its own bar (<c>ChargeShrine.Update</c>, VA 0x1804C2E20).
        /// Prefix-false holds a client's completion; Update's "already full" return stops it retrying.
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(ChargeShrine.Complete))]
        public static bool Complete_Prefix(ChargeShrine __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            if (synchronizationService.IsServerMode() ?? false)
            {
                return true;
            }

            if (SynchronizationService.IsApplyingHostShrineCompletion)
            {
                return true;
            }

            synchronizationService.RequestChargeShrineCompletion(__instance);
            return false;
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(ChargeShrine.Complete))]
        public static void Complete_Postfix(ChargeShrine __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (__instance.completed) // a guest's own full bar only asks the host
            {
                Helpers.DuoMark.Set(__instance.circleProgress, 1f);
            }

            synchronizationService.OnChargeShrineCompleted(__instance);
        }

        /// <summary>
        /// The game remembers at a pause whether the humming played, and brings it back after. With teammates a pause can come twice,
        /// and a shrine can start, stop or finish during one; then it hums on forever or stays silent. What counts is whether it charges.
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(ChargeShrine.OnPause))]
        public static void OnPause_Postfix(ChargeShrine __instance, bool paused)
        {
            var loop = __instance.audioLoop;
            if (loop == null || !synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (!__instance.charging || __instance.completed)
            {
                loop.Stop();
            }
            else if (paused)
            {
                loop.Pause();
            }
            else if (!loop.isPlaying)
            {
                loop.Play();
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(ChargeShrine.OnTriggerExit))]
        public static bool OnTriggerExit_Prefix(ChargeShrine __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }
            if (!Plugin.CAN_SEND_MESSAGES || __instance.completed)
            {
                return true;
            }
            var shrineNetplayId = DynamicData.For(__instance.gameObject).Get<uint?>("netplayId");
            if (shrineNetplayId.HasValue)
            {
                return synchronizationService.OnStoppingChargingShrine(shrineNetplayId.Value);
            }
            else
            {
                Plugin.Log.LogWarning("Charge shrine has no netplay id set!");
            }
            return true;
        }
    }
}
