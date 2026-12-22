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

        [HarmonyPostfix]
        [HarmonyPatch(nameof(LevelupScreen.ShowLevelupScreen))]
        public static void ShowLevelupScreen_Postfix(LevelupScreen __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (encounterService.IsSharedRound)
            {
                return;
            }

            if (!GameManager.Instance.player.playerInput.CanInput())
            {
                Plugin.Log.LogInfo("Player cannot input, skipping invincibility on level up screen open.");
                return;
            }

            MyTime.Unpause();

            Protection.Start(5f, windowOpen: true);
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(LevelupScreen.OnClose))]
        public static void OnClose_Postfix(LevelupScreen __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            Protection.WindowClosed(1f);
        }
    }
}
