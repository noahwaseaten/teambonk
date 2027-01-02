using Actors.Enemies;
using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Game.Spawning;
using Assets.Scripts.Managers;
using BepInEx.Logging;
using TeamBonk.Common.Models;
using TeamBonk.Configuration;
using TeamBonk.Extensions;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Enemies;
using MonoMod.Utils;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;

namespace TeamBonk.Services
{
    public interface IEnemyManagerService
    {
        public IEnumerable<(uint, uint)> ReTargetEnemies(uint oldTargetId, IEnumerable<uint> currentPlayersExcludingOldOneId);
        public IEnumerable<EnemyModel> GetAllEnemiesDeltaAndUpdate();
        public uint AddSpawnedEnemy(Enemy enemy);

        /// <summary>Desync detector. Entries in the registry, keyed by host id on every peer.</summary>
        int TrackedEnemyCount { get; }
        public void SetSpawnedEnemy(uint enemyId, Enemy enemy);
        public Enemy GetEnemyById(uint id);

        /// <summary>Every registered enemy, for diagnostics. A live view: do not hold it across frames.</summary>
        public IEnumerable<KeyValuePair<uint, Enemy>> GetAllRegisteredEnemies();
        public KeyValuePair<uint, Enemy> GetEnemyByReference(Enemy enemy);
        public void RemoveEnemyById(uint id);

        /// <summary>OB-51. Unregisters whatever id this pooled object held; returns it, or null.</summary>
        public uint? RemoveEnemyByInstance(Enemy enemy);
        public void ResetForNextLevel();
        public void ApplyRetargetedEnemies(IEnumerable<(uint, uint)> enemy_NewTargetids, IEnumerable<(uint, Rigidbody)> playerId_rigidbody);
        public void InitializeSwitcher(TargetSwitcher switcher, EEnemyFlag enemyFlag);


        /// <summary>OB-11. Host only.</summary>
        public Vector3 RecentreBossSpawnOnRandomPlayer(Vector3 pos);

        /// <summary>Host only. In front of the player it is after and on their level of the map; without such a place, the given one.</summary>
        public Vector3? PlaceBossInSight(uint playerId);
    }
    internal class EnemyManagerService : IEnemyManagerService
    {
        private readonly IPlayerManagerService playerManagerService;
        private readonly ManualLogSource logger;

        public EnemyManagerService(IPlayerManagerService playerManagerService, ManualLogSource logger)
        {
            this.playerManagerService = playerManagerService;
            this.logger = logger;
        }

        private readonly ConcurrentDictionary<uint, Enemy> spawnedEnemies = [];

        /// <summary>OB-51: so a reused pooled object cannot be registered under several ids at once.</summary>
        private readonly Dictionary<int, uint> idByInstance = [];
        private readonly Dictionary<uint, int> instanceById = [];
        private readonly object instanceLock = new();
        private int droppedAliases;

        private void IndexRegistration(uint id, Enemy enemy)
        {
            var instanceId = enemy.GetInstanceID();
            lock (instanceLock)
            {
                if (idByInstance.TryGetValue(instanceId, out var oldId) && oldId != id)
                {
                    instanceById.Remove(oldId);
                    if (spawnedEnemies.TryRemove(oldId, out _))
                    {
                        droppedAliases++;
                        if (droppedAliases == 1 || droppedAliases % 25 == 0)
                        {
                            logger.LogInfo($"[desync] OB-51: enemy object reused for {id} while {oldId} still pointed at it; dropped {oldId} ({droppedAliases} so far).");
                        }
                    }
                }

                idByInstance[instanceId] = id;
                instanceById[id] = instanceId;
            }
        }

        private void UnindexId(uint id)
        {
            lock (instanceLock)
            {
                if (instanceById.Remove(id, out var instanceId)
                    && idByInstance.TryGetValue(instanceId, out var current) && current == id)
                {
                    idByInstance.Remove(instanceId);
                }
            }
        }

        /// <summary>OB-51. Client: the game pooled this object, so whatever id it held is gone here.</summary>
        public uint? RemoveEnemyByInstance(Enemy enemy)
        {
            uint id;
            lock (instanceLock)
            {
                if (!idByInstance.Remove(enemy.GetInstanceID(), out id))
                {
                    return null;
                }

                instanceById.Remove(id);
            }

            return spawnedEnemies.TryRemove(id, out _) ? id : null;
        }

