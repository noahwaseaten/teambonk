using Assets.Scripts.Inventory__Items__Pickups.Weapons.Projectiles;
using System.Collections.Generic;
using TeamBonk.Helpers;
using UnityEngine;

namespace TeamBonk.Scripts.Snapshot
{
    public class ProjectileInterpolator : MonoBehaviour
    {
        private readonly Dictionary<uint, GameObject> activeProjectiles = new Dictionary<uint, GameObject>();
        /// <summary>What moves of it, found once rather than every frame.</summary>
        private readonly Dictionary<uint, Transform> movingParts = new Dictionary<uint, Transform>();
        private readonly Dictionary<uint, List<ProjectileSnapshot>> snapshotsBuffers = new Dictionary<uint, List<ProjectileSnapshot>>();
        private readonly Dictionary<uint, ProjectileBase> bases = new Dictionary<uint, ProjectileBase>();
        // FIX P2-5: so a departed peer's projectiles can be dropped. Sender id space.
        private readonly Dictionary<uint, uint> projectileOwners = new Dictionary<uint, uint>();

        /// <summary>id -> earliest destroy time. See <see cref="UnregisterProjectile"/>.</summary>
        private readonly Dictionary<uint, double> pendingRemoval = new Dictionary<uint, double>();

        /// <summary>Their end overtook their beginning, which happens when a packet is lost. They used to hang in the air for the rest of the stage.</summary>
        private readonly Dictionary<uint, double> endedBeforeSpawn = new Dictionary<uint, double>();
        private const double OvertakenSeconds = 2; // ids are used again, and the next one has done nothing wrong

        private readonly List<uint> expiredScratch = new List<uint>();

        private static bool loggedFirstExplosion;

        // Seconds, despite the name.
        protected float interpolationDelayMs = 0.1f;
        protected int maxBufferSize = 30;

        protected void Update()
        {
            double renderTime = Time.timeAsDouble - interpolationDelayMs;

            foreach (var (projectileId, buffer) in snapshotsBuffers)
            {
                if (!HasEnoughSnapshots(buffer))
                    continue;

                PerformInterpolation(projectileId, buffer, renderTime);
                CleanupOldSnapshots(buffer, renderTime);
            }

            if (pendingRemoval.Count > 0)
            {
                SweepPendingRemovals();
            }
        }

        private void SweepPendingRemovals()
        {
            var now = Time.timeAsDouble;

            expiredScratch.Clear();

            foreach (var kv in pendingRemoval)
            {
                if (kv.Value <= now)
                {
                    expiredScratch.Add(kv.Key);
                }
            }

            foreach (var id in expiredScratch)
            {
                PlayEndExplosion(id);
                RemoveProjectileNow(id);
            }
        }

        /// <summary>Clients skip <c>Rocket.ProjectileDone</c>, where the explosion is drawn (decompiled 0x1804F3FA0:
        /// <c>PoolManager.explosionPool</c> at 0x1D8). <b>UNVERIFIED</b> that the prefab carries nothing beyond its visual.</summary>
        private void PlayEndExplosion(uint id)
        {
            if (!activeProjectiles.TryGetValue(id, out var projectile) || projectile == null)
            {
                return;
            }

            var fired = projectile.GetComponent<ProjectileRocket>();
            var rocket = fired == null ? null : fired.rocket;
            var pools = Assets.Scripts.Objects.Pooling.PoolManager.Instance;
            var pool = pools == null ? null : pools.explosionPool;
            if (rocket == null || pool == null || !rocket.gameObject.activeSelf)
            {
                return;
            }

            var explosion = pool.Get();
            if (explosion == null)
            {
                return;
            }

            var rocketTransform = rocket.transform;
            explosion.transform.position = rocketTransform.position + rocketTransform.forward;
            explosion.SetActive(true);
            Helpers.ExplosionDiagnostics.DrewRocket();

            if (!loggedFirstExplosion)
            {
                loggedFirstExplosion = true;
                Plugin.Log.LogInfo("[rocket] Drew the first explosion for a received rocket.");
            }
        }

        public void UpdateProjectiles(List<ProjectileSnapshot> projectileSnapshots)
        {
            if (projectileSnapshots == null || projectileSnapshots.Count == 0)
                return;

            foreach (var snapshot in projectileSnapshots)
            {
                AddSnapshot(snapshot);
            }
        }

