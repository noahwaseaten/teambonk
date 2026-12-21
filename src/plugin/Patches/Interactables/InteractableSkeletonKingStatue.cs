using HarmonyLib;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches.Interactables
{
    [HarmonyPatch(typeof(InteractableSkeletonKingStatue))]
    internal static class InteractableSkeletonKingStatuePatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetRequiredService<ISynchronizationService>();

        /// <summary>Client deactivates the statue manually.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(InteractableSkeletonKingStatue.Interact))]
        public static void Interact_Postfix(InteractableSkeletonKingStatue __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }
            var isHost = synchronizationService.IsServerMode() ?? false;
            if (!isHost)
            {
                __instance.gameObject.SetActive(false);
            }
        }
    }
}
