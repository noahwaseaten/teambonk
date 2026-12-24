using Assets.Scripts.Managers;
using HarmonyLib;
using TeamBonk.Helpers;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using System.Collections.Generic;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(GenerateTileObjects))]
    internal class GenerateTileObjectsPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();

        /// <summary>Clients only register prefabs; the host's spawn messages create the objects.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(GenerateTileObjects.Generate))]
        public static bool Generate_Prefix(GenerateTileObjects __instance, StageData stageData)
        {
            if (!synchronizationService.HasNetplaySessionInitialized())
            {
                return true;
            }

            var isServer = synchronizationService.IsServerMode() ?? false;

            if (!isServer)
            {
                foreach (var prefab in stageData.stageTilePrefabs.flatTilePrefabs)
                {
                    Plugin.Instance.AddPrefab(prefab);
                }

                foreach (var prefab in stageData.stageTilePrefabs.mapSpecificTilesPrefabs)
                {
                    Plugin.Instance.AddPrefab(prefab);
                }

                Plugin.Instance.AddPrefab(__instance.bossSpawner);
                Plugin.Instance.AddPrefab(__instance.bossSpawnerFinal);

                if (MapController.currentMap.eMap == Assets.Scripts._Data.MapsAndStages.EMap.Graveyard)
                {
                    Plugin.Instance.AddPrefab(__instance.graveyardBossPortal);
                }

                Plugin.Log.LogInfo("Skipping tile object spawning on client");

                return false;
            }

            return true;
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(GenerateTileObjects.Generate))]
        public static void Generate_Postfix(GenerateTileObjects __instance, StageData stageData)
        {
            if (!synchronizationService.HasNetplaySessionInitialized())
            {
                return;
            }

            var isServer = synchronizationService.IsServerMode() ?? false;

            if (!isServer)
            {
                return;
            }

            var names = new List<string>();
            foreach (var prefab in stageData.stageTilePrefabs.flatTilePrefabs)
            {
                names.Add(prefab.name);
            }

            foreach (var prefab in stageData.stageTilePrefabs.mapSpecificTilesPrefabs)
            {
                names.Add(prefab.name);
            }

            names.Add(__instance.bossSpawner.name);
            names.Add(__instance.bossSpawnerFinal.name);
            if (MapController.currentMap.eMap == Assets.Scripts._Data.MapsAndStages.EMap.Graveyard)
            {
                names.Add(__instance.graveyardBossPortal.name);
            }

            MapObjects.SendNew(name => MapObjects.StartsWithAny(name, names));
        }
    }
}