        private void AddSnapshot(ProjectileSnapshot snapshot)
        {
            // One that is not here yet, or not any more: what is kept for it would never be cleared away.
            if (!snapshotsBuffers.TryGetValue(snapshot.Id, out var buffer))
            {
                return;
            }

            // Unreliable stream: drop out-of-order snapshots; the buffer must stay sorted.
            if (buffer.Count > 0 && snapshot.Timestamp <= buffer[buffer.Count - 1].Timestamp)
            {
                return;
            }

            buffer.Add(snapshot);

            if (buffer.Count > maxBufferSize)
            {
                buffer.RemoveAt(0);
            }
        }

        private bool HasEnoughSnapshots(List<ProjectileSnapshot> buffer)
        {
            return buffer.Count >= 2;
        }

        private void PerformInterpolation(uint projectileId, List<ProjectileSnapshot> buffer, double renderTime)
        {
            if (!FindSnapshotPair(buffer, renderTime, out ProjectileSnapshot older, out ProjectileSnapshot newer)) return;

            float t = CalculateInterpolationFactor(renderTime, older.Timestamp, newer.Timestamp);
            t = System.Math.Clamp(t, 0f, 1f);

            InterpolateSnapshot(projectileId, older, newer, t);
        }

        private bool FindSnapshotPair(List<ProjectileSnapshot> buffer, double renderTime, out ProjectileSnapshot older, out ProjectileSnapshot newer)
        {
            older = null;
            newer = null;

            for (int i = 0; i < buffer.Count - 1; i++)
            {
                if (buffer[i].Timestamp <= renderTime &&
                    buffer[i + 1].Timestamp >= renderTime)
                {
                    older = buffer[i];
                    newer = buffer[i + 1];
                    return true;
                }
            }

            return false;
        }

        private float CalculateInterpolationFactor(double renderTime, double olderTime, double newerTime)
        {
            return (float)((renderTime - olderTime) / (newerTime - olderTime));
        }

        private void InterpolateSnapshot(uint projectileId, ProjectileSnapshot older, ProjectileSnapshot newer, float t)
        {
            if (!movingParts.TryGetValue(projectileId, out var transform))
            {
                var projectile = activeProjectiles[projectileId];
                movingParts[projectileId] = transform = projectile != null ? GetProjectileTransform(projectile) : null;
            }

            if (transform == null)
                return;

            var position = Helpers.PlainMaths.Lerp(older.Position, newer.Position, t);

            // LookRotation(zero) logs a warning per call and snaps to identity; keep the rotation.
            if (older.Rotation == Vector3.zero || newer.Rotation == Vector3.zero)
            {
                transform.position = position;
                return;
            }

            var olderRot = Quaternion.LookRotation(older.Rotation, Vector3.up);
            var newerRot = Quaternion.LookRotation(newer.Rotation, Vector3.up);
            transform.SetPositionAndRotation(position, Helpers.PlainMaths.Turn(olderRot, newerRot, t));
        }

        private void CleanupOldSnapshots(List<ProjectileSnapshot> buffer, double renderTime)
        {
            int removeCount = 0;
            while (removeCount < buffer.Count - 2 &&
                   buffer[removeCount].Timestamp < renderTime - interpolationDelayMs)
            {
                removeCount++;
            }

            if (removeCount > 0)
            {
                buffer.RemoveRange(0, removeCount);
            }
        }

        public void RegisterProjectile(uint id, GameObject projectile, uint ownerId)
        {
            // Ids are used again. Without this the one from before hangs in the air, and the new one starts out on its path.
            if (activeProjectiles.TryGetValue(id, out var before) && !before.IsGone() && before.GetInstanceID() != projectile.GetInstanceID())
            {
                RemoveProjectileNow(id);
            }

            activeProjectiles[id] = projectile;
            movingParts.Remove(id);
            bases.Remove(id);
            projectileOwners[id] = ownerId;

            // Ids are recycled; cancel a pending removal of the old one.
            pendingRemoval.Remove(id);
            if (endedBeforeSpawn.Remove(id, out var endedAt) && Time.timeAsDouble - endedAt < OvertakenSeconds)
            {
                pendingRemoval[id] = Time.timeAsDouble + interpolationDelayMs;
            }

            if (!snapshotsBuffers.ContainsKey(id))
            {
                snapshotsBuffers[id] = new List<ProjectileSnapshot>();
            }
        }

