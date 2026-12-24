using Assets.Scripts.Managers;
using HarmonyLib;
using TeamBonk.Helpers;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using System.Collections.Generic;
using System.Linq;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(SpawnInteractables))]
    internal class SpawnInteractablesPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IGameBalanceService gameBalanceService = Plugin.Services.GetService<IGameBalanceService>();

        [HarmonyPrefix]
        [HarmonyPatch(nameof(SpawnInteractables.SpawnChests))]
        public static bool SpawnChests_Prefix(SpawnInteractables __instance)
        {
            if (!synchronizationService.HasNetplaySessionInitialized())
            {
                return true;
            }

            var isServer = synchronizationService.IsServerMode();
            if (!isServer.HasValue || !isServer.Value)
            {
                Plugin.Log.LogInfo("Skipping chest spawning on client");
                Plugin.Instance.AddPrefab(__instance.chest);
                Plugin.Instance.AddPrefab(__instance.chestFree);
                return false;
            }

            var freeChestMultiplier = gameBalanceService.GetFreeChestSpawnRateMultiplier();

            __instance.chanceForFreeChest *= freeChestMultiplier;

            return true;
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(SpawnInteractables.SpawnChests))]
        public static void SpawnChests_Postfix(SpawnInteractables __instance)
        {
            var isServer = synchronizationService.IsServerMode();
            if (isServer.HasValue && isServer.Value)
            {
                string[] chests = [__instance.chest.name, __instance.chestFree.name];
                MapObjects.SendNew(name => MapObjects.StartsWithAny(name, chests) && !name.StartsWith("ChestFreeCrypt", System.StringComparison.Ordinal));
            }
        }


        [HarmonyPrefix]
        [HarmonyPatch(nameof(SpawnInteractables.SpawnRails))]
        public static bool SpawnRails_Prefix(SpawnInteractables __instance)
        {
            if (!synchronizationService.HasNetplaySessionInitialized())
            {
                return true;
            }

            var isServer = synchronizationService.IsServerMode();
            if (!isServer.HasValue || !isServer.Value)
            {
                Plugin.Log.LogInfo("Skipping rail spawning on client");
                Plugin.Instance.AddPrefab(__instance.chest);
                Plugin.Instance.AddPrefab(__instance.chestFree);
                return false;
            }

            return true;
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(SpawnInteractables.SpawnRails))]
        public static void SpawnRails_Postfix(SpawnInteractables __instance)
        {
            var isServer = synchronizationService.IsServerMode();
            if (isServer.HasValue && isServer.Value)
            {
                var rails = new List<string>();
                foreach (var rail in __instance.rails)
                {
                    rails.Add(rail.name);
                }

                MapObjects.SendNew(name => MapObjects.StartsWithAny(name, rails));
            }
        }


        /// <summary>Shady Guy counts as a shrine.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(SpawnInteractables.SpawnShrines))]
        public static bool SpawnShrines_Prefix(SpawnInteractables __instance)
        {
            if (!synchronizationService.HasNetplaySessionInitialized())
            {
                return true;
            }

            var isServer = synchronizationService.IsServerMode() ?? false;

            if (!isServer)
            {
                // Client shrine prefabs are registered in MapGenerationController.
                return false;
            }
            return true;
        }

        /// <summary>Omits Shady Guy and Microwave: they are sent from their Start patches once rarity is set.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(SpawnInteractables.SpawnShrines))]
        public static void SpawnShrines_Postfix(SpawnInteractables __instance)
        {
            var isServer = synchronizationService.IsServerMode();
            if (isServer.HasValue && isServer.Value)
            {
                var shrines = MapController.currentMap.shrines
                    .Where(obj => obj.GetComponentInChildren<InteractableShadyGuy>() == null && obj.GetComponentInChildren<InteractableMicrowave>() == null)
                    .Select(obj => obj.name).ToList();
                MapObjects.SendNew(name => MapObjects.StartsWithAny(name, shrines));
            }
        }
    }
}