        public int TrackedEnemyCount => spawnedEnemies.Count;
        // FIX P0-3: int for Interlocked.Increment; first id is 1, 0 is the failure sentinel.
        private int currentEnemyId = 0;

        #region Budgeted priority enemy stream

        /// <remarks>Unreliable, so staleness is bounded instead: spare budget refreshes old enemies, fixing a lost final state within ~1 s.</remarks>
        private const int ENEMY_MODEL_WIRE_BYTES = Tunables.ENEMY_MODEL_WIRE_BYTES;

        private const int MAX_ENEMY_TICK_BYTES = Tunables.MAX_ENEMY_TICK_BYTES;

        private const int MAX_ENEMIES_PER_TICK = Tunables.MAX_ENEMIES_PER_TICK;

        /// <summary>Minimum staleness for a refresh, and the ticks a full refresh pass spreads over.</summary>
        private const int ENEMY_REFRESH_PERIOD_TICKS = Tunables.ENEMY_REFRESH_PERIOD_TICKS;

        /// <summary>Last state put on the wire.</summary>
        private Dictionary<uint, EnemyModel> lastSentEnemies = [];
        private Dictionary<uint, long> lastSentTick = [];
        private readonly Dictionary<uint, (Transform Transform, nint TransformAddress, nint Address)> bodies = [];
        private long enemyStreamTick;

        // Reused per tick (40 Hz hot path). `selected` is copied by SendEnemiesUpdate before the next tick.
        private readonly List<(long SentAt, uint Id, Enemy Enemy)> byStaleness = [];
        private readonly List<EnemyModel> unchanged = [];
        private readonly List<EnemyModel> selected = [];
        private readonly List<uint> despawned = [];

        private static readonly System.Comparison<(long SentAt, uint, Enemy)> StalestFirst = (a, b) => a.SentAt.CompareTo(b.SentAt);

        #endregion

        public IEnumerable<(uint, uint)> ReTargetEnemies(uint oldTargetId, IEnumerable<uint> currentPlayersAliveExcludingOldOneId)
        {
            var retargetedEnemies = new List<(uint, uint)>();

            // FIX P1-6: an empty set must not throw and skip SpawnReviver.
            var candidates = currentPlayersAliveExcludingOldOneId as IList<uint>
                             ?? currentPlayersAliveExcludingOldOneId?.ToList();

            if (candidates == null || candidates.Count == 0)
            {
                return retargetedEnemies;
            }

            foreach (var (enemyId, enemy) in spawnedEnemies)
            {
                if (enemy.IsGone())
                {
                    continue;
                }

                var data = DynamicData.For(enemy);
                if (data.Get<uint?>("targetId") != oldTargetId)
                {
                    continue;
                }

                var randomNewTargetId = candidates[Random.Range(0, candidates.Count)];
                data.Set("targetId", randomNewTargetId);
                retargetedEnemies.Add((enemyId, randomNewTargetId));
            }

            return retargetedEnemies;
        }

        public void ApplyRetargetedEnemies(IEnumerable<(uint, uint)> enemy_NewTargetids, IEnumerable<(uint, Rigidbody)> playerId_rigidbody)
        {
            // PERF 04 item 4: index players once instead of O(enemies x players).
            var rigidbodyByPlayerId = new Dictionary<uint, Rigidbody>();
            foreach (var (playerId, rigidbody) in playerId_rigidbody)
            {
                rigidbodyByPlayerId[playerId] = rigidbody;
            }

            foreach (var (enemyId, newTargetId) in enemy_NewTargetids)
            {
                var enemy = GetEnemyById(enemyId);
                if (enemy != null)
                {
                    rigidbodyByPlayerId.TryGetValue(newTargetId, out var playerRigidbody);
                    if (playerRigidbody != null)
                    {
                        DynamicData.For(enemy).Set("targetId", newTargetId);
                        enemy.target = playerRigidbody;
                    }
                }
            }
        }

