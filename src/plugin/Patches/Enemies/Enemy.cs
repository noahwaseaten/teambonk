using Assets.Scripts.Actors;
using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using HarmonyLib;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Enemies;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using MonoMod.Utils;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace TeamBonk.Patches.Enemies
{
    [HarmonyPatch(typeof(Enemy))]
    internal static class EnemyPatch
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly IEnemyManagerService enemyManagerService = Plugin.Services.GetService<IEnemyManagerService>();
        private static readonly ITrackerService trackerService = Plugin.Services.GetService<ITrackerService>();

        // OB-57: plus owner-only passive hits; their sources are constants in the passive ctors, not EItem names.
        public static readonly HashSet<string> AllowedDamageSource = new(Enum.GetNames(typeof(EItem))) { "Shadowstep", "Flex" };

        public static readonly DistanceThrottler EnemiesDistanceThrottler = new();

        /// <summary>Host: every enemy goes for the nearest player.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(Enemy.InitEnemy))]
        public static void init_PostFix(Enemy __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            EnemiesDistanceThrottler.Cleanup(__instance);
            var renderer = __instance.GetComponentInChildren<Renderer>();
            if (renderer != null && !renderer.enabled)
            {
                renderer.enabled = true;
            }

            var isServer = synchronizationService.IsServerMode();
            if (isServer.HasValue && isServer.Value)
            {
                // Until the nearest is known, which can be nobody while everyone is down. FIX P0-4: null only during teardown.
                var host = playerManagerService.GetLocalPlayer();
                if (host != null)
                {
                    DynamicData.For(__instance).Set("targetId", host.ConnectionId);
                }

                // PERF 1A: enemies are pooled; reuse the switcher instead of stacking another.
                var switcher = __instance.gameObject.GetComponent<TargetSwitcher>();
                if (switcher == null)
                {
                    switcher = __instance.gameObject.AddComponent<TargetSwitcher>();
                }
                switcher.StartSwitching(__instance);
                enemyManagerService.InitializeSwitcher(switcher, __instance.enemyFlag);
            }
            else
            {
                __instance.basePowerupDropChance = 0f;
                __instance.minStayAtDistance = 0f;
            }
        }

        /// <summary>Registers a local kill so item procs, money and stats track it.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(Enemy.EnemyDied), typeof(DamageContainer))]
        public static void EnemyDied_Prefix(Enemy __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            Items.EventListenerOwnership.NoteKiller(__instance);

            var currentTracker = trackerService.GetCurrentPlayerId();
            if (currentTracker.HasValue && currentTracker.Value != playerManagerService.GetLocalPlayer().ConnectionId) { return; }

            trackerService.RegisterTrack();
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(Enemy.EnemyDied), typeof(DamageContainer))]
        public static void EnemyDied_Postfix(Enemy __instance, DamageContainer dc)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (!Plugin.CAN_SEND_MESSAGES)
            {
                return;
            }

            synchronizationService.OnEnemyDied(__instance, dc, trackerService.GetCurrentPlayerId());
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(Enemy.EnemyDied), [])]
        public static void EnemyDiedWithoutDc_Prefix(Enemy __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            Items.EventListenerOwnership.NoteKiller(__instance);

            var currentTracker = trackerService.GetCurrentPlayerId();
            if (currentTracker.HasValue && currentTracker.Value != playerManagerService.GetLocalPlayer().ConnectionId) { return; }

            trackerService.RegisterTrack();
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(Enemy.EnemyDied), new System.Type[0])]
        public static void EnemyDiedWithoutDc_Postfix(Enemy __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (!Plugin.CAN_SEND_MESSAGES)
            {
                return;
            }

            synchronizationService.OnEnemyDied(__instance, ownerId: trackerService.GetCurrentPlayerId());
        }

        /// <summary>Damage is host-authoritative.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(Enemy.Damage))]
        public static bool Damage_Prefix(Enemy __instance, DamageContainer damageContainer, out bool __state)
        {
            // __state = suppressed; the postfix still runs after a false prefix and must not broadcast.
            __state = false;

            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            // OB-13: Damage (VA 0x1804AC7B0) is the funnel for all game callers and our replicated hits.
            if (EnemyDamageWhilePausedPatches.IsSuppressedForPause())
            {
                __state = true;
                EnemyDamageWhilePausedPatches.RecordSuppressed();
                return false;
            }

            var isServer = synchronizationService.IsServerMode() ?? false;
            if (isServer)
            {
                damageContainer.damage *= Helpers.BigBonk.DamageFactor;
                return true;
            }

            if (!Plugin.Instance.CAN_DAMAGE_ENEMIES)
            {
                return false;
            }

            return true;
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(Enemy.Damage))]
        public static void Damage_Postfix(Enemy __instance, DamageContainer damageContainer, bool __state)
        {
            Report(__instance, damageContainer, __state);
            if (!__state && Helpers.BigBonk.DamageFactor is > 1f and var factor && synchronizationService.HasNetplaySessionStarted() && synchronizationService.IsServerMode() == true)
            {
                damageContainer.damage /= factor; // one container can go to several enemies
            }
        }

        private static void Report(Enemy __instance, DamageContainer damageContainer, bool __state)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (__state)
            {
                return;
            }

            var isServer = synchronizationService.IsServerMode() ?? false;

            // OB-34: a replayed host hit must not be forwarded back (it ping-ponged between peers).
            if (!isServer && Plugin.Instance.CAN_DAMAGE_ENEMIES)
            {
                return;
            }

            // OB-63: nor one replayed under SuppressOutbound (e.g. a host Lightning Orb strike, an item-named source).
            if (!isServer && !Plugin.CAN_SEND_MESSAGES)
            {
                if (AllowedDamageSource.Contains(damageContainer.damageSource))
                {
                    Helpers.ReplayedHitDiagnostics.Suppressed(damageContainer.damageSource);
                }

                return;
            }

            if (isServer || AllowedDamageSource.Contains(damageContainer.damageSource))
            {
                synchronizationService.OnEnemyDamaged(__instance, damageContainer);
            }
        }

        /// <summary>Clients: the host drives enemy movement. On the host it goes to the player it is after, not to a random one.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(Enemy.TeleportToPlayer))]
        public static bool TeleportToPlayer_Prefix(Enemy __instance)
        {
            SpawnPositionsPatches.Around = null;
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            var isServer = synchronizationService.IsServerMode() ?? false;
            if (!isServer)
            {
                return false;
            }

            var target = DynamicData.For(__instance).Get<uint?>("targetId");
            if (target != null && Services.BossDiagnostics.IsBoss(__instance))
            {
                // The game's own search takes any high place, up to the other end of the map. Without a place nearby it keeps walking.
                if (enemyManagerService.PlaceBossInSight(target.Value) is not { } place)
                {
                    return false;
                }

                Plugin.Log.LogInfo($"[boss] {__instance.enemyData?.enemyName} lost {target} and teleports from {At(__instance.transform.position)} to {At(place)}.");
                startCoroutine.Invoke(__instance, [__instance.StartTeleporting(place, false)]);
                return false;
            }

            SpawnPositionsPatches.Around = target;
            return true;
        }

        /// <summary>The Unity libraries this is built against only know the one for managed coroutines.</summary>
        private static readonly System.Reflection.MethodInfo startCoroutine = typeof(MonoBehaviour).GetMethod(nameof(MonoBehaviour.StartCoroutine), [typeof(Il2CppSystem.Collections.IEnumerator)]);

        private static string At(Vector3 at) => System.FormattableString.Invariant($"({at.x:F0}, {at.y:F0}, {at.z:F0})");

        [HarmonyFinalizer]
        [HarmonyPatch(nameof(Enemy.TeleportToPlayer))]
        public static void TeleportToPlayer_Finalizer() => SpawnPositionsPatches.Around = null;

        [HarmonyPrefix]
        [HarmonyPatch(nameof(Enemy.StartTeleporting))]
        public static bool StartTeleporting_Prefix()
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            return synchronizationService.IsServerMode() ?? false;
        }

        /// <summary>Heal is host-only.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(Enemy.Heal))]
        public static bool Heal_Prefix(Enemy __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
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

        /// <summary>No fleeing in netplay.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(Enemy.IsRunningFromPlayer))]
        public static bool IsRunningFromPlayer_Prefix(ref bool __result)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            __result = false;

            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(Enemy.IsStationary))]
        public static bool IsStationary_Prefix(ref bool __result)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }
            __result = false;
            return false;
        }

        // No netplay guard: cleanup is harmless in singleplayer.
        [HarmonyPostfix]
        [HarmonyPatch(nameof(Enemy.EnemyDied), typeof(DamageContainer))]
        public static void EnemyDied_Cleanup(Enemy __instance)
        {
            EnemiesDistanceThrottler.Cleanup(__instance);
        }

        /// <summary>
        /// It still reads where its target is. A guest's enemies may be after somebody who has just left: that failed, and the enemy stayed.
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(Enemy.ReleaseToPool))]
        public static void ReleaseToPool_Prefix(Enemy __instance)
        {
            if (synchronizationService.HasNetplaySessionStarted() && __instance != null && __instance.target == null
                && GameManager.Instance != null && GameManager.Instance.player != null)
            {
                __instance.target = GameManager.Instance.player.playerMovement.rb;
                Plugin.Log.LogDebug("[enemies] One was after somebody who has left.");
            }
        }

        private static int pooledWhileRegistered;

        /// <summary>
        /// OB-51: every enemy leaves via <c>ReleaseToPool</c> (VA 0x1804AFC50). Client unregisters so a reused object
        /// cannot alias; host stays read-only, as <c>OnEnemyDied</c> must still find the entry.
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(Enemy.ReleaseToPool))]
        public static void ReleaseToPool_Postfix(Enemy __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted() || __instance == null)
            {
                return;
            }

            var isHost = synchronizationService.IsServerMode() ?? false;
            uint? id;
            if (isHost)
            {
                if (__instance.hp <= 0f)
                {
                    return;
                }

                var registered = enemyManagerService.GetEnemyByReference(__instance);
                id = registered.Value != null ? registered.Key : null;
            }
            else
            {
                id = enemyManagerService.RemoveEnemyByInstance(__instance);
                if (__instance.hp <= 0f)
                {
                    return;
                }
            }

            if (!id.HasValue)
            {
                return;
            }

            pooledWhileRegistered++;
            if (pooledWhileRegistered == 1 || pooledWhileRegistered % 25 == 0)
            {
                Plugin.Log.LogInfo(
                    $"[desync] OB-51: enemy {id.Value} ({__instance.enemyData?.enemyName}, hp {__instance.hp:0}) " +
                    $"went back to the pool alive while registered ({pooledWhileRegistered} so far, host {isHost}" +
                    (isHost ? ", still registered)." : ", unregistered here)."));
            }
        }

        /// <summary>
        /// OB-51: only the host despawns; <c>TryDespawn</c> (VA 0x1804B0640) pools without <c>EnemyDied</c>.
        /// <b>UNVERIFIED</b> that this explains every client-only despawn.
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch("TryDespawn")]
        public static bool TryDespawn_Prefix()
            => !synchronizationService.HasNetplaySessionStarted() || (synchronizationService.IsServerMode() ?? false);

        /// <summary>OB-9: SpawnedEnemy carried unscaled max HP. The scaler covers all five callers. Host only.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(Enemy.SetSwarmMultiplierHp))]
        public static void SetSwarmMultiplierHp_Postfix(Enemy __instance)
        {
            if (__instance == null)
            {
                return;
            }

            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            var isServer = synchronizationService.IsServerMode() ?? false;
            if (!isServer)
            {
                return;
            }

            synchronizationService.OnEnemyHpRescaled(__instance);
        }
    }
}
