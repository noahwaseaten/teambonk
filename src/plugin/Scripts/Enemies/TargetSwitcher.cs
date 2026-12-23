using Assets.Scripts.Actors.Enemies;
using TeamBonk.Helpers;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using MonoMod.Utils;
using UnityEngine;

namespace TeamBonk.Scripts.Enemies
{
    public class TargetSwitcher : MonoBehaviour
    {
        private Enemy enemy;
        private float timer = 0f;
        private float delay = 0f;
        private (Transform transform, Rigidbody rigidBody) currentTarget = (null, null);

        private uint currentTargetNetplayId = 0;
        private (float min, float max) switchIntervalRange = (3f, 6f);
        private IPlayerManagerService playerManagerService;
        private ISynchronizationService synchronizationService;
        private DynamicData enemyData;
        // PERF 1C: cached; `enemy.transform` is an interop call. Refreshed wherever `enemy` changes.
        private Transform enemyTransform;

        /// <summary>0 until there is an enemy. See <see cref="RawEngine"/>.</summary>
        internal nint BodyAddress;

        /// <summary>A boss stays with whoever fights it. It used to take the nearest at one moment for the next 8 to 14 seconds, and one jump
        /// away from it was enough to send it up a cliff after a teammate.</summary>
        internal bool IsBoss { get; set; }

        private const float BossStaysWithin = 25f;

        /// <summary>From further away another player has to be this much nearer.</summary>
        private const float BossLeavesAt = 0.5f;

        internal bool CanFallOut { get; set; }

        private const float GroundWithin = 15f; // a golem's middle is 8 above its feet
        private const float DeepestGround = 1000f;
        private Vector3? lastOnGround;

        private void Awake()
        {
            playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
            synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        }

        /// <summary>The nearest player from the start. Enemies used to begin with the host, wherever they appeared, and stayed for up to a minute.</summary>
        public void StartSwitching(Enemy targetEnemy)
        {
            enemy = targetEnemy;
            enemyData = DynamicData.For(enemy);
            enemyTransform = targetEnemy.transform;
            BodyAddress = enemyTransform.NativePointer();
            timer = 0f;
            delay = Random.Range(0.3f, 1f); // it may not stand in its place yet

            // PERF 1A: also registered here in case Il2CppInterop never fires OnEnable (unverified). Idempotent.
            TargetSwitcherManager.Register(this);

            currentTarget = (null, null); // pooled: this may be from its last life
            lastOnGround = null;
            PickACloseTarget();
            Aim();
        }

        private void Aim()
        {
            if (currentTarget.transform != null)
            {
                enemyData.Set("targetId", currentTargetNetplayId);
                enemy.target = currentTarget.rigidBody;
            }
        }

        public void UpdateSwitchIntervalRange(float minSeconds, float maxSeconds)
        {
            switchIntervalRange = (minSeconds, maxSeconds);
        }

