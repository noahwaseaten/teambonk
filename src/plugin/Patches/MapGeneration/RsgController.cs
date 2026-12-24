using Assets.Scripts.Managers;
using HarmonyLib;
using TeamBonk.Helpers;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using UnityEngine;

namespace TeamBonk.Patches.MapGeneration
{
    [HarmonyPatch(typeof(RsgController._GenerateMap_d__41))]
    internal static class RsgControllerGenerateMapPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();

        /// <summary>What everyone has to know by the same number.</summary>
        internal static bool IsShared(string name) =>
            name.StartsWith("Pot", System.StringComparison.Ordinal) || name.StartsWith("ChestFreeCrypt", System.StringComparison.Ordinal);

        [HarmonyPostfix]
        [HarmonyPatch(nameof(RsgController._GenerateMap_d__41.MoveNext))]
        public static void MoveNext_Postfix(RsgController._GenerateMap_d__41 __instance, bool __result)
        {
            if (!synchronizationService.HasNetplaySessionInitialized())
            {
                return;
            }

            if (__result)
            {
                return;
            }

            var isHost = synchronizationService.IsServerMode() ?? false;

            if (!isHost)
            {
                return;
            }

            if (MapController.runConfig.mapData.eMap == Assets.Scripts._Data.MapsAndStages.EMap.Graveyard)
            {
                Plugin.Instance.SetWorldSize(new UnityEngine.Vector3(5000f, 5000f, 5000f)); // the crypt lies outside the map bounds
            }

            // Two crypts' ids over one another: a guest's exit could carry the first one's, and using it left the host behind.
            if (Plugin.Services.GetRequiredService<IEndlessRunService>().IsPassingFirstCrypt)
            {
                return;
            }

            var registered = 0;
            foreach (var piece in __instance.__4__this.allPieces)
            {
                var children = Il2CppFindHelper.RuntimeGetComponentsInChildren<Transform>(piece.children);
                foreach (var child in children)
                {
                    if (IsShared(child.name))
                    {
                        synchronizationService.OnSpawnedObjectInCrypt(child.gameObject);
                        registered++;
                    }
                }
            }

            synchronizationService.OnSpawnedObjectInCrypt(__instance.__4__this.rsgEnd.gameObject);

            Plugin.Log.LogInfo($"[objects] Crypt generated: registered {registered} pot/chest object(s) and the exit.");
        }
    }
}
