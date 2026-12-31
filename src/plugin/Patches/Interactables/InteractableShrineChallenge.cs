using HarmonyLib;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches.Interactables
{
    [HarmonyPatch(typeof(InteractableShrineChallenge))]
    internal static class InteractableShrineChallengePatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();

        /// <summary>On a guest, whoever started it: the host's shrine does this in the game's own Interact.</summary>
        internal static void ShowDone(InteractableShrineChallenge shrine)
        {
            Plugin.Log.LogDebug($"[challenge] started, on the minimap until now: {shrine.minimapIcon != null}.");
            shrine.done = true;
            shrine.fx.SetActive(true);
            UnityEngine.Object.Destroy(shrine.alertIcon);
            UnityEngine.Object.Destroy(shrine.minimapIcon);
        }

        /// <summary>
        /// OB-15: clients skip <c>EnemyDied</c> (VA <c>0x1804CDFE0</c>): our cosmetic <c>done = true</c> opens its gate
        /// onto an enemy set a client never populates. <b>UNVERIFIED</b> in-game.
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(InteractableShrineChallenge.EnemyDied))]
        public static bool EnemyDied_Prefix()
        {
            // Initialized, not Started: level transitions leave Started while enemies are pooled.
            if (!synchronizationService.HasNetplaySessionInitialized())
            {
                return true;
            }

            // Host owns the challenge; clients receive its results.
            return synchronizationService.IsServerMode() ?? false;
        }
    }
}
