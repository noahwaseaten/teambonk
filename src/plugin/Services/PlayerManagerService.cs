using Assets.Scripts.Inventory__Items__Pickups;
using Assets.Scripts._Data.Hats;
using Assets.Scripts.Inventory__Items__Pickups.AbilitiesPassive.Implementations;
using Assets.Scripts.Inventory__Items__Pickups.Items.ItemImplementations;
using Assets.Scripts.Inventory__Items__Pickups.Weapons;
using BepInEx.Logging;
using TeamBonk.Common.Messages;
using TeamBonk.Common.Models;
using TeamBonk.Extensions;
using TeamBonk.Helpers;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Scripts.NetPlayer;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TeamBonk.Services
{
    public interface IPlayerManagerService
    {
        public PlayerUpdate? GetLocalPlayerUpdate();
        public IEnumerable<Player> GetAllPlayers();
        public IEnumerable<Player> GetAllPlayersAlive();
        public int GetAlivePlayerCount();
        public IReadOnlyList<Player> GetAllPlayersAliveNonAlloc();
        public IEnumerable<Player> GetAllPlayersExceptLocal();
        public IEnumerable<NetPlayer> GetAllSpawnedNetPlayers();
        public bool AddPlayer(uint connectionId, bool isHost, bool isSelf, string name = "Player");
        public Player GetPlayer(uint connectionId);
        public void UpdatePlayer(Player player);

        public Player? GetHost();
        public Player? GetLocalPlayer();

        public void SpawnPlayers();

        /// <summary>Idempotent, main thread only.</summary>
        public NetPlayer EnsureNetPlayerSpawned(uint connectionId);

        public void AddGetNetplayerPosition(uint connectionId);
        public void AddGetNetplayerPositionRequest(uint connectionId);
        public bool TryGetGetNetplayerPosition(out uint connectionId);
        public uint? PeakNetplayerPosition();
        public uint? PeakNetplayerPositionRequest();

        public void UnqueueNetplayerPositionRequest();
        public NetPlayer GetNetPlayerByNetplayId(uint connectionId);
        public NetPlayer GetNetPlayerByWeapon(WeaponBase weapon);

        public void ResetForNextLevel();
        public void AddPlayerInventory(uint connectionId, PlayerInventory inventory);

        /// <summary>Teammates' inventories; unlike avatars, these survive a level change.</summary>
        public ICollection<PlayerInventory> GetRemoteInventories();

        public bool IsKeptInventory(uint connectionId, PlayerInventory inventory);

        /// <summary>Null for the local player's weapon. Works during a level change.</summary>
        public uint? GetWeaponOwnerId(WeaponBase weapon);

        /// <summary>Right after <see cref="GetWeaponOwnerId"/> found nobody: because it is the local player's.</summary>
        public bool WasOwnWeapon(WeaponBase weapon);

        /// <summary>No warning; for hit paths.</summary>
        public PlayerInventory FindPlayerInventory(uint connectionId);

        /// <summary>Matched by native pointer.</summary>
        public uint? GetItemInventoryOwnerId(System.IntPtr itemInventory);

        /// <summary>Matched by native pointer.</summary>
        public uint? GetPassiveAbilityOwnerId(System.IntPtr passiveAbility);

        public bool IsGameOver();

        /// <summary>Everyone else has left the session: the game may behave as it does for one player.</summary>
        public bool IsAlone { get; }
        public uint? GetRandomPlayerAliveConnectionId();
        public IEnumerable<(uint, Rigidbody)> GetConnectionIdsAndRigidBodies();
        public void Disconnect(uint connectionId);
        public void Reset();

        /// <summary>After a run: who is not back in the lobby yet still stands there as what they played.</summary>
        public void RememberLooks(bool isSameLobby);

        public bool IsLocalConnectionId(uint ownerId);
        public bool IsRemoteConnectionId(uint value);
        void SetSeed(int seed);
        public int GetSeed();
        public bool IsRemotePlayerHealth(PlayerHealth instance);
        public bool IsRemoteTomeInventory(TomeInventory instance);
        public bool IsANetPlayerAbility(PassiveAbilityBullseye instance);
        public bool IsRemoteItem(ItemGhost instance);
        public void RemovePlayer(uint clientConnectionId);
    }

    public class PlayerManagerService : IPlayerManagerService
    {
        private readonly ConcurrentDictionary<uint, Player> players = new();

        /// <summary>FIX P1-4. Main thread only.</summary>
        private readonly List<Player> alivePlayersBuffer = new(8);
        private readonly ManualLogSource logger;
        private ConcurrentDictionary<uint, NetPlayer> spawnedPlayers = [];
        private readonly Dictionary<uint, Player> looks = [];
        private uint localConnectionId = 0;
        private bool isLocalPlayerSet = false;

        private bool warnedLocalPlayerUnset = false;
        private int seed = 0;
        private ConcurrentQueue<uint> getNetplayerPositionQueue = new();
        // FIX P1-11: frame-stamped so an unpopped request can be dropped.
        /// <summary>A stack: one teammate's action can set off another's, and that inner one counts until it is over.</summary>
        private ConcurrentStack<(uint ConnectionId, int Frame)> getNetplayerPositionRequests = new();
        private ConcurrentDictionary<uint, PlayerInventory> playerInventories = new();

        private const float STALE_REQUEST_REPORT_INTERVAL_SECONDS = 5f;
        private int stalePositionRequests = 0;
        private float lastStalePositionRequestReport = -999f;

        public PlayerManagerService(ManualLogSource logger)
        {
            this.logger = logger;
        }

        public bool IsLocalConnectionId(uint ownerId)
        {
            return ownerId == localConnectionId;
        }

        public bool IsRemoteConnectionId(uint value)
        {
            return value != localConnectionId;
        }

        public bool IsRemotePlayerHealth(PlayerHealth instance)
        {
            var player = GameManager.Instance == null ? null : GameManager.Instance.player;
            var own = player == null || player.inventory == null ? null : player.inventory.playerHealth;

            // By native pointer: one native object may have several managed wrappers.
            return own != null && instance != null && instance.Pointer != own.Pointer;
        }

        public bool IsRemoteTomeInventory(TomeInventory instance)
        {
            var player = GameManager.Instance == null ? null : GameManager.Instance.player;
            if (player == null || player.inventory == null || player.inventory.tomeInventory == null || instance == null)
            {
                return false; // while a stage loads
            }
            // By native pointer: one native object may have several managed wrappers.
            return instance.Pointer != player.inventory.tomeInventory.Pointer;
        }

        public IEnumerable<Player> GetAllPlayers()
        {
            return [.. players.Values];
        }

        public IEnumerable<Player> GetAllPlayersAlive()
        {
            return [.. players.Where(p => p.Value.Hp > 0).Select(p => p.Value)];
        }

        /// <summary>FIX P1-4.</summary>
        public int GetAlivePlayerCount()
        {
            var count = 0;
            foreach (var kv in players)
            {
                if (kv.Value.Hp > 0)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>FIX P1-4: shared buffer the next call overwrites. Main thread only; network handlers use GetAllPlayersAlive.</summary>
        public IReadOnlyList<Player> GetAllPlayersAliveNonAlloc()
        {
            alivePlayersBuffer.Clear();
            foreach (var kv in players)
            {
                if (kv.Value.Hp > 0)
                {
                    alivePlayersBuffer.Add(kv.Value);
                }
            }

            return alivePlayersBuffer;
        }

        public uint? GetRandomPlayerAliveConnectionId()
        {
            var alivePlayers = players.Where(p => p.Value.Hp > 0).ToList();

            if (alivePlayers.Count == 0)
            {
                return null;
            }
            var randomIndex = UnityEngine.Random.Range(0, alivePlayers.Count);
            var randomPlayer = alivePlayers.ElementAt(randomIndex).Value;
            return randomPlayer.ConnectionId;
        }

        public IEnumerable<(uint, Rigidbody)> GetConnectionIdsAndRigidBodies()
        {
            var result = new List<(uint, Rigidbody)>();
            foreach (var kvp in spawnedPlayers)
            {
                var netPlayer = kvp.Value;
                if (netPlayer != null)
                {
                    result.Add((netPlayer.ConnectionId, netPlayer.Rigidbody));
                }
            }

            var localPlayer = GetLocalPlayer();
            var body = GameManager.Instance == null ? null : GameManager.Instance.player;
            if (localPlayer != null && body != null)
            {
                var rigidbody = body.GetComponent<Rigidbody>();
                if (rigidbody != null)
                {
                    result.Add((localPlayer.ConnectionId, rigidbody));
                }
            }

            return result;
        }

        public bool AddPlayer(uint connectionId, bool isHost, bool isSelf, string name = "Player")
        {
            var player = new Player
            {
                ConnectionId = connectionId,
                IsHost = isHost,
                Name = isSelf ? SteamFriends.Instance.OwnName : name
            };

            Helpers.Report.Knows(player.Name);
            if (!isSelf && looks.Remove(connectionId, out var before) && before.Name == player.Name)
            {
                (player.Character, player.Skin, player.IsStillInRun) = (before.Character, before.Skin, !isHost);
                logger.LogInfo($"[lobby] {connectionId} has yet to come back from the run.");
#if DEBUG
                Helpers.CoroutineRunner.Instance.Run(Shoot());
                static System.Collections.IEnumerator Shoot()
                {
                    yield return new WaitForSecondsRealtime(12f);
                    Scripts.Bot.OwnShot.Take($"lobby-{System.IO.Path.GetFileName(BepInEx.Paths.GameRootPath)}");
                }
#endif
            }

            if (!players.TryAdd(connectionId, player))
            {
                return false;
            }

            logger.LogInfo($"Player added. Total players: {players.Count}");

            if (isSelf)
            {
                localConnectionId = connectionId;
                isLocalPlayerSet = true;
            }

            return true;
        }

        public void RemovePlayer(uint connectionId)
        {
            if (!players.Remove(connectionId, out var removed))
            {
                logger.LogWarning("Attempted to remove a player that does not exist.");
                return;
            }

            // Before destroying the NetPlayer: enemies targeting a destroyed Rigidbody read a dangling transform.
            try
            {
                var moved = Scripts.Enemies.TargetSwitcherManager.RetargetAllTargeting(connectionId);
                if (moved > 0)
                {
                    logger.LogInfo($"Moved {moved} enem{(moved == 1 ? "y" : "ies")} off departed player {connectionId}.");
                }
            }
            catch (Exception ex)
            {
                // P1-7: never abort the rest of the cleanup.
                logger.LogWarning($"Could not retarget enemies away from {connectionId}: {ex.Message}");
            }

            try
            {
                // Resolved here, not injected, to avoid a DI cycle.
                var pickupManagerService = Plugin.Services.GetRequiredService<IPickupManagerService>();

                // May be null; the sweep then matches destroyed targets instead.
                var model = GetNetPlayerByNetplayId(connectionId)?.Model;
                var departingTransform = model == null ? null : model.transform;
                var stopped = pickupManagerService.StopFollowingDepartedPlayer(connectionId, departingTransform);
                if (stopped > 0)
                {
                    logger.LogInfo($"Stopped {stopped} pickup(s) following departed player {connectionId}.");
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning($"Could not stop pickups following {connectionId}: {ex.Message}");
            }

            CleanQueue(getNetplayerPositionQueue, connectionId);
            CleanPositionRequests(connectionId);

            // Also without a run, and when the body is gone already: what stays in the list is asked for ever after.
            if (spawnedPlayers.TryRemove(connectionId, out var toDelete) && toDelete != null)
            {
                GameObject.Destroy(toDelete.gameObject);
            }
        }

        private static void CleanQueue(ConcurrentQueue<uint> queue, uint connectionId)
        {
            var newQueue = queue.Where(id => id != connectionId).ToList();
            queue.Clear();
            foreach (var id in newQueue)
            {
                queue.Enqueue(id);
            }
        }

        private void CleanPositionRequests(uint connectionId)
        {
            var kept = getNetplayerPositionRequests.Where(r => r.ConnectionId != connectionId).Reverse().ToList();
            getNetplayerPositionRequests.Clear();
            foreach (var request in kept)
            {
                getNetplayerPositionRequests.Push(request);
            }
            UpdateGetterGate();
        }

        public Player GetPlayer(uint connectionId)
        {
            if (players.TryGetValue(connectionId, out var player))
            {
                return player;
            }

            // Throttled per id: per-frame callers keep asking for departed players.
            ReportMissingPlayer(connectionId);
            return null;
        }

        private const double MISSING_PLAYER_REPORT_INTERVAL_SECONDS = 5d;
        private readonly ConcurrentDictionary<uint, (DateTime LastReport, int Suppressed)> missingPlayerReports = new();

        private void ReportMissingPlayer(uint connectionId)
        {
            var now = DateTime.UtcNow;

            missingPlayerReports.TryGetValue(connectionId, out var previous);

            if (previous.LastReport != default
                && (now - previous.LastReport).TotalSeconds < MISSING_PLAYER_REPORT_INTERVAL_SECONDS)
            {
                missingPlayerReports[connectionId] = (previous.LastReport, previous.Suppressed + 1);
                return;
            }

            missingPlayerReports[connectionId] = (now, 0);

            logger.LogWarning(previous.Suppressed > 0
                ? $"Player not found for ConnectionId: {connectionId} (+{previous.Suppressed} more in the last ~5s)"
                : $"Player not found for ConnectionId: {connectionId}");
        }

        public void UpdatePlayer(Player player)
        {
            // In one step: taken out and put back, the network's thread saw a team without this player for a moment.
            if (!players.TryGetValue(player.ConnectionId, out var before) || !players.TryUpdate(player.ConnectionId, player, before))
            {
                logger.LogWarning("Attempted to update a player that does not exist.");
            }
        }

        public Player GetHost()
        {
            return players.FirstOrDefault(p => p.Value.IsHost).Value;
        }

        public void SpawnPlayers()
        {
            foreach (var other in GetAllPlayersExceptLocal())
            {
                EnsureNetPlayerSpawned(other.ConnectionId);
            }
        }

        /// <summary>On demand, so a delayed start barrier cannot leave a peer invisible. Main thread only.</summary>
        public NetPlayer EnsureNetPlayerSpawned(uint connectionId)
        {
            if (spawnedPlayers.TryGetValue(connectionId, out var existing))
            {
                // Unity ==: a destroyed object compares equal to null.
                if (existing != null)
                {
                    if (players.TryGetValue(connectionId, out var known))
                    {
                        var wanted = (ECharacter)known.Character;

                        // The roster is the truth: rebuild a missing or stale model.
                        if (existing.Model == null)
                        {
                            logger.LogInfo($"Re-initializing NetPlayer {connectionId}: it has no model.");
                            existing.Initialize(wanted, connectionId, known.Skin);
                            ApplyHat(existing, known);
                        }
                        else if (existing.BuiltAs != wanted || existing.BuiltWithSkin != known.Skin)
                        {
                            logger.LogInfo(
                                $"Rebuilding NetPlayer {connectionId}: built as {existing.BuiltAs}/"
                                + $"'{existing.BuiltWithSkin}', the roster now says {wanted}/'{known.Skin}'.");
                            existing.Destroy();
                            existing.Initialize(wanted, connectionId, known.Skin);
                            ApplyHat(existing, known);
                        }
                        else if (existing.BuiltWithHat != known.Hat)
                        {
                            ApplyHat(existing, known);
                        }
                    }

                    return existing;
                }

                // Destroyed by a scene load: remove the entry, or TryAdd below fails forever.
                logger.LogInfo($"Replacing NetPlayer {connectionId}: the previous one was destroyed.");
                spawnedPlayers.TryRemove(connectionId, out _);
            }

            var local = GetLocalPlayer();
            if (local != null && local.ConnectionId == connectionId)
            {
                return null;
            }

            if (!players.TryGetValue(connectionId, out var player))
            {
                ReportMissingPlayer(connectionId);
                return null;
            }

            var go = new GameObject($"NetPlayer-{connectionId}");
            var netPlayer = go.AddComponent<NetPlayer>();

            if (!spawnedPlayers.TryAdd(connectionId, netPlayer))
            {
                UnityEngine.Object.Destroy(go);
                logger.LogInfo($"Discarded a duplicate NetPlayer for {connectionId}; another call won.");
                return spawnedPlayers.TryGetValue(connectionId, out var winner) && winner != null ? winner : null;
            }

            netPlayer.Initialize((ECharacter)player.Character, connectionId, player.Skin);
            ApplyHat(netPlayer, player);
            logger.LogInfo($"Spawned NetPlayer for {connectionId}.");

            return netPlayer;
        }

        /// <summary>From the roster: <c>HatChanged</c> never fires for avatars built later.</summary>
        private void ApplyHat(NetPlayer netPlayer, Player player)
        {
            if (netPlayer == null || netPlayer.Model == null)
            {
                return;
            }

            netPlayer.BuiltWithHat = player.Hat;

            if (player.Hat == 0)
            {
                return;
            }

            try
            {
                var hatData = DataManager.Instance.GetHat((EHat)player.Hat);
                if (hatData != null)
                {
                    using (Plugin.SuppressOutbound())
                    {
                        netPlayer.SetHat(hatData);
                    }
                }
            }
            catch (System.Exception ex)
            {
                // Cosmetic; must not take the avatar down.
                logger.LogWarning($"Could not put hat {player.Hat} on {player.ConnectionId}: {ex.Message}");
            }
        }

        public IEnumerable<NetPlayer> GetAllSpawnedNetPlayers()
        {
            return [.. spawnedPlayers.Values];
        }

        public NetPlayer GetNetPlayerByNetplayId(uint connectionId)
        {
            if (spawnedPlayers.TryGetValue(connectionId, out var netPlayer))
            {
                return netPlayer;
            }

            return null;
        }

        public void AddGetNetplayerPosition(uint connectionId)
        {
            getNetplayerPositionQueue.Enqueue(connectionId);
            UpdateGetterGate();
        }

        public uint? PeakNetplayerPosition()
        {
            if (getNetplayerPositionQueue.TryPeek(out var connectionId))
            {
                return connectionId;
            }

            return null;
        }

        public bool TryGetGetNetplayerPosition(out uint connectionId)
        {
            var removed = getNetplayerPositionQueue.TryDequeue(out connectionId);
            UpdateGetterGate();
            return removed;
        }

        // Asked for with every tick and changed every few seconds; reading it takes dozens of calls into the game.
        private const float InventoryAgeSeconds = 0.25f;
        private InventoryInfo localInventory;
        private nint localInventoryOf;
        private float localInventoryUntil;

        private InventoryInfo LocalInventory(PlayerInventory inventory)
        {
            var owner = inventory.Pointer;
            if (localInventory == null || localInventoryOf != owner || Time.unscaledTime >= localInventoryUntil)
            {
                localInventory = inventory.ToInventoryInfos();
                localInventoryOf = owner;
                localInventoryUntil = Time.unscaledTime + InventoryAgeSeconds;
            }

            return localInventory;
        }

        public PlayerUpdate? GetLocalPlayerUpdate()
        {
            var game = GameManager.Instance;
            var player = game == null ? null : game.player;
            var camera = game == null ? null : game.playerCamera;
            if (player == null || camera == null || player.inventory == null || player.inventory.playerHealth == null)
            {
                return null;
            }

            var health = player.inventory.playerHealth;
            var view = camera.transform;
            var position = player.transform.position;
            position.y -= Plugin.PLAYER_FEET_OFFSET_Y;

            if (player.character == ECharacter.TonyMcZoom)
            {
                HoverAnimations hoverAnimations = player.GetComponent<HoverAnimations>();
                if (hoverAnimations != null)
                {
                    position = hoverAnimations.defaultPos;
                }
            }

            var animatorState = player.GetAnimatorState();
            var controls = MyInputManager.GetPlayer();
            var axisInput = new UnityEngine.Vector2(controls.GetAxis("Move Horizontal"), controls.GetAxis("Move Vertical"));

            return new PlayerUpdate
            {
                Position = position.ToNumericsVector3(),
                MovementState = new()
                {
                    AxisInput = Quantizer.Quantize(axisInput),
                    CameraForward = Quantizer.Quantize(view.forward),
                    CameraRight = Quantizer.Quantize(view.right)
                },
                AnimatorState = animatorState,
                ConnectionId = localConnectionId,
                Hp = (uint)Math.Max(0, health.hp),
                MaxHp = (uint)Math.Max(0, health.maxHp),
                Shield = (uint)Math.Max(0, health.shield),
                MaxShield = (uint)Math.Max(0, health.maxShield),
                Inventory = LocalInventory(player.inventory),
                Name = GetLocalPlayer()?.Name ?? ""
            };
        }

        public Player? GetLocalPlayer()
        {
            if (!isLocalPlayerSet)
            {
                // Once per transition: the lobby panel polls this.
                if (!warnedLocalPlayerUnset)
                {
                    warnedLocalPlayerUnset = true;
                    logger.LogWarning("Local connection ID is not set.");
                }

                return null;
            }

            warnedLocalPlayerUnset = false;

            return GetPlayer(localConnectionId);
        }

        public IEnumerable<Player> GetAllPlayersExceptLocal()
        {
            return players
                .Where(p => p.Key != localConnectionId)
                .Select(p => p.Value)
                .ToList();
        }

        // Asked for every hit and every projectile in every frame, mostly about the same few weapons. Kept for one frame only.
        // "Nobody" is kept just for the player's own: a teammate's new weapon belongs to nobody until it is in their list.
        private int weaponOwnersFrame = -1;
        private readonly Dictionary<IntPtr, NetPlayer> avatarOfWeapon = [];
        private readonly Dictionary<IntPtr, uint?> ownerOfWeapon = [];

        private void ForgetLastFramesWeapons()
        {
            var frame = Time.frameCount;
            if (frame != weaponOwnersFrame)
            {
                weaponOwnersFrame = frame;
                avatarOfWeapon.Clear();
                ownerOfWeapon.Clear();
            }
        }

        private static bool IsOwnWeapon(WeaponBase weapon) =>
            GameManager.Instance?.player?.inventory?.weaponInventory?.weapons?.ContainsValue(weapon) ?? false;

        public NetPlayer GetNetPlayerByWeapon(WeaponBase weapon)
        {
            if (weapon == null)
            {
                return null;
            }

            ForgetLastFramesWeapons();
            if (!avatarOfWeapon.TryGetValue(weapon.Pointer, out var avatar))
            {
                // Inventory arrives after spawn, and a throw in a hit prefix aborts the hit.
                avatar = spawnedPlayers.Values
                    .FirstOrDefault(np => np.Inventory?.weaponInventory?.weapons?.ContainsValue(weapon) ?? false);
                if (avatar != null || IsOwnWeapon(weapon))
                {
                    avatarOfWeapon[weapon.Pointer] = avatar;
                }
            }

            return avatar;
        }

        public PlayerInventory FindPlayerInventory(uint connectionId)
        {
            return playerInventories.TryGetValue(connectionId, out var inventory) ? inventory : null;
        }

        public uint? GetWeaponOwnerId(WeaponBase weapon)
        {
            if (weapon == null)
            {
                return null;
            }

            ForgetLastFramesWeapons();
            if (ownerOfWeapon.TryGetValue(weapon.Pointer, out var owner))
            {
                return owner;
            }

            foreach (var kv in playerInventories)
            {
                var weapons = kv.Value?.weaponInventory?.weapons;
                if (weapons != null && weapons.ContainsValue(weapon))
                {
                    owner = kv.Key;
                    break;
                }
            }

            if (owner != null || IsOwnWeapon(weapon))
            {
                ownerOfWeapon[weapon.Pointer] = owner;
            }

            return owner;
        }

        public bool WasOwnWeapon(WeaponBase weapon) => weapon != null && ownerOfWeapon.ContainsKey(weapon.Pointer);

        public uint? GetItemInventoryOwnerId(System.IntPtr itemInventory)
        {
            foreach (var kv in playerInventories)
            {
                var items = kv.Value?.itemInventory;
                if (items != null && items.Pointer == itemInventory)
                {
                    return kv.Key;
                }
            }

            return null;
        }

        public uint? GetPassiveAbilityOwnerId(System.IntPtr passiveAbility)
        {
            foreach (var kv in playerInventories)
            {
                var passive = kv.Value?.passiveAbility;
                if (passive != null && passive.Pointer == passiveAbility)
                {
                    return kv.Key;
                }
            }

            return null;
        }

        public void UnqueueNetplayerPositionRequest()
        {
            getNetplayerPositionRequests.TryPop(out _);
            UpdateGetterGate();
        }

        /// <summary>To be called after every change to the two queues: the hooks on Unity's getters only run while it is open.</summary>
        private void UpdateGetterGate() =>
            Patches.NativeGate.Redirecting = !getNetplayerPositionQueue.IsEmpty || !getNetplayerPositionRequests.IsEmpty;

        public void AddGetNetplayerPositionRequest(uint connectionId)
        {
            // FIX P1-11: see PeakNetplayerPositionRequest.
            getNetplayerPositionRequests.Push((connectionId, Time.frameCount));
            UpdateGetterGate();
        }


        /// <summary>
        /// FIX P1-11: drops entries from earlier frames, so a skipped pop cannot redirect the local
        /// player's transforms for the rest of the session.
        /// </summary>
        public uint? PeakNetplayerPositionRequest()
        {
            // PERF: hottest path in the mod; IsEmpty before the native Time.frameCount call.
            if (getNetplayerPositionRequests.IsEmpty)
            {
                return null;
            }

            var currentFrame = Time.frameCount;

            while (getNetplayerPositionRequests.TryPeek(out var request))
            {
                if (request.Frame == currentFrame)
                {
                    return request.ConnectionId;
                }

                if (!getNetplayerPositionRequests.TryPop(out var stale))
                {
                    break;
                }

                ReportStalePositionRequest(stale.ConnectionId, currentFrame - stale.Frame);
            }

            UpdateGetterGate();
            return null;
        }

        private void ReportStalePositionRequest(uint connectionId, int ageInFrames)
        {
            stalePositionRequests++;

            var now = Time.unscaledTime;
            if (now - lastStalePositionRequestReport < STALE_REQUEST_REPORT_INTERVAL_SECONDS)
            {
                return;
            }
            lastStalePositionRequestReport = now;

            logger.LogWarning(
                $"Dropped {stalePositionRequests} stale netplayer position request(s) in the last ~5s " +
                $"(most recent: ConnectionId {connectionId}, {ageInFrames} frames old). A push was not " +
                "matched by its pop - without this the local player's transforms would keep resolving " +
                "to that netplayer.");

            stalePositionRequests = 0;
        }

        private void ResetStalePositionRequestDiagnostics()
        {
            stalePositionRequests = 0;
            lastStalePositionRequestReport = -999f;
        }

        public void ResetForNextLevel()
        {
            players.Values.ToList().ForEach(p =>
            {
                p.IsReady = false;
            });
            foreach (var avatar in spawnedPlayers.Values)
            {
                if (avatar != null)
                {
                    avatar.gameObject.SetActive(false);
                }
            }

            spawnedPlayers.Clear();
            getNetplayerPositionQueue.Clear();
            getNetplayerPositionRequests.Clear();
            UpdateGetterGate();
            ResetStalePositionRequestDiagnostics();
        }

        public void AddPlayerInventory(uint connectionId, PlayerInventory inventory)
        {
            if (!playerInventories.TryAdd(connectionId, inventory))
            {
                logger.LogWarning($"Failed to add PlayerInventory for ConnectionId: {connectionId}");
            }
        }

        public ICollection<PlayerInventory> GetRemoteInventories()
        {
            return playerInventories.Values;
        }

        public bool IsKeptInventory(uint connectionId, PlayerInventory inventory)
            => inventory != null
               && playerInventories.TryGetValue(connectionId, out var kept)
               && kept != null
               && kept.Pointer == inventory.Pointer;

        public bool IsAlone => players.Count <= 1;

        public bool IsGameOver()
        {
            return players.Values.All(p => p.Hp == 0);
        }

        public void Disconnect(uint connectionId)
        {
            RemovePlayer(connectionId);

            if (playerInventories.TryRemove(connectionId, out var inventory) && inventory != null)
            {
                // The NetPlayer skips this while the inventory is kept (NetPlayer.Destroy).
                try
                {
                    Helpers.PastRuns.Remember(connectionId, inventory);
                    inventory.Cleanup();
                }
                catch (Exception ex)
                {
                    logger.LogWarning($"Could not clean up inventory for departed player {connectionId}: {ex.Message}");
                }
            }

            if (Plugin.Instance.NetPlayersDisplayer != null)
            {
                Plugin.Instance.NetPlayersDisplayer.RemovePlayer(connectionId);
            }
        }

        public void RememberLooks(bool isSameLobby)
        {
            looks.Clear();
            foreach (var (id, player) in isSameLobby ? players.ToArray() : [])
            {
                looks[id] = player;
            }
        }

        public void Reset()
        {
            players.Clear();

            // FIX P1-7: guard per item, so one throw cannot leak the rest.
            foreach (var kv in spawnedPlayers.ToList())
            {
                try
                {
                    var netPlayer = kv.Value;
                    if (netPlayer == null)
                    {
                        continue;
                    }

                    var go = netPlayer.gameObject;
                    if (go != null)
                    {
                        GameObject.Destroy(go);
                    }
                }
                catch (Exception ex)
                {
                    // A freed native object can still throw on .gameObject.
                    logger.LogWarning($"Could not destroy spawned player {kv.Key} during reset: {ex.Message}");
                }
            }

            spawnedPlayers.Clear();
            getNetplayerPositionQueue.Clear();
            getNetplayerPositionRequests.Clear();
            UpdateGetterGate();
            ResetStalePositionRequestDiagnostics();
            // FIX P1-7.
            foreach (var kv in playerInventories.ToList())
            {
                try
                {
                    kv.Value?.Cleanup();
                }
                catch (Exception ex)
                {
                    logger.LogWarning($"Could not clean up inventory for player {kv.Key} during reset: {ex.Message}");
                }
            }

            playerInventories.Clear();
            missingPlayerReports.Clear();
            localConnectionId = 0;
            isLocalPlayerSet = false;
            seed = 0;
        }

        public void SetSeed(int seed)
        {
            this.seed = seed;
        }

        public int GetSeed()
        {
            return seed;
        }

        public bool IsANetPlayerAbility(PassiveAbilityBullseye instance)
        {
            // By native pointer: one native object may have several managed wrappers.
            if (instance != null)
            {
                foreach (var (_, netPlayer) in spawnedPlayers)
                {
                    if (netPlayer != null && netPlayer.Inventory?.passiveAbility is { } ability && ability.Pointer == instance.Pointer)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>OB-2: every ghost instance hears the static interaction event. Called from a Harmony prefix.</summary>
        public bool IsRemoteItem(ItemGhost instance)
        {
            if (instance == null)
            {
                return false;
            }

            foreach (var (_, netPlayer) in spawnedPlayers)
            {
                if (netPlayer == null)
                {
                    continue;
                }

                var inventory = netPlayer.Inventory;
                if (inventory == null || inventory.itemInventory == null)
                {
                    continue;
                }

                var items = inventory.itemInventory.items;
                if (items != null && items.ContainsValue(instance))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
