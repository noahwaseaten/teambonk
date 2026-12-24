using Assets.Scripts.Inventory__Items__Pickups.Stats;
using Assets.Scripts.Menu.Shop;
using HarmonyLib;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches
{
    /// <summary>Returns a net player's own stats when requested, not the local player's.</summary>
    [HarmonyPatch(typeof(PlayerStatsNew))]
    internal static class PlayerStatsNewPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static bool shouldIgnoreNextPatch = false;

        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerStatsNew.GetStat))]
        public static bool GetStat_Prefix(EStat stat, ref float __result)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            if (shouldIgnoreNextPatch)
            {
                shouldIgnoreNextPatch = false;
                return true;
            }

            var peaked = playerManagerService.PeakNetplayerPositionRequest();
            if (peaked.HasValue && playerManagerService.IsRemoteConnectionId(peaked.Value))
            {
                var netPlayer = playerManagerService.GetNetPlayerByNetplayId(peaked.Value);
                if (netPlayer == null)
                {
                    return true;
                }

                var theirs = netPlayer.Inventory?.playerStats;
                if (theirs == null)
                {
                    return true;
                }

                shouldIgnoreNextPatch = true;
                try
                {
                    __result = theirs.GetStat(stat);
                }
                finally
                {
                    shouldIgnoreNextPatch = false; // left on, the next question about somebody else was answered with our own stats
                }

                return false;
            }

            return true;
        }
    }
}
