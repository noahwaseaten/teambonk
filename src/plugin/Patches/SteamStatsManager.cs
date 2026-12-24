using Assets.Scripts.Steam;
using HarmonyLib;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(SteamStatsManager))]
    internal static class SteamStatsManagerPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();

        /// <summary>No Steam stats upload during netplay.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(SteamStatsManager.QueueUpload))]
        public static bool QueueUpload_Prefix()
        {
            if (!synchronizationService.HasNetplaySessionInitialized())
            {
                return true;
            }

            Plugin.Log.LogDebug("Blocked attempt to upload stats to Steam.");
            return false;
        }

        /// <summary>No Steam stats upload during netplay.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(SteamStatsManager.TryUploadStats))]
        public static bool TryUploadStats_Prefix()
        {
            if (!synchronizationService.HasNetplaySessionInitialized())
            {
                return true;
            }

            Plugin.Log.LogDebug("Blocked attempt to upload stats to Steam.");
            return false;
        }
    }
}