        internal int Count => activeProjectiles.Count;

        /// <summary>See <c>ProjectileManagerService.HideFarAway</c>.</summary>
        [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
        internal void HideFarAway(uint turn, Services.IPlayerManagerService players)
        {
            foreach (var (id, projectile) in activeProjectiles)
            {
                if ((id & 7) == turn && !projectile.IsGone() && projectileOwners.TryGetValue(id, out var owner) && players.IsRemoteConnectionId(owner))
                {
                    if (!bases.TryGetValue(id, out var received))
                    {
                        bases[id] = received = projectile.GetComponent<ProjectileBase>();
                    }

                    if (received != null)
                    {
                        Patches.Projectiles.ProjectileBasePatches.HideFarAway(received, movingParts.GetValueOrDefault(id));
                    }
                }
            }
        }

        public GameObject GetProjectile(uint id)
            => activeProjectiles.TryGetValue(id, out var projectile) ? projectile : null;

        /// <summary>On disconnect: no further snapshots will arrive for that peer.</summary>
        public void UnregisterProjectilesByOwner(uint ownerId)
        {
            List<uint> toRemove = null;

            foreach (var kv in projectileOwners)
            {
                if (kv.Value != ownerId)
                {
                    continue;
                }

                toRemove ??= new List<uint>();
                toRemove.Add(kv.Key);
            }

            if (toRemove == null)
            {
                return;
            }

            foreach (var id in toRemove)
            {
                RemoveProjectileNow(id);
            }
        }

        /// <summary>Not via <c>Rocket.ProjectileDone</c>: it pools the child, so destroying the parent after pools a destroyed object.</summary>
        public void UnregisterProjectile(uint id)
        {
            if (!activeProjectiles.ContainsKey(id))
            {
                if (endedBeforeSpawn.Count > 200)
                {
                    var tooOld = Time.timeAsDouble - OvertakenSeconds;
                    foreach (var old in new List<uint>(endedBeforeSpawn.Keys))
                    {
                        if (endedBeforeSpawn[old] < tooOld)
                        {
                            endedBeforeSpawn.Remove(old);
                        }
                    }
                }

                endedBeforeSpawn[id] = Time.timeAsDouble;
                snapshotsBuffers.Remove(id);
                projectileOwners.Remove(id);
                pendingRemoval.Remove(id);
                return;
            }

            // Deferred by one interpolation delay, or the rendered copy dies short of its target.
            pendingRemoval[id] = Time.timeAsDouble + interpolationDelayMs;
        }

        /// <summary>No deferral: for a departed peer or teardown.</summary>
        public void RemoveProjectileNow(uint id)
        {
            if (activeProjectiles.TryGetValue(id, out var toDel))
            {
                var received = toDel != null ? toDel.GetComponent<ProjectileBase>() : null;
                if (received != null)
                {
                    Patches.Projectiles.ProjectileBasePatches.ForgetReceived(received.GetInstanceID());
                }

                DestroyImmediate(toDel);
                activeProjectiles.Remove(id);
                movingParts.Remove(id);
                bases.Remove(id);
            }

            snapshotsBuffers.Remove(id);
            projectileOwners.Remove(id);
            pendingRemoval.Remove(id);
        }

        [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
        private static Transform PartOr(GameObject part, GameObject whole) => (part != null ? part : whole).transform;

        private Transform GetProjectileTransform(GameObject projectile)
        {
            var projectileCringeSword = projectile.GetComponent<ProjectileCringeSword>();
            if (projectileCringeSword != null)
            {
                return PartOr(projectileCringeSword.movingProjectile, projectile);
            }

            var projectileHeroSword = projectile.GetComponent<ProjectileHeroSword>();
            if (projectileHeroSword != null)
            {
                return PartOr(projectileHeroSword.movingProjectile, projectile);
            }

            var projectileRocket = projectile.GetComponent<ProjectileRocket>();
            if (projectileRocket != null)
            {
                return projectileRocket.rocket != null ? projectileRocket.rocket.transform : projectile.transform;
            }

            return projectile.transform;
        }
    }
}
