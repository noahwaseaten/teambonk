using Assets.Scripts.Actors.Enemies;
using TeamBonk.Helpers;
using System.Collections.Generic;
using UnityEngine;

namespace TeamBonk.Scripts.Snapshot
{
    // Not an abstract base: that did not work under IL2CPP.
    public class EnemyInterpolator : MonoBehaviour
    {
        private Enemy enemy;

        // Each look-up and each write is a call into the engine, and this runs for every enemy in every frame.
        private Transform body;
        private nint enemyAddress;

        /// <summary>0 until there is an enemy. See <see cref="RawEngine"/>.</summary>
        internal nint BodyAddress;

        internal bool HasNoDebuffs => enemyAddress != 0 && RawEngine.HasNoDebuffs(enemyAddress);

        private readonly List<EnemySnapshot> snapshotsBuffer = new List<EnemySnapshot>();

        protected float interpolationDelayMs = 0.1f;
        protected int maxBufferSize = 200;

        /// <summary>Index in the manager's registry for O(1) removal; -1 when unregistered.</summary>
        internal int RegistryIndex { get; set; } = -1;

        /// <summary>PERF: driven by <see cref="EnemyInterpolatorManager"/> instead of a per-enemy Update.</summary>
        internal void Tick(double now)
        {
            if (!HasEnoughSnapshots())
                return;

            double renderTime = now - interpolationDelayMs;
            PerformInterpolation(renderTime);
            CleanupOldSnapshots(renderTime);
        }

        private void OnEnable()
        {
            EnemyInterpolatorManager.Register(this);
        }

        private void OnDisable()
        {
            EnemyInterpolatorManager.Unregister(this);
        }

        private void OnDestroy()
        {
            EnemyInterpolatorManager.Unregister(this);
        }

        public void Initialize(Enemy enemy)
        {
            this.enemy = enemy;
            body = enemy.transform;
            BodyAddress = body.NativePointer();
            enemyAddress = enemy.NativePointer();
            if (enemy.rb != null)
            {
                enemy.rb.interpolation = RigidbodyInterpolation.None; // it is placed in every frame here; the engine smoothed it a second time
            }

            snapshotsBuffer.Clear(); // of the enemy it was before

            // Idempotent backup in case Il2CppInterop does not wire OnEnable.
            EnemyInterpolatorManager.Register(this);
        }

        /// <summary>OB-51 diagnostic. A long silence is a hint, not proof, that the host lost the enemy.</summary>
        public float LastSnapshotAt { get; private set; } = -1f;

        public void AddSnapshot(EnemySnapshot snapshot)
        {
            LastSnapshotAt = Time.unscaledTime;

            // Unreliable stream: drop out-of-order snapshots; a stale one would restore lost HP.
            if (snapshotsBuffer.Count > 0
                && snapshot.Timestamp <= snapshotsBuffer[snapshotsBuffer.Count - 1].Timestamp)
            {
                return;
            }

            snapshotsBuffer.Add(snapshot);

            if (snapshotsBuffer.Count > maxBufferSize)
            {
                snapshotsBuffer.RemoveAt(0);
            }
        }

        protected bool HasEnoughSnapshots()
        {
            return snapshotsBuffer.Count >= 2;
        }

        protected void PerformInterpolation(double renderTime)
        {
            if (!FindSnapshotPair(renderTime, out EnemySnapshot older, out EnemySnapshot newer))
                return;

            RawEngine.SetHp(enemyAddress, enemy, newer.Hp);

            // By the time between them: after a lost packet a charging enemy is further away without having jumped.
            var longest = System.Math.Max(2f, 40f * (float)(newer.Timestamp - older.Timestamp));
            if (PlainMaths.SqrDistance(older.Position, newer.Position) > longest * longest)
            {
                RawEngine.Place(BodyAddress, body, newer.Position, newer.Rotation);
                return;
            }

            float t = CalculateInterpolationFactor(renderTime, older.Timestamp, newer.Timestamp);
            t = System.Math.Clamp(t, 0f, 1f);

            RawEngine.Place(BodyAddress, body, PlainMaths.Lerp(older.Position, newer.Position, t), PlainMaths.Turn(older.Rotation, newer.Rotation, t));
        }

        private bool FindSnapshotPair(double renderTime, out EnemySnapshot older, out EnemySnapshot newer)
        {
            older = null;
            newer = null;

            for (int i = 0; i < snapshotsBuffer.Count - 1; i++)
            {
                if (snapshotsBuffer[i].Timestamp <= renderTime &&
                    snapshotsBuffer[i + 1].Timestamp >= renderTime)
                {
                    older = snapshotsBuffer[i];
                    newer = snapshotsBuffer[i + 1];
                    return true;
                }
            }

            return false;
        }

        private float CalculateInterpolationFactor(double renderTime, double olderTime, double newerTime)
        {
            return (float)((renderTime - olderTime) / (newerTime - olderTime));
        }

        protected void CleanupOldSnapshots(double renderTime)
        {
            int removeCount = 0;
            while (removeCount < snapshotsBuffer.Count - 2 &&
                   snapshotsBuffer[removeCount].Timestamp < renderTime - interpolationDelayMs)
            {
                removeCount++;
            }

            if (removeCount > 0)
            {
                snapshotsBuffer.RemoveRange(0, removeCount);
            }
        }
    }
}
