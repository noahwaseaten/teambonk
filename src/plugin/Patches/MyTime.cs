using Assets.Scripts.Utility;
using HarmonyLib;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(MyTime))]
    internal static class MyTimePatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();

        private static readonly ILobbySettingsService lobbySettingsService = Plugin.Services.GetService<ILobbySettingsService>();

        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();

        /// <summary>No pause during netplay when the lobby never pauses, unless nobody else is left or the whole team takes a break.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(MyTime.Pause))]
        public static bool Pause_Postfix()
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            if (!lobbySettingsService.NeverPause || playerManagerService.IsAlone || Helpers.TeamBreak.IsOn)
            {
                return true;
            }

            return false;
        }

        private static float lastSaid = -10f;

        /// <summary>
        /// A lost run stands still from the death to the menu, as in the game itself. Whatever still ends a pause then, such as a choice that
        /// was being made in that moment, would set the enemies on the dead.
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(MyTime.Unpause))]
        public static bool Unpause_Prefix()
        {
            if (!synchronizationService.HasRunEnded() || !MyTime.paused || GameManager.Instance == null || !GameManager.Instance.isGameOver)
            {
                return true;
            }
#if DEBUG
            if (System.Environment.GetEnvironmentVariable("TB_NOGUARD") == "1")
            {
                Plugin.Log.LogInfo("[guard] off: the game goes on after its end.");
                return true;
            }
#endif
            if (UnityEngine.Time.unscaledTime > lastSaid + 5f)
            {
                lastSaid = UnityEngine.Time.unscaledTime;
                Plugin.Log.LogInfo("[guard] The run is over: something wanted the game to go on.");
            }

            return false;
        }
    }
}