        /// <summary>Call once per host tick.</summary>
        public IEnumerable<EnemyModel> GetAllEnemiesDeltaAndUpdate()
        {
            enemyStreamTick++;
            PruneDespawned();

            byStaleness.Clear();
            foreach (var (id, enemy) in spawnedEnemies)
            {
                // Never-sent enemies are maximally stale so they cannot be starved.
                byStaleness.Add((lastSentTick.TryGetValue(id, out var sentAt) ? sentAt : long.MinValue, id, enemy));
            }

            byStaleness.Sort(StalestFirst);
            selected.Clear();
            unchanged.Clear();
            FindViewers();

            // Reading an enemy is the expensive part, so it stops once the tick is full; the rest comes first next time.
            foreach (var (sentAt, id, enemy) in byStaleness)
            {
                if (selected.Count >= MAX_ENEMIES_PER_TICK)
                {
                    break;
                }

                var isKnown = lastSentEnemies.TryGetValue(id, out var previous);
                if (isKnown && (enemyStreamTick + id) % Tunables.ENEMY_FAR_PERIOD_TICKS != 0 && IsFarFromGuests(previous))
                {
                    continue;
                }

                if (!bodies.TryGetValue(id, out var body) && !enemy.IsGone())
                {
                    var transform = enemy.transform;
                    bodies[id] = body = (transform, transform.NativePointer(), enemy.NativePointer());
                }

                if (RawEngine.IsGone(body.TransformAddress))
                {
                    continue;
                }

                EnemyModel current;
                try
                {
                    current = enemy.ToModel(id, body.Transform, body.Address, body.TransformAddress);
                }
                catch (System.Exception ex)
                {
                    bodies.Remove(id);
                    if (unreadable.Add(id))
                    {
                        logger.LogWarning($"[enemies] {id} cannot be read; the others go on: {ex.Message}");
                    }

                    continue;
                }

                if (!isKnown || HasDelta(previous, current))
                {
                    selected.Add(current);
                }
                else if (enemyStreamTick - sentAt >= ENEMY_REFRESH_PERIOD_TICKS)
                {
                    unchanged.Add(current);
                }
            }

            // Refresh sweep, capped to one period's share per tick.
            var refreshQuota = (byStaleness.Count + ENEMY_REFRESH_PERIOD_TICKS - 1) / ENEMY_REFRESH_PERIOD_TICKS;
            for (var i = 0; i < unchanged.Count && i < refreshQuota && selected.Count < MAX_ENEMIES_PER_TICK; i++)
            {
                selected.Add(unchanged[i]);
            }

            foreach (var model in selected)
            {
                lastSentEnemies[model.Id] = model;
                lastSentTick[model.Id] = enemyStreamTick;
            }

            return selected;
        }

        /// <summary>Said once for each.</summary>
        private readonly HashSet<uint> unreadable = [];

        private readonly List<Vector3> viewers = [];

        /// <summary>Where guests are looking at enemies. Whoever is down watches a teammate, which may be anybody.</summary>
        private void FindViewers()
        {
            viewers.Clear();
            var players = playerManagerService.GetAllPlayers();
            var isAnyDown = players.Any(p => p.Hp == 0);
            foreach (var player in players)
            {
                if (isAnyDown || !playerManagerService.IsLocalConnectionId(player.ConnectionId))
                {
                    viewers.Add(Quantizer.Dequantize(player.Position));
                }
            }
        }

