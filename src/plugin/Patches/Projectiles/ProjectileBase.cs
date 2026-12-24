using Assets.Scripts.Inventory__Items__Pickups.Weapons.Projectiles;
using Assets.Scripts.Objects.Particles___Effects.ParticleOpacity;
using HarmonyLib;
using TeamBonk.Helpers;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches.Projectiles
{
    [HarmonyPatch(typeof(ProjectileBase))]
    internal class ProjectileBasePatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly IProjectileManagerService projectileManagerService = Plugin.Services.GetService<IProjectileManagerService>();
        private static readonly ITrackerService trackerService = Plugin.Services.GetService<ITrackerService>();

        // PERF: keyed by instance id so a destroyed projectile cannot keep an Il2Cpp wrapper alive.
        private static readonly System.Collections.Generic.Dictionary<int, ParticleOpacity> opacityComponents = new();
        private static readonly System.Collections.Generic.Dictionary<int, bool> hiddenState = new();
        private static readonly System.Collections.Generic.HashSet<int> leftHidden = [];

        /// <summary>
        /// By instance id: the <c>DynamicData</c> "netplayId" tag sits on a component wrapper nothing holds,
        /// so it is lost when the wrapper is collected (OB-25). Main thread only.
        /// </summary>
        private static readonly System.Collections.Generic.HashSet<int> receivedProjectiles = [];

        internal static void MarkReceived(ProjectileBase projectile)
        {
            if (projectile != null)
            {
                receivedProjectiles.Add(projectile.GetInstanceID());
            }
        }

        internal static void ForgetReceived(int instanceId)
        {
            receivedProjectiles.Remove(instanceId);
            ForgetProjectile(instanceId);
        }

        internal static void ResetReceived() => receivedProjectiles.Clear();

        internal static bool IsReceived(ProjectileBase projectile)
            => projectile != null && receivedProjectiles.Contains(projectile.GetInstanceID());

        /// <summary>Prefix-false on clients (host simulates hits). Host sets the tracker owner for credit.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(ProjectileBase.HitEnemy))]
        public static bool HitEnemy_Prefix(ProjectileBase __instance, out bool __state)
        {
            __state = false;

            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            var isServer = synchronizationService.IsServerMode() ?? false;

            if (isServer)
            {
                // OB-41: inventory store, not avatars, which are cleared at the portal mid-flight.
                var weapon = __instance.weaponBase;
                var ownerId = playerManagerService.GetWeaponOwnerId(weapon);

                // OB-14: a null lookup credits the host; the pairing counters cannot see that.
                TrackerAttributionDiagnostics.RecordWeaponOwnerLookup(ownerId.HasValue);

                if (ownerId.HasValue)
                {
                    trackerService.SetCurrentPlayerId(ownerId.Value);
                    __state = true;
                }
                else
                {
                    if (playerManagerService.WasOwnWeapon(weapon))
                    {
                        TrackerAttributionDiagnostics.RecordOwnWeaponHit();
                    }
                    else if (TrackerAttributionDiagnostics.TakeUnknownSample())
                    {
                        TrackerAttributionDiagnostics.LogUnknownWeaponHit(
                            __instance.gameObject?.name ?? "projectile", weapon == null, weapon?.weaponData?.eWeapon.ToString());
                    }
                }
            }

            return isServer;
        }


        /// <summary>P1-5: finalizer, so a throw in HitEnemy cannot strand the owner.</summary>
        [HarmonyFinalizer]
        [HarmonyPatch(nameof(ProjectileBase.HitEnemy))]
        public static void HitEnemy_Finalizer(bool __state)
        {
            if (!__state)
            {
                return;
            }

            trackerService.UnsetCurrentPlayerId();
        }


        /// <summary>Clients skip destroying synced projectiles; the host decides.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(ProjectileBase.ProjectileDone))]
        public static bool ProjectileDone_Postfix(ProjectileBase __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            var isServer = synchronizationService.IsServerMode() ?? false;
            if (!isServer && IsReceived(__instance))
            {
                return false;
            }

            Ended(__instance);

            return true;
        }

        internal static void Ended(ProjectileBase projectile)
        {
            synchronizationService.OnProjectileDone(projectile);
            ForgetProjectile(projectile.GetInstanceID());
        }

        internal static void HideFarAway(ProjectileBase projectile, UnityEngine.Transform moving) =>
            UpdateProjectileOpacity(projectile, Plugin.GetDistanceToPlayer((moving.IsGone() ? projectile.transform : moving).position) == DistanceToPlayer.Far);

        /// <summary>PERF: caches the component and refreshes only when the hide state changes.</summary>
        private static void UpdateProjectileOpacity(ProjectileBase projectile, bool hide)
        {
            var instanceId = projectile.GetInstanceID();

            // The game shows a new one itself, unless it went back to its pool while it was hidden.
            var wasHidden = hiddenState.TryGetValue(instanceId, out var state) ? state : leftHidden.Remove(instanceId);
            if (wasHidden == hide)
            {
                hiddenState[instanceId] = hide;
                return;
            }

            if (!opacityComponents.TryGetValue(instanceId, out var particleOpacity))
            {
                particleOpacity = projectile.GetComponentInChildren<ParticleOpacity>();
                opacityComponents[instanceId] = particleOpacity;
            }

            if (particleOpacity == null)
            {
                hiddenState[instanceId] = hide;
                return;
            }

            if (hide)
            {
                var current = SaveManager.Instance.config.cfVisualsSettings.particle_opacity;
                SaveManager.Instance.config.cfVisualsSettings.particle_opacity = 0f;
                try
                {
                    particleOpacity.Refresh(true);
                }
                finally
                {
                    SaveManager.Instance.config.cfVisualsSettings.particle_opacity = current; // it is the player's own setting
                }
            }
            else
            {
                particleOpacity.Refresh(true);
            }

            hiddenState[instanceId] = hide;
        }

        internal static void ForgetProjectile(int instanceId)
        {
            opacityComponents.Remove(instanceId);
            if (hiddenState.Remove(instanceId, out var wasHidden) && wasHidden)
            {
                leftHidden.Add(instanceId);
            }
        }

        internal static void ClearOpacityCache()
        {
            opacityComponents.Clear();
            hiddenState.Clear();
            leftHidden.Clear();
        }
    }
}
