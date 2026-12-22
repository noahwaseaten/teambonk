using Assets.Scripts.Utility;
using HarmonyLib;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(PauseUi))]
    internal static class PauseUiPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();

        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();

        private static readonly IEncounterService encounterService = Plugin.Services.GetService<IEncounterService>();

        private static bool wasOpen;
        private static bool isForWaiting;

        /// <summary>
        /// The map while the others are still choosing. The game keeps it shut as long as a reward is open, which for it is until everyone is
        /// done. Every frame, after the game's own look at the button: it may have closed the map with the same press.
        /// </summary>
        internal static void TickMap()
        {
            var pause = UiManager.Instance.pause;
            if (pause == null)
            {
                return;
            }

            if (encounterService.IsWaiting && MyInputManager.GetButtonDown(MyInputManager.MapOverlay) && pause.IsPaused() == wasOpen)
            {
                if (wasOpen)
                {
                    pause.Resume();
                }
                else
                {
                    pause.Pause();
                    pause.GoToMap();
                    isForWaiting = true;
                }
            }

            wasOpen = pause.IsPaused();
        }

        /// <summary>The fight goes on, so the map must not be in the way.</summary>
        internal static void WaitingOver()
        {
            var pause = UiManager.Instance.pause;
            if (isForWaiting && pause != null && pause.IsPaused())
            {
                pause.Resume();
            }

            isForWaiting = false;
        }

        /// <summary>Closed while the others are still choosing: the game stands still as before.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(PauseUi.OnDisable))]
        public static void OnDisable_Postfix()
        {
            if (synchronizationService.HasNetplaySessionStarted() && encounterService.IsWaiting)
            {
                MyTime.Pause();
            }
        }

        /// <summary>The pause screen does not pause the game in netplay, unless nobody else is left.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(PauseUi.OnEnable))]
        public static void OnEnable_Postfix(PauseUi __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted() || playerManagerService.IsAlone)
            {
                return;
            }

            if (!encounterService.IsWaiting) // the others are still choosing
            {
                MyTime.Unpause();
            }

            try
            {
                Scripts.Modal.TeamBuilds.Show(__instance);
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning($"[pause-menu] no team builds: {ex}"); // the menu itself must always work
            }
        }

    }
}
