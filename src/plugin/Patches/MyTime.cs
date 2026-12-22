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

        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();

        /// <summary>No pause during netplay without shared experience, unless nobody else is left or the whole team takes a break.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(MyTime.Pause))]
        public static bool Pause_Postfix()
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            if (synchronizationService.IsSharedExperienceEnabled() || playerManagerService.IsAlone || Helpers.TeamBreak.IsOn)
            {
                return true;
            }

            return false;
        }

    }
}
