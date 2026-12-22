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

        /// <summary>The pause screen does not pause the game in netplay, unless nobody else is left.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(PauseUi.OnEnable))]
        public static void OnEnable_Postfix(PauseUi __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted() || playerManagerService.IsAlone)
            {
                return;
            }

            MyTime.Unpause();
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
