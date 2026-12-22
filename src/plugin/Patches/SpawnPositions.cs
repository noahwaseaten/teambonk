using Assets.Scripts.Game.Spawning;
using HarmonyLib;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(SpawnPositions))]
    internal class SpawnPositionsPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();

        /// <summary>Whom a teleporting enemy is after; everything else appears around a random player.</summary>
        internal static uint? Around;

        /// <summary>Spawns enemies around a random player.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(SpawnPositions.GetEnemySpawnPosition))]
        public static void GetEnemySpawnPosition_Prefix(out bool __state)
        {
            __state = false;
            try
            {

                if (!synchronizationService.HasNetplaySessionStarted() || synchronizationService.IsLoadingNextLevel())
                {
                    return;
                }

                var isServer = synchronizationService.IsServerMode();
                if (isServer.HasValue && isServer.Value)
                {
                    var randomPlayerId = Around ?? playerManagerService.GetRandomPlayerAliveConnectionId();

                    if (randomPlayerId.HasValue)
                    {
                        playerManagerService.AddGetNetplayerPosition(randomPlayerId.Value);
                        __state = true;
                    }
                }
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogError($"Error in SpawnPositionsPatch.GetEnemySpawnPosition_Prefix: {ex}");
            }
        }

        /// <summary>
        /// While the id is there, every rigidbody says it stands where that player does (RigidBodyPatches), the enemies' own ones too. It
        /// used to stay until the next enemy was made, which after a teleport or a failed spawn could be long.
        /// </summary>
        [HarmonyFinalizer]
        [HarmonyPatch(nameof(SpawnPositions.GetEnemySpawnPosition))]
        public static void GetEnemySpawnPosition_Finalizer(bool __state)
        {
            if (__state)
            {
                playerManagerService.TryGetGetNetplayerPosition(out _);
            }
        }
    }
}
