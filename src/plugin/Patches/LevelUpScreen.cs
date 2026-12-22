using Assets.Scripts.Utility;
using HarmonyLib;
using TeamBonk.Helpers;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(LevelupScreen))]
    internal static class LevelUpScreenPatches
    {
        private static readonly Services.ISynchronizationService synchronizationService = Plugin.Services.GetService<Services.ISynchronizationService>();
        private static readonly Services.IEncounterService encounterService = Plugin.Services.GetService<Services.IEncounterService>();

        private static readonly Services.IPlayerManagerService playerManagerService = Plugin.Services.GetService<Services.IPlayerManagerService>();

        [HarmonyPostfix]
        [HarmonyPatch(nameof(LevelupScreen.ShowLevelupScreen))]
        public static void ShowLevelupScreen_Postfix(LevelupScreen __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (encounterService.IsSharedRound || playerManagerService.IsAlone)
            {
                return;
            }

            MyTime.Unpause();
        }
    }
}
