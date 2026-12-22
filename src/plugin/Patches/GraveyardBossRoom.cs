using HarmonyLib;
using TeamBonk.Helpers;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(GraveyardBossRoom))]
    internal static class GraveyardBossRoomPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();

        /// <summary>Enlarges world bounds: the boss spawns below them.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(GraveyardBossRoom.Activate))]
        public static void Activate_Prefix(GraveyardBossRoom __instance)
        {
            if (!synchronizationService.HasNetplaySessionInitialized())
            {
                return;
            }

            Plugin.Instance.SetWorldSize(new UnityEngine.Vector3(7500f, 7500f, 7500f));

            BossLamps.Register(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPatch("Update")]
        public static void Update_Postfix(GraveyardBossRoom __instance) => BossLamps.Tick(__instance);

        /// <summary>
        /// <c>CheckSpawnBoss</c> (VA 0x180505F90) dereferences <c>SpawnBoss</c>'s result, null on clients. Prefix-false on
        /// clients: same check, flag and music; the boss comes via <c>SpawnedEnemy</c>. <b>UNVERIFIED, not run in-game.</b>
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch("CheckSpawnBoss")]
        public static bool CheckSpawnBoss_Prefix(GraveyardBossRoom __instance)
        {
            if (!synchronizationService.HasNetplaySessionInitialized() || (synchronizationService.IsServerMode() ?? false))
            {
                return true;
            }

            if (!__instance.hasSpawnedBoss && __instance.isFightingBoss && __instance.spawnBossAtTime <= Assets.Scripts.Utility.MyTime.time)
            {
                __instance.hasSpawnedBoss = true;
                if (MusicController.Instance != null && __instance.musicTrackBoss != null)
                {
                    MusicController.Instance.PlayMusicTrack(__instance.musicTrackBoss);
                }
            }

            return false;
        }
    }
}
