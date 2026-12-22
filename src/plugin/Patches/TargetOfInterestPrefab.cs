using Assets.Scripts.Actors.Enemies;
using HarmonyLib;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(TargetOfInterestPrefab))]
    internal static class TargetOfInterestPrefabPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IEnemyManagerService enemyManagerService = Plugin.Services.GetService<IEnemyManagerService>();

        [HarmonyPostfix]
        [HarmonyPatch(nameof(TargetOfInterestPrefab.SetEnemy))]
        public static void Update_Prefix(TargetOfInterestPrefab __instance, Enemy enemy)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (enemy == null)
            {
                return;
            }

            drawn.Remove(__instance.GetInstanceID());

            var netplayName = enemyManagerService.GetReviverEnemy_Name(enemy);

            if (!string.IsNullOrEmpty(netplayName))
            {
                __instance.t_name.text = netplayName;
            }

        }

        /// <summary>
        /// The host's updates write a guest's enemy health directly, which the bar does not notice. Raising the game's
        /// A_HealthChange instead redrew only the newest bar when several were up.
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(TargetOfInterestPrefab.Update))]
        public static void Update_Postfix(TargetOfInterestPrefab __instance)
        {
            if (synchronizationService.IsServerMode() != false || __instance.enemy == null)
            {
                return;
            }

            var shown = (__instance.enemy.hp, __instance.enemy.maxHp);
            if (!drawn.TryGetValue(__instance.GetInstanceID(), out var last) || last != shown)
            {
                drawn[__instance.GetInstanceID()] = shown;
                __instance.UpdateHp();
            }
        }

        private static readonly System.Collections.Generic.Dictionary<int, (float, float)> drawn = new();
    }
}
