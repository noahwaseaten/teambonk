using Assets.Scripts.Inventory__Items__Pickups.Weapons.Projectiles;
using TeamBonk.Common.Models;
using TeamBonk.Configuration;
using TeamBonk.Extensions;
using TeamBonk.Helpers;
using TeamBonk.Patches.Projectiles;
using TeamBonk.Scripts.Snapshot;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TeamBonk.Services
{
    public interface IProjectileManagerService
    {
        public List<Projectile> GetAllProjectilesDeltaAndUpdate();
        public void HideFarAway();
        /// <summary>In the air right now, whoever's they are.</summary>
        public int Count { get; }
        public uint AddSpawnedProjectile(ProjectileBase projectile, uint ownerId);
        public KeyValuePair<uint, ProjectileBase> GetProjectileByReference(ProjectileBase projectile);
        public ProjectileBase RemoveProjectileById(uint id);
        public void ResetForNextLevel();
        public void RegisterProjectileForInterpolation(uint id, GameObject projectile, uint ownerId);
        public void UnregisterProjectileFromInterpolation(uint id);
        public GameObject GetReceivedProjectile(uint id);
        public void UpdateProjectileSnapshots(List<ProjectileSnapshot> projectileSnapshots);
        public void RemoveProjectilesByOwnerId(uint connectionId);
    }

    internal class ProjectileManagerService(IPlayerManagerService playerManagerService) : IProjectileManagerService
    {
        private sealed class Tracked
        {
            public ProjectileBase Projectile;
            public uint OwnerId;
            /// <summary>What moves of it, looked up once: that was most of the cost of a projectile here.</summary>
            public Transform Moving;
            public Projectile LastSent;
        }

        /// <summary>What this peer spawned; received ones live in the interpolator. Main thread only.</summary>
        private readonly Dictionary<uint, Tracked> spawned = [];
        /// <summary>By address: with hundreds in the air, looking through all of them for each one that ends adds up.</summary>
        private readonly Dictionary<System.IntPtr, uint> idByAddress = [];
        private readonly List<uint> dead = [];
        private readonly List<ProjectileBase> ended = [];
        private long streamTick;
        private uint currentProjectileId = 0;
        private uint farAwayTurn;
        private ProjectileInterpolator projectileInterpolator;

        private const float POSITION_THRESHOLD = 0.05f;

        public List<Projectile> GetAllProjectilesDeltaAndUpdate()
        {
            streamTick++;
            dead.Clear();
            var deltas = new List<Projectile>();

            // A volley of any size costs about the same: past this many, each of them takes its turn.
            var turns = System.Math.Min(1 + (spawned.Count / Tunables.PROJECTILES_PER_TICK), Tunables.PROJECTILE_MAX_TURNS);
            foreach (var (id, tracked) in spawned)
            {
                // What a player leaves behind is destroyed with them; reading it would throw every tick for the rest of the run.
                if (tracked.Projectile.IsGone())
                {
                    dead.Add(id);
                    continue;
                }

                if ((streamTick + id) % turns != 0)
                {
                    continue;
                }

                if (tracked.Moving.IsGone())
                {
                    tracked.Moving = tracked.Projectile.MovingPart();
                }

                var current = tracked.Moving.ToModel(id);
                if (tracked.LastSent == null || HasDelta(tracked.LastSent, current))
                {
                    tracked.LastSent = current;
                    deltas.Add(current);
                }
            }

            foreach (var id in dead)
            {
                Forget(id);
            }

            return deltas;
        }

        private static bool HasDelta(Projectile previous, Projectile current)
        {
            float sqrPositionDelta = PlainMaths.SqrDistance(
                Quantizer.Dequantize(previous.Position),
                Quantizer.Dequantize(current.Position)
            );

            return sqrPositionDelta > POSITION_THRESHOLD * POSITION_THRESHOLD;
        }

        private ProjectileBase Forget(uint id)
        {
            if (!spawned.Remove(id, out var tracked))
            {
                return null;
            }

            // Pooled: the same object may be in the air again under a newer id.
            var address = tracked.Projectile.NativePointer();
            if (idByAddress.TryGetValue(address, out var newest) && newest == id)
            {
                idByAddress.Remove(address);
            }

            return tracked.Projectile;
        }

        public uint AddSpawnedProjectile(ProjectileBase projectile, uint ownerId)
        {
            currentProjectileId++;
            spawned[currentProjectileId] = new Tracked { Projectile = projectile, OwnerId = ownerId };
            idByAddress[projectile.NativePointer()] = currentProjectileId;
            return currentProjectileId;
        }

        public KeyValuePair<uint, ProjectileBase> GetProjectileByReference(ProjectileBase projectile) =>
            idByAddress.TryGetValue(projectile.NativePointer(), out var id) && spawned.TryGetValue(id, out var tracked)
                ? new(id, tracked.Projectile)
                : default;

        public ProjectileBase RemoveProjectileById(uint id) => Forget(id);

#if DEBUG
        private float nextCensus;

        /// <summary>Every 10 s: which ones stay behind, and in what state.</summary>
        private void Census()
        {
            if (Time.unscaledTime < nextCensus)
            {
                return;
            }

            nextCensus = Time.unscaledTime + 10f;
            var kinds = spawned.Where(s => !s.Value.Projectile.IsGone()).GroupBy(s => s.Value.Projectile.name).Select(k =>
                $"{k.Key} {k.Count()} (off {k.Count(s => !s.Value.Projectile.gameObject.activeInHierarchy)}, reused {k.Count() - k.Select(s => s.Value.Projectile.NativePointer()).Distinct().Count()}, oldest {currentProjectileId - k.Min(s => s.Key)} ago)");
            Plugin.Log.LogInfo($"[proj-census] {spawned.Count} own: {string.Join("; ", kinds)}; {(projectileInterpolator != null ? projectileInterpolator.Count : 0)} received.");
        }
#endif

        public int Count => spawned.Count + (projectileInterpolator != null ? projectileInterpolator.Count : 0);

        /// <summary>Teammates' attacks far away are not drawn. Asked here, an eighth of them each time, and not from a hook in each
        /// projectile's own update: entering .NET for every one of them in every frame cost more than the question.</summary>
        public void HideFarAway()
        {
#if DEBUG
            Census();
#endif
            var turn = farAwayTurn++ & 7;
            ended.Clear();
            foreach (var (id, tracked) in spawned)
            {
                if ((id & 7) != turn || tracked.Projectile.IsGone())
                {
                    continue;
                }

                if (!tracked.Projectile.gameObject.activeSelf)
                {
                    ended.Add(tracked.Projectile);
                }
                else if (playerManagerService.IsRemoteConnectionId(tracked.OwnerId))
                {
                    ProjectileBasePatches.HideFarAway(tracked.Projectile, tracked.Moving);
                }
            }

            // Arrows go back to their pool without a word: they would hang in the air for everybody else.
            foreach (var projectile in ended)
            {
                try
                {
                    ProjectileBasePatches.Ended(projectile);
                }
                catch (System.Exception ex)
                {
                    Plugin.Log.LogWarning($"[projectiles] One did not end well: {ex.Message}"); // the others still have to
                }
            }

            if (projectileInterpolator != null)
            {
                projectileInterpolator.HideFarAway(turn, playerManagerService);
            }
        }

        public void ResetForNextLevel()
        {
            currentProjectileId = 0;
            spawned.Clear();
            idByAddress.Clear();

            if (projectileInterpolator != null)
            {
                Object.Destroy(projectileInterpolator.gameObject);
                projectileInterpolator = null;
            }
        }

        public void RegisterProjectileForInterpolation(uint id, GameObject projectile, uint ownerId)
        {
            EnsureInterpolatorExists();
            projectileInterpolator.RegisterProjectile(id, projectile, ownerId);
        }

        public void UnregisterProjectileFromInterpolation(uint id)
        {
            EnsureInterpolatorExists();
            projectileInterpolator.UnregisterProjectile(id);
        }

        public GameObject GetReceivedProjectile(uint id)
            => projectileInterpolator != null ? projectileInterpolator.GetProjectile(id) : null;

        public void UpdateProjectileSnapshots(List<ProjectileSnapshot> projectileSnapshots)
        {
            EnsureInterpolatorExists();

            if (projectileSnapshots != null && projectileSnapshots.Count > 0)
            {
                projectileInterpolator.UpdateProjectiles(projectileSnapshots);
            }
        }

        /// <summary>FIX P2-5.</summary>
        public void RemoveProjectilesByOwnerId(uint connectionId)
        {
            var projectilesToRemove = spawned
                .Where(kv => kv.Value.OwnerId == connectionId)
                .Select(kv => kv.Key)
                .ToList();

            foreach (var projectileId in projectilesToRemove)
            {
                var removedProjectile = RemoveProjectileById(projectileId);
                if (removedProjectile == null)
                {
                    continue;
                }

                // P1-7: guard per item.
                try
                {
                    GameObject.DestroyImmediate(removedProjectile.gameObject);
                }
                catch (System.Exception ex)
                {
                    Plugin.Log.LogWarning($"Could not destroy projectile {projectileId} of departed player {connectionId}: {ex.Message}");
                }
            }

            // Received projectiles use the sender's id space.
            if (projectileInterpolator != null)
            {
                try
                {
                    projectileInterpolator.UnregisterProjectilesByOwner(connectionId);
                }
                catch (System.Exception ex)
                {
                    Plugin.Log.LogWarning($"Could not unregister interpolated projectiles of departed player {connectionId}: {ex.Message}");
                }
            }
        }

        private void EnsureInterpolatorExists()
        {
            if (projectileInterpolator == null)
            {
                var interpolatorGameObject = new GameObject("ProjectileInterpolator");
                projectileInterpolator = interpolatorGameObject.AddComponent<ProjectileInterpolator>();
                Object.DontDestroyOnLoad(interpolatorGameObject);
            }
        }
    }
}
