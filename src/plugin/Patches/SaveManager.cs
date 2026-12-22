using HarmonyLib;
using TeamBonk.Common;
using TeamBonk.Configuration;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.IO;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(SaveManager))]
    internal static class SaveManagerPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetRequiredService<ISynchronizationService>();

        /// <summary>In the lobby always: what a player buys or changes there is their own, and no run is going on.</summary>
        private static bool MaySave(string what)
        {
            if (ModConfig.AllowSavesDuringNetplay.Value || Scripts.Modal.LobbyPanel.Current != null
                || !(synchronizationService.HasNetplaySessionInitialized() || synchronizationService.IsLoadingNextLevel()))
            {
                return true;
            }

            Plugin.Log.LogInfo($"Skipping {what} during netplay session");
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(SaveManager.SaveStats))]
        public static bool SaveGame_Prefix()
        {
            return MaySave(nameof(SaveManager.SaveStats));
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(SaveManager.SaveProgression))]
        public static bool SaveProgression_Prefix()
        {
            return MaySave(nameof(SaveManager.SaveProgression));
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(SaveManager.SaveConfig))]
        public static bool SaveConfig_Prefix()
        {
            return MaySave(nameof(SaveManager.SaveConfig));
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(SaveManager.SaveTemp))]
        public static bool SaveTemp_Prefix()
        {
            return MaySave(nameof(SaveManager.SaveTemp));
        }
    }
}