        private bool IsFarFromGuests(EnemyModel enemy)
        {
            var place = Quantizer.Dequantize(enemy.Position);
            foreach (var viewer in viewers)
            {
                if (PlainMaths.SqrDistance(viewer, place) < Tunables.ENEMY_FAR_DISTANCE * Tunables.ENEMY_FAR_DISTANCE)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Drops stream bookkeeping for despawned enemies so it does not grow all stage.</summary>
        private void PruneDespawned()
        {
            despawned.Clear();

            foreach (var id in lastSentTick.Keys)
            {
                if (!spawnedEnemies.ContainsKey(id))
                {
                    despawned.Add(id);
                }
            }

            foreach (var id in despawned)
            {
                lastSentTick.Remove(id);
                lastSentEnemies.Remove(id);
                bodies.Remove(id);
            }
        }

        private bool HasDelta(EnemyModel previous, EnemyModel current)
        {
            float sqrPositionDelta = PlainMaths.SqrDistance(
                Quantizer.Dequantize(previous.Position),
                Quantizer.Dequantize(current.Position)
            );

            float yawDelta = System.Math.Abs(
                Quantizer.DequantizeYaw(previous.Yaw)
                - Quantizer.DequantizeYaw(current.Yaw)
            );

            yawDelta = System.Math.Min(yawDelta, 360f - yawDelta); // from 359 to 1 is a small turn

            float hpDelta = System.Math.Abs(previous.Hp - current.Hp);

            return previous.Debuffs != current.Debuffs ||
                   sqrPositionDelta > Tunables.ENEMY_POSITION_THRESHOLD * Tunables.ENEMY_POSITION_THRESHOLD ||
                   yawDelta > Tunables.ENEMY_YAW_THRESHOLD ||
                   hpDelta > Tunables.ENEMY_HP_THRESHOLD;
        }

        public IEnumerable<KeyValuePair<uint, Enemy>> GetAllRegisteredEnemies() => spawnedEnemies;

        public Enemy GetEnemyById(uint id)
        {
            if (spawnedEnemies.TryGetValue(id, out var enemy))
            {
                return enemy;
            }
            return null;
        }


        /// <summary>Host side.</summary>
        public uint AddSpawnedEnemy(Enemy enemy)
        {
            // FIX P0-3: allocate atomically, then use only the local.
            var newId = (uint)Interlocked.Increment(ref currentEnemyId);

            if (!spawnedEnemies.TryAdd(newId, enemy))
            {
                Plugin.Log.LogWarning($"Attempted to add an enemy that already exists. EnemyId: {newId}");
                return 0;
            }

            DynamicData.For(enemy).Set("netplayId", newId);
            IndexRegistration(newId, enemy);

            return newId;
        }

        /// <summary>Client side.</summary>
        public void SetSpawnedEnemy(uint enemyId, Enemy enemy)
        {
            if (spawnedEnemies.TryGetValue(enemyId, out var before) && !before.IsGone())
            {
                Plugin.Log.LogWarning($"Attempted to add an enemy that already exists. EnemyId: {enemyId}");
                return;
            }

            UnindexId(enemyId);
            spawnedEnemies[enemyId] = enemy;
            DynamicData.For(enemy).Set("netplayId", enemyId);
            IndexRegistration(enemyId, enemy);
        }

        public KeyValuePair<uint, Enemy> GetEnemyByReference(Enemy enemy)
        {
            var netplayId = DynamicData.For(enemy).Get<uint?>("netplayId");
            if (netplayId.HasValue && spawnedEnemies.TryGetValue(netplayId.Value, out var stored) && stored == enemy)
            {
                return new KeyValuePair<uint, Enemy>(netplayId.Value, stored);
            }

            uint id;
            lock (instanceLock)
            {
                if (!idByInstance.TryGetValue(enemy.GetInstanceID(), out id))
                {
                    return default;
                }
            }

            return spawnedEnemies.TryGetValue(id, out stored) ? new KeyValuePair<uint, Enemy>(id, stored) : default;
        }

        public void RemoveEnemyById(uint id)
        {
            UnindexId(id);
            spawnedEnemies.TryRemove(id, out _);
        }

        public void ResetForNextLevel()
        {
            //spawnedEnemies.Select(Enemy => Enemy.Value).ToList().ForEach(enemy => GameObject.Destroy(enemy.gameObject));
            spawnedEnemies.Clear();
            lock (instanceLock)
            {
                idByInstance.Clear();
                instanceById.Clear();
            }
            lastSentEnemies = [];
            lastSentTick = [];
            bodies.Clear();
            enemyStreamTick = 0;
        }

        //TODO: the applied values should be stored in GameBalanceService
        /// <summary>A boss stays with its target for longer, so that the others get their time to shoot at it.</summary>
        public void InitializeSwitcher(TargetSwitcher switcher, EEnemyFlag enemyFlag)
        {
            var isBoss = (enemyFlag & EEnemyFlag.AnyBoss) != 0;
            switcher.IsBoss = isBoss;
            switcher.CanFallOut = (enemyFlag & EEnemyFlag.SummonerMiniboss) != 0;
            switcher.UpdateSwitchIntervalRange(isBoss ? 1f : 3f, isBoss ? 2f : 6f);
        }

        #region OB-11 — miniboss spawns are host-centred

        private readonly List<(uint ConnectionId, Vector3 Anchor)> bossSpawnCandidates = [];

        /// <summary>OB-11: round-robin, not random, so the fix is testable by eye. Never reset.</summary>
        private int bossSpawnRotation = 0;

        /// <summary>
        /// OB-11: <c>GetEnemySpawnPositionBiased</c> (VA <c>0x180482390</c>) only uses the local player. Host only.
        /// <b>UNVERIFIED</b>: calling <c>GetEnemySpawnPositionAroundPoint</c> from this prefix, and the ring radii.
        /// </summary>
        public Vector3 RecentreBossSpawnOnRandomPlayer(Vector3 pos)
        {
            var gameManager = GameManager.Instance;
            if (gameManager == null || gameManager.player == null)
            {
                return pos;
            }

            var localPosition = gameManager.player.transform.position;

            bossSpawnCandidates.Clear();

            foreach (var netPlayer in playerManagerService.GetAllSpawnedNetPlayers())
            {
                if (netPlayer == null)
                {
                    continue;
                }

                var model = playerManagerService.GetPlayer(netPlayer.ConnectionId);
                if (model == null || model.Hp == 0)
                {
                    continue;
                }

                // Replicated position, not the avatar transform (it can free-fall before the first snapshot).
                var anchor = model.Position != null
                    ? Quantizer.Dequantize(model.Position)
                    : netPlayer.transform.position;

                if (!IsPlausibleSpawnAnchor(anchor))
                {
                    logger.LogInfo(
                        $"OB-11: skipping peer {netPlayer.ConnectionId} as a spawn anchor; " +
                        $"position {anchor} is not on the map.");
                    continue;
                }

                bossSpawnCandidates.Add((netPlayer.ConnectionId, anchor));
            }

            if (bossSpawnCandidates.Count == 0)
            {
                logger.LogInfo(
                    "OB-11: no eligible peer to re-centre on (none spawned, all dead, or all " +
                    "anchors implausible); keeping the host-centred position.");
                return pos;
            }

            // One slot per peer plus the host's own (index Count = keep the vanilla position).
            var slots = bossSpawnCandidates.Count + 1;
            var pick = (int)((uint)bossSpawnRotation % (uint)slots);
            unchecked
            {
                bossSpawnRotation++;
            }

            if (pick == bossSpawnCandidates.Count)
            {
                logger.LogInfo(
                    $"OB-11: rotation reached the host's own slot ({pick} of {slots}); " +
                    "keeping the host-centred position.");
                return IsOnLevelOf(localPosition, pos) ? pos
                    : TryPlaceAround(localPosition, Tunables.MIN_BOSS_RING_RADIUS, WIDE_BOSS_RING_BAND) is var place && !IsInvalid(place) ? place : pos;
            }

            var (targetId, target) = bossSpawnCandidates[pick];

            // Reuse the game's chosen XZ distance (it scales with run time).
            var dx = pos.x - localPosition.x;
            var dz = pos.z - localPosition.z;
            var radius = Mathf.Sqrt((dx * dx) + (dz * dz));
            // Clamped both ends: pos can equal the host position (fallback), or a coffin's far transform.
            if (radius < Tunables.MIN_BOSS_RING_RADIUS)
            {
                radius = Tunables.MIN_BOSS_RING_RADIUS;
            }
            else if (radius > Tunables.MAX_BOSS_RING_RADIUS)
            {
                radius = Tunables.MAX_BOSS_RING_RADIUS;
            }

            // onlyGround false: the game's spawner uses whatIsGroundAndObjects (0x34); true failed every placement.
            var recentred = TryPlaceAround(target, radius, Tunables.BOSS_RING_BAND);

            // Retry with a wide band before falling back to the host.
            if (IsInvalid(recentred))
            {
                recentred = TryPlaceAround(target, radius, WIDE_BOSS_RING_BAND);
            }

            if (IsInvalid(recentred))
            {
                logger.LogInfo(
                    $"OB-11: no valid miniboss position within {radius:F1}u of peer {targetId} " +
                    $"at {target} (tried a narrow then a wide ring); keeping the host-centred one.");
                return pos;
            }

            logger.LogInfo(
                $"OB-11: re-centred a boss spawn on peer {targetId} - {pos} -> {recentred} " +
                $"({radius:F1}u ring, slot {pick} of {slots}).");

            return recentred;
        }

        private const float WIDE_BOSS_RING_BAND = 0.7f;

        /// <summary>The floors of a map are 20 apart. The game takes the highest thing it finds, once a rock 155 up, from where the boss fell down.</summary>
        private const float SameLevelHeight = 12f;

        private const int PlacesToTry = 12;

        private static bool IsOnLevelOf(Vector3 target, Vector3 place) => Mathf.Abs(place.y - target.y) <= SameLevelHeight;

        /// <param name="facing">Prefers a place in this direction.</param>
        private static Vector3 TryPlaceAround(Vector3 target, float radius, float band, Vector3 facing = default)
        {
            var best = SpawnPositions.INVALID_POS;
            for (var i = 0; i < PlacesToTry; i++)
            {
                var place = SpawnPositions.GetEnemySpawnPositionAroundPoint(
                    target,
                    radius * (1f - band),
                    radius * (1f + band),
                    Tunables.BOSS_RING_ATTEMPTS,
                    false,
                    999f);
                if (IsInvalid(place) || !IsOnLevelOf(target, place))
                {
                    continue;
                }

                best = place;
                if (Vector3.Dot(place - target, facing) >= 0f)
                {
                    break;
                }
            }

            return best;
        }

        private const float TeleportDistance = 30f;

        public Vector3? PlaceBossInSight(uint playerId)
        {
            var game = GameManager.Instance;
            if (game == null || game.player == null || game.playerCamera == null)
            {
                return null;
            }

            var isLocal = playerManagerService.IsLocalConnectionId(playerId);
            var mate = isLocal ? null : playerManagerService.GetNetPlayerByNetplayId(playerId);
            var body = isLocal ? game.player.transform : mate == null || mate.Model == null ? null : mate.Model.transform;
            if (body == null)
            {
                return null;
            }

            // Whoever is in the air has no ground on their level.
            var around = Physics.Raycast(body.position + Vector3.up, Vector3.down, out var ground, 500f, GameManager.Instance.whatIsGround) ? ground.point : body.position;
            var facing = isLocal ? GameManager.Instance.playerCamera.transform.forward : body.forward;
            facing.y = 0f;
            var place = TryPlaceAround(around, TeleportDistance, Tunables.BOSS_RING_BAND, facing);
            if (IsInvalid(place))
            {
                place = TryPlaceAround(around, TeleportDistance, WIDE_BOSS_RING_BAND, facing);
            }

            return IsInvalid(place) ? null : place;
        }

        /// <summary>OB-11: rejects anchors that cannot be on the map (e.g. a falling, unspawned avatar).</summary>
        private static bool IsPlausibleSpawnAnchor(Vector3 candidate)
        {
            if (float.IsNaN(candidate.x) || float.IsNaN(candidate.y) || float.IsNaN(candidate.z)
                || float.IsInfinity(candidate.x) || float.IsInfinity(candidate.y) || float.IsInfinity(candidate.z))
            {
                return false;
            }

            return Mathf.Abs(candidate.x) < Tunables.MAX_PLAUSIBLE_WORLD_COORDINATE
                && Mathf.Abs(candidate.y) < Tunables.MAX_PLAUSIBLE_WORLD_COORDINATE
                && Mathf.Abs(candidate.z) < Tunables.MAX_PLAUSIBLE_WORLD_COORDINATE;
        }

        /// <summary>The game returns the <c>INVALID_POS</c> sentinel (69.6978 on each axis) on failure.</summary>
        private static bool IsInvalid(Vector3 candidate)
        {
            return (candidate - SpawnPositions.INVALID_POS).sqrMagnitude < 0.01f;
        }

        #endregion
    }
}
