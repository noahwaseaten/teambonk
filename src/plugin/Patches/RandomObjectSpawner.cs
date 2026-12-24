using Assets.Scripts.Game.MapGeneration;
using HarmonyLib;
using TeamBonk.Helpers;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using System.Collections.Generic;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(RandomObjectPlacer))]
    internal class RandomObjectPlacerPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();

        /// <summary>Skip object spawning on clients.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(RandomObjectPlacer.RandomObjectSpawner))]
        public static bool RandomObjectSpawner_Prefix(RandomObjectPlacer __instance)
        {
            if (!synchronizationService.HasNetplaySessionInitialized())
            {
                return true;
            }

            var isServer = synchronizationService.IsServerMode() ?? false;
            if (!isServer)
            {
                return false;
            }

            return true;

        }

        /// <summary>Send spawned objects to clients.</summary>

        [HarmonyPostfix]
        [HarmonyPatch(nameof(RandomObjectPlacer.RandomObjectSpawner))]
        public static void RandomObjectSpawner_Postfix(RandomObjectPlacer __instance, RandomMapObject randomObject)
        {
            if (!synchronizationService.HasNetplaySessionInitialized())
            {
                return;
            }

            var isServer = synchronizationService.IsServerMode();
            if (isServer.HasValue && !isServer.Value)
            {
                return;
            }

            var names = new List<string>();
            foreach (var prefab in randomObject.prefabs)
            {
                if (!prefab.name.Contains("Microwave")) // handled in MicrowavePatches
                {
                    names.Add(prefab.name);
                }
            }

            MapObjects.SendNew(name => name != "BarrelMesh" && name != "ArchCollider" && names.Exists(prefab => IsCopyOf(name, prefab)));
        }

        /// <summary>Not a bare prefix: that matched e.g. <c>ChargeShrineFinishFx</c>.</summary>
        private static bool IsCopyOf(string name, string prefab)
            => name == prefab
               || (name.Length > prefab.Length
                   && name.StartsWith(prefab, System.StringComparison.Ordinal)
                   && (name[prefab.Length] == '(' || name[prefab.Length] == ' '));
    }
}
