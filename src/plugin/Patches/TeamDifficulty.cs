using Assets.Scripts.Inventory__Items__Pickups.Stats;
using Assets.Scripts.Menu.Shop;
using HarmonyLib;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches
{
    /// <summary>
    /// OB-26: Difficulty is the team's mean for whoever asks: the enemies' health, speed, numbers and damage, and the stats screen.
    /// The stats in <see cref="PlayerStatsSyncService.TeamBest"/> are those of whoever has the most.
    /// Hooked in <c>PlayerStatsNew.GetStat</c> (forwarded from VA 0x18042B6A0) to avoid a second trampoline.
    /// </summary>
    [HarmonyPatch(typeof(PlayerStatsNew))]
    internal static class PlayerStatsNewTeamDifficultyPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerStatsSyncService playerStatsSyncService = Plugin.Services.GetService<IPlayerStatsSyncService>();

        [HarmonyPostfix]
        [HarmonyPatch(nameof(PlayerStatsNew.GetStat))]
        public static void GetStat_Postfix(EStat stat, ref float __result)
        {
            // Cheapest check first: this runs on every stat read in the game.
            if (stat == EStat.Difficulty && !PlayerStatsSyncService.ReadingOwn && synchronizationService.HasNetplaySessionStarted())
            {
                __result = playerStatsSyncService.GetTeamDifficulty(__result);
            }
            else if (PlayerStatsSyncService.TeamBest(stat) && !PlayerStatsSyncService.ReadingOwn && synchronizationService.HasNetplaySessionInitialized()) // chests: while it loads
            {
                __result = playerStatsSyncService.GetTeamBest(stat, __result);
            }
        }
    }
}