        private void PickACloseTarget()
        {
            // FIX P1-4: shared buffer, no allocation. Safe: main thread, nothing below re-enters it.
            var alives = playerManagerService.GetAllPlayersAliveNonAlloc();
            if (alives.Count == 0) return;

            if (enemyTransform == null)
            {
                return;
            }

            // PERF 1C: one native position read; squared distances.
            var enemyPosition = enemyTransform.position;

            var closestSqrDistance = float.MaxValue;
            (Transform transform, Rigidbody rigidBody) closestTarget = (null, null);

            uint closestNetplayId = 0;
            foreach (var player in alives)
            {
                (Transform transform, Rigidbody rigidBody) target;
                if (playerManagerService.IsRemoteConnectionId(player.ConnectionId))
                {
                    // Alive does not imply spawned (e.g. mid-disconnect).
                    var netplayer = playerManagerService.GetNetPlayerByNetplayId(player.ConnectionId);
                    if (netplayer == null || netplayer.Model == null)
                    {
                        continue;
                    }

                    target = (netplayer.Model.transform, netplayer.Rigidbody);
                }
                else
                {
                    target = (GameManager.Instance.player.transform, GameManager.Instance.player.playerMovement.rb);
                }

                var sqrDistance = (enemyPosition - target.transform.position).sqrMagnitude;
                if (IsBoss && currentTarget.transform != null && player.ConnectionId == currentTargetNetplayId)
                {
                    sqrDistance = sqrDistance <= BossStaysWithin * BossStaysWithin ? 0f : sqrDistance * BossLeavesAt * BossLeavesAt;
                }

                if (sqrDistance < closestSqrDistance)
                {
                    closestSqrDistance = sqrDistance;
                    closestTarget = target;
                    closestNetplayId = player.ConnectionId;
                }
            }

            if (closestTarget.transform == null)
            {
                return; // nobody resolvable; leave whatever target was already set
            }

            if (IsBoss && currentTarget.transform != null && closestNetplayId != currentTargetNetplayId)
            {
                Plugin.Log.LogInfo($"[boss] {enemy.enemyData?.enemyName} leaves {currentTargetNetplayId} for {closestNetplayId}, {Mathf.Sqrt(closestSqrDistance):F0} m away, at {enemyPosition}.");
            }

            currentTarget = closestTarget;
            currentTargetNetplayId = closestNetplayId;
        }

        /// <summary>Index in <see cref="TargetSwitcherManager"/>'s registry (for O(1) removal), or -1.</summary>
        internal int RegistryIndex { get; set; } = -1;

        internal uint CurrentTargetNetplayId => currentTargetNetplayId;

        /// <summary><b>UNVERIFIED:</b> that the game tolerates a null <c>Enemy.target</c>.</summary>
        internal bool RetargetAwayFromDepartedPlayer()
        {
            if (enemy == null)
            {
                return false;
            }

            var departedId = currentTargetNetplayId;

            PickACloseTarget();

            if (currentTarget.transform == null || currentTargetNetplayId == departedId)
            {
                currentTarget = (null, null);
                enemy.target = null;
                return false;
            }

            Aim();
            return true;
        }

        /// <summary>PERF 1A: a deactivated pooled enemy stops ticking, as with a real <c>Update</c>.</summary>
        private void OnEnable()
        {
            TargetSwitcherManager.Register(this);
        }

        private void OnDisable()
        {
            TargetSwitcherManager.Unregister(this);
        }

        /// <summary>OnDestroy is known to fire on injected types here; the manager also drops Unity-null entries.</summary>
        private void OnDestroy()
        {
            TargetSwitcherManager.Unregister(this);
        }

        /// <summary>Driven by <see cref="TargetSwitcherManager"/> instead of a per-enemy <c>Update</c>.</summary>
        internal void Tick(float deltaTime)
        {
            timer += deltaTime;
            if (timer >= delay)
            {
                if (enemy == null) return;
                if (!synchronizationService.HasNetplaySessionStarted()) return;

                PickACloseTarget();
                Aim();
                ReturnToGround();
                ResetTimer();
            }
        }

        /// <summary>Under the map there is nothing below any more: back to where it last stood, instead of a long fall and a return behind somebody.</summary>
        private void ReturnToGround()
        {
            if (!CanFallOut || enemyTransform == null || enemy.IsDead() || enemy.IsTeleporting())
            {
                return;
            }

            var at = enemyTransform.position;
            int ground = GameManager.Instance.whatIsGround;
            if (Physics.Raycast(at, Vector3.down, GroundWithin, ground))
            {
                lastOnGround = at;
            }
            else if (lastOnGround is { } back && !Physics.Raycast(at, Vector3.down, DeepestGround, ground))
            {
                enemyTransform.position = back + Vector3.up;
                if (enemy.rb != null)
                {
                    enemy.rb.velocity = Vector3.zero; // as fast as it was falling, it would go through the ground again
                }

                Plugin.Log.LogInfo($"[boss] {enemy.enemyData?.enemyName} fell through the map at {at}; back to {back}.");
            }
        }

        private void ResetTimer()
        {
            timer = 0f;
            delay = Random.Range(switchIntervalRange.min, switchIntervalRange.max);
        }
    }
}
