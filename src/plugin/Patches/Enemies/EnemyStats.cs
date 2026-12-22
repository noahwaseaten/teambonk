using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Game.Combat;
using Assets.Scripts.Inventory.Stats;
using HarmonyLib;
using TeamBonk.Helpers;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches.Enemies
{
    [HarmonyPatch(typeof(EnemyStats))]
    internal static class EnemyStatsPatches
    {
        private static readonly IGameBalanceService gameBalanceService = Plugin.Services.GetService<IGameBalanceService>();
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();

        /// <summary>Host scales enemy HP per lobby settings.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(EnemyStats.GetHp))]
        private static void GetHpPostfix(Enemy enemy, ref float __result)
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

            var multiplier = gameBalanceService.GetEnemyHpMultiplier(enemy.enemyFlag);
            if (gameBalanceService.EndlessStage > 1)
            {
                multiplier *= BossNews.EndlessHealth(enemy);
            }

            if ((enemy.enemyFlag & EEnemyFlag.AnyBoss) != 0)
            {
                Plugin.Log.LogInfo($"[balance] boss ({enemy.enemyFlag}): {__result:F0} by the game, x{multiplier:F2} by us; the game's stage: health {CombatScaling.GetStageHpMultiplier():F2}, damage {CombatScaling.GetStageDamageMultiplier():F2}.");
            }

            __result *= multiplier;
        }

        /// <summary>
        /// Endless. <c>GetDamage</c> (VA 0x18041B290) feeds locally taken damage, so no ownership check.
        /// <b>UNVERIFIED</b> in-game.
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(EnemyStats.GetDamage))]
        private static void GetDamagePostfix(ref float __result)
        {
            if (!synchronizationService.HasNetplaySessionInitialized())
            {
                return;
            }

            __result *= gameBalanceService.GetEnemyDamageMultiplier();
        }
    }
}
