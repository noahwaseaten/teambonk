using HarmonyLib;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(SkinSelection))]
    internal static class SkinSelectionPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();

        [HarmonyPostfix]
        [HarmonyPatch(nameof(SkinSelection.OnSkinHover))]
        public static void OnSkinSelected_Postfix(SkinSelection __instance, SkinContainer skinContainer)
        {
            if (!synchronizationService.HasNetplaySessionInitialized())
            {
                return;
            }

            synchronizationService.OnSkinSelected(skinContainer.skin);
        }
    }
}
