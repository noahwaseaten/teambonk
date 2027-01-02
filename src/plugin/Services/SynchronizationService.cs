using TeamBonk.Configuration;
using Actors.Enemies;
using Assets.Scripts._Data.Hats;
using Assets.Scripts._Data.Tomes;
using Assets.Scripts.Actors;
using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Camera;
using Assets.Scripts.Game.Combat;
using Assets.Scripts.Game.Combat.EnemySpecialAttacks;
using Assets.Scripts.Game.Other;
using Assets.Scripts.Game.Spawning.New.Timelines;
using Assets.Scripts.Inventory__Items__Pickups;
using Assets.Scripts.Inventory__Items__Pickups.Chests;
using Assets.Scripts.Inventory__Items__Pickups.Interactables;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Inventory__Items__Pickups.Pickups;
using Assets.Scripts.Inventory__Items__Pickups.Stats;
using Assets.Scripts.Inventory__Items__Pickups.Weapons;
using Assets.Scripts.Inventory__Items__Pickups.Weapons.Attacks;
using Assets.Scripts.Inventory__Items__Pickups.Weapons.Projectiles;
using Assets.Scripts.Managers;
using Assets.Scripts.Menu.Shop;
using Assets.Scripts.Utility;
using BepInEx.Logging;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using TeamBonk.Common.Messages;
using TeamBonk.Common.Messages.GameNetworkMessages;
using TeamBonk.Common.Models;
using TeamBonk.Extensions;
using TeamBonk.Helpers;
using TeamBonk.Patches;
using TeamBonk.Scripts.Interactables;
using TeamBonk.Scripts.Snapshot;
using MemoryPack;
using MonoMod.Utils;
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;

namespace TeamBonk.Services
{
    public enum GameEvent
    {
        Loading,
        Ready,
        Start,
        PortalOpened,
        FinalPortalOpened,
        GameOver,
    }

    public enum State
    {
        None,
        Loading,
        Ready,
        Started,
        LoadingNextLevel,
        Endgame,
        GameOver,
    }

    public interface ISynchronizationService
    {
        public bool IsLobbyReady();
        public void TransitionToState(GameEvent gameEvent);
        public bool? IsServerMode();
        public void OnSpawnedObject(GameObject obj);
        public void StartGame();

        public bool HasNetplaySessionStarted();

        /// <summary>A guest who was in this run before; see <see cref="Helpers.RunReturn"/>.</summary>
        public void ResumeRun(RunStarted run);

        /// <summary>A teammate stands on the map again.</summary>
        public void ShowReturned(uint playerId);

        /// <summary>The whole team lost or won, as opposed to somebody leaving a run that goes on.</summary>
        public bool HasRunEnded();
        public bool IsInLobby { get; }
        public bool HasNetplaySessionInitialized();

        /// <summary>OB-9. Host only. Replicates an enemy's HP after a post-spawn rescale.</summary>
        public void OnEnemyHpRescaled(Enemy enemy);

        public void Reset();

        public bool IsLoading();

        public void OnSpawnedEnemy(Enemy enemy, EEnemy enemyName, Vector3 position, int waveNumber, bool forceSpawn, EEnemyFlag flag, bool canBeElite, float extraSizeMultiplier);
        public void OnSelectedCharacter();
        public void OnEnemyDied(Enemy instance, DamageContainer dc = null, uint? ownerId = null);
        public void OnSpawnedProjectile(Il2CppObjectBase instance, uint? owner = null);
        public void OnProjectileDone(ProjectileBase instance);
        public void OnPickupOrbSpawned(EPickup ePickup, Vector3 pos);
        public void OnPickupApplied(Pickup instance, uint pickupId, EPickup kind);
        public void OnSpawnedChest(Vector3 position, Quaternion rotation, UnityEngine.Object obj);
        public void OnChestOpened(OpenChest instance);
        public void OnWeaponAdded(WeaponInventory instance, WeaponData weaponData, Il2CppSystem.Collections.Generic.List<StatModifier> upgradeOffer);
        public void OnInteractableUsed(BaseInteractable instance);

        public bool OnStartingToChargingShrine(uint shrineNetplayId);
        public bool OnStoppingChargingShrine(uint shrineNetplayId);
        public void OnPickupSpawned(Pickup result, EPickup ePickup, Vector3 pos, int value);
        public void OnEnemyExploder(Enemy enemy);
        public void OnEnemyDamaged(Enemy instance, DamageContainer damageContainer);

        /// <summary>Host: a hit of the mod's own, in a player's name.</summary>
        /// <summary>With the game's bonk effect on it.</summary>
        public void HitEnemy(uint enemyId, uint attackerId, string source, float damage, float knockback);

        /// <summary>A Rage for these players, as if they had picked one up. On every machine.</summary>
        public void Enrage(uint[] who);

        /// <summary>Host: sends the enemy hits summed since the last call. Once per enemy tick.</summary>
        public void FlushEnemyDamage();
        public void OnSpawnedEnemySpecialAttack(Enemy enemy, EnemySpecialAttack attack);

        public void PrepareForNextLevel();
        public bool IsLoadingNextLevel();
        public bool OnStartingToChargingPylon(uint pylonNetplayId);
        public bool OnStoppingChargingPylon(uint pylonNetplayId);

        /// <summary>A new round of pylons: whoever was in one that sank away never left it.</summary>
        public void ForgetPylonChargers();
        public void OnFinalBossOrbsSpawned(Orb orb);
        public void OnFinalBossOrbDestroyed(uint removed);
        public void OnSwarmEvent(TimelineEvent currentEvent);
        public void OnPlayerDied();
        public void OnRunStarted(RunConfig newRunConfig);
        public void OnTomeAdded(TomeInventory instance, TomeData tomeData, Il2CppSystem.Collections.Generic.List<StatModifier> upgradeOffer, ERarity rarity);
        public void OnLightningStrike(Enemy enemy, int bounces, DamageContainer dc, float bounceRange, float bounceProcCoefficient);
        public void OnTornadoesSpawned(int amount);
        public void OnStormStarted(DesertStorm instance);
        public void OnStormStopped();
        public void OnTumbleWeedSpawned(InteractableTumbleWeed instance);
        public void OnTumbleWeedDespawned(InteractableTumbleWeed instance);
        public void OnInteractableFightEnemySpawned(InteractableCharacterFight instance);

        /// <summary>Host: false if the character's enemy is there already. Two players at once are still one fight.</summary>
        public bool TryStartFight(InteractableCharacterFight instance);
        public void OnWantToStartFollowingPickup(Pickup instance);
        public void SendPickupFollowingPlayer(uint ownerId, uint pickupId);
        public void OnItemAdded(EItem item);
        public void OnItemRemoved(EItem item);
        public void OnWeaponToggled(WeaponInventory instance, EWeapon eWeapon, bool enable);
        public void OnSpawnedObjectInCrypt(GameObject obj);
        public bool OnStartingToChargingLamp(uint value);
        public bool OnStoppingChargingLamp(uint value);
        public void OnTimerStarted();
        public void OnHatChanged(EHat eHat);
        public void OnRespawn(uint ownerId, Vector3 position);
        public bool IsSharedExperienceEnabled();
        public void PlayerXpAddXp(int xp, int amount, float leftOverXp);
        public void RewardFinished();

        /// <summary>Breaks a stuck shared-experience barrier.</summary>
        public void ForceCloseEncounter(string reason);

        /// <summary>OB-6. Host: broadcast that this shrine completed.</summary>
        public void OnChargeShrineCompleted(ChargeShrine shrine);

        /// <summary>OB-6. Client: our bar filled first; ask the host to complete this shrine.</summary>
        public void RequestChargeShrineCompletion(ChargeShrine shrine);
        public void OnChangeGold(int amount);
        void ApplyHeldBack();
    }
    internal class SynchronizationService : ISynchronizationService
    {
        // The transport seam, not the LiteNetLib class: a Steam session must not send via LiteNetLib.
        private readonly INetTransport udpClientService;
        private readonly IStateBroadcastService stateBroadcastService;
        private readonly IPlayerManagerService playerManagerService;
        private readonly IProjectileManagerService projectileManagerService;
        private readonly IEnemyManagerService enemyManagerService;
        private readonly IPickupManagerService pickupManagerService;
        private readonly IChestManagerService chestManagerService;
        private readonly ISpawnedObjectManagerService spawnedObjectManagerService;
        private readonly IFinalBossOrbManagerService finalBossOrbManagerService;
        private readonly IGameBalanceService gameBalanceService;
        private readonly IEncounterService encounterService;
        private readonly IReadinessService readinessService;
        private readonly ILobbyViewService lobbyViewService;
        private readonly ITrackerService trackerService;
        private readonly ILobbySettingsService lobbySettingsService;
        private readonly IEndlessRunService endlessRunService;
        private readonly ManualLogSource logger;
        private readonly ConcurrentBag<SpawnedObject> toSpawns = [];
        private readonly ConcurrentBag<SpawnedObjectInCrypt> toUpdate = [];

        /// <summary>Retry passes per unmatched host crypt object; past the cap it is not coming.</summary>
        private readonly Dictionary<uint, int> cryptUpdateAttempts = [];
        private const int MAX_CRYPT_UPDATE_ATTEMPTS = 20;

        /// <summary>Retry passes per unspawned host object. Counted only while Started, so a merely late prefab is not dropped.</summary>
        private readonly Dictionary<uint, int> spawnAttempts = [];
        private const int MAX_SPAWN_ATTEMPTS = 20;
        private readonly ConcurrentQueue<SpawnedEnemy> pendingEnemySpawns = new();
        private readonly HashSet<uint> enemiesDiedBeforeSpawn = [];

        // Host only. Hits applied this enemy tick, summed per enemy, attacker, source and flags, sent batched.
        private readonly EnemyDamageAggregator enemyDamageAggregator = new();
        private readonly Action<EnemyDamagedBatch> sendEnemyDamagedToClients;

        private readonly Dictionary<EEnemy, Material> clonedExtraEnemyMaterials = [];
        private Coroutine newObjectToSpawnRoutine;
        private Coroutine pendingEnemySpawnRoutine;
        private Coroutine readyRetryRoutine;

        /// <summary>Invalidates a retry routine left over from a previous round. See <see cref="ClientReadyRoutine"/>.</summary>
        private int readyGeneration;

        /// <summary>Round the host acknowledged us for, or 0. Unlike replicated <c>IsReady</c>, cannot be stale from the previous round.</summary>
        private uint acknowledgedRoundId;

        /// <summary>Lobby-ready defect A. See <see cref="ClientReadyRoutine"/>.</summary>
        private const float ReadyRetrySeconds = Tunables.READY_RETRY_SECONDS;

        /// <summary>~30 s of re-reporting, then it gives up and says who.</summary>
        private const int MAX_ENEMY_SPAWNS_PER_FRAME = Tunables.MAX_ENEMY_SPAWNS_PER_FRAME;
        private readonly ConcurrentDictionary<uint, ICollection<uint>> shrineChargingPlayers = new();

        /// <summary>Guards <see cref="OnBossDefeated"/> against its two call sites both firing.</summary>
        private bool hasHandledBossDefeatedThisStage = false;
        private readonly ConcurrentDictionary<uint, ICollection<uint>> pylonChargingPlayers = new();
        private readonly ConcurrentDictionary<uint, ICollection<uint>> lampsChargingPlayers = [];
        private readonly List<GameObject> specificDesertGraves = [];
        private InteractableCoffin currentCoffin = null;
        /// <summary>The newest crypt's exit. By id alone a guest could hold the exit of the crypt before it.</summary>
        private uint cryptExitId;

        private CancellationTokenSource cancellationTokenSource = new();
        private CancellationToken cancellationToken = default;

        private State currentState = State.None;

        public SynchronizationService(
            IPlayerManagerService playerManagerService,
            IEnemyManagerService enemyManagerService,
            ManualLogSource logger,
            INetTransport udpClientService,
            IStateBroadcastService stateBroadcastService,
            IProjectileManagerService projectileManagerService,
            IPickupManagerService pickupManagerService,
            IChestManagerService chestManagerService,
            ISpawnedObjectManagerService spawnedObjectManagerService,
            IFinalBossOrbManagerService finalBossOrbManagerService,
            IGameBalanceService gameBalanceService,
            IEncounterService encounterService,
            IReadinessService readinessService,
            ILobbyViewService lobbyViewService,
            ITrackerService trackerService,
            ILobbySettingsService lobbySettingsService,
            IEndlessRunService endlessRunService
            )
        {
            this.lobbySettingsService = lobbySettingsService;
            this.endlessRunService = endlessRunService;
            this.playerManagerService = playerManagerService;
            this.enemyManagerService = enemyManagerService;
            this.projectileManagerService = projectileManagerService;
            this.pickupManagerService = pickupManagerService;
            this.chestManagerService = chestManagerService;
            this.spawnedObjectManagerService = spawnedObjectManagerService;
            this.finalBossOrbManagerService = finalBossOrbManagerService;
            this.gameBalanceService = gameBalanceService;
            this.encounterService = encounterService;
            this.readinessService = readinessService;
            this.lobbyViewService = lobbyViewService;
            this.trackerService = trackerService;
            this.logger = logger;

            // Cached so a flush does not allocate a delegate per tick.
            sendEnemyDamagedToClients = SendEnemyDamagedBatch;

            EventManager.SubscribeSpawnedObjectsEvents(OnNewObjectToSpawn);
            EventManager.SubscribePlayerUpdatesEvents(OnPlayerUpdate);
            EventManager.SubscribeSpawnedEnemyEvents(OnReceivedSpawnedEnemy);
            EventManager.SubscribeEnemyMaxHpScaledEvents(OnReceivedEnemyMaxHpScaled);
            EventManager.SubscribeSelectedCharacterEvents(OnReceivedSelectedCharacter);
            EventManager.SubscribeEnemiesUpdateEvents(OnReceivedEnemiesUpdate);
            EventManager.SubscribeEnemyDiedEvents(OnReceivedEnemyDied);
            EventManager.SubscribeSpawnedProjectileEvents(OnReceivedSpawnedProjectile);
            EventManager.SubscribeProjectileDoneEvents(OnReceivedProjectileDone);
            EventManager.SubscribeSpawnedPickupOrbEvents(OnReceivedSpawnedOrbPickup);
            EventManager.SubscribeSpawnedPickupEvents(OnReceivedSpawnedPickup);
            EventManager.SubscribePickupAppliedEvents(OnReceivedPickupApplied);
            EventManager.SubscribePickupFollowingPlayerEvents(OnReceivedPickupFollowingPlayer);
            EventManager.SubscribeSpawnedChestEvents(OnReceivedSpawnedChest);
            EventManager.SubscribeChestOpenedEvents(OnReceivedChestOpened);
            EventManager.SubscribeWeaponAddedEvents(OnReceivedWeaponAdded);
            EventManager.SubscribeInteractableUsedEvents(OnReceivedInteractableUsed);
            EventManager.SubscribeStartingChargingShrineEvents(OnReceivedStartingToChargingShrine);
            EventManager.SubscribeStoppingChargingShrineEvents(OnReceivedStoppingChargingShrine);
            EventManager.SubscribeEnemyExploderEvents(OnReceivedEnemyExploder);
            EventManager.SubscribeEnemyDamagedEvents(OnReceivedEnemyDamaged);
            EventManager.SubscribeEnemyDamagedBatchEvents(OnReceivedEnemyDamagedBatch);
            EventManager.SubscribeSpawnedEnemySpecialAttackEvents(OnReceivedSpawnedEnemySpecialAttack);
            EventManager.SubscribeStartingChargingPylonEvents(OnReceivedStartingToChargingPylon);
            EventManager.SubscribeStoppingChargingPylonEvents(OnReceivedStoppingChargingPylon);
            EventManager.SubscribeFinalBossOrbSpawnedEvents(OnReceivedFinalBossOrbsSpawned);
            EventManager.SubscribeFinalBossOrbsUpdateEvents(OnReceivedFinalBossOrbsUpdate);
            EventManager.SubscribeFinalBossOrbDestroyedEvents(OnReceivedFinalBossOrbDestroyed);
            EventManager.SubscribeStartedSwarmEventEvents(OnReceivedSwarmEvent);
            EventManager.SubscribeGameOverEvents(OnReceivedGameOver);
            EventManager.SubscribePlayerDiedEvents(OnReceivedPlayerDied);
            EventManager.SubscribeRetargetedEnemiesEvents(OnReceivedRetargetedEnemies);
            EventManager.SubscribeRunStartedEvents(OnReceivedRunStarted);
            EventManager.SubscribePlayerDisconnectedEvents(OnReceivedPlayerDisconnected);
            EventManager.SubscribeProjectilesUpdateEvents(OnReceivedProjectilesUpdate);
            EventManager.SubscribeTomeAddedEvents(OnReceivedTomeAdded);
            EventManager.SubscribeLightningStrikeEvents(OnReceivedLightningStrike);
            EventManager.SubscribeTornadoesSpawnedEvents(OnReceivedTornadoesSpawned);
            EventManager.SubscribeStormStartedEvents(OnReceivedStormStarted);
            EventManager.SubscribeStormStoppedEvents(OnReceivedStormStopped);
            EventManager.SubscribeTumbleWeedSpawnedEvents(OnReceivedTumbleWeedSpawned);
            EventManager.SubscribeTumbleWeedsUpdateEvents(OnReceivedTumbleWeedsUpdate);
            EventManager.SubscribeTumbleWeedDespawnedEvents(OnReceivedTumbleWeedDespawned);
            EventManager.SubscribeInteractableCharacterFightEnemySpawnedEvents(OnReceivedInteractableFightEnemySpawned);
            EventManager.SubscribeWantToStartFollowingPickupEvents(OnReceivedWantToStartFollowingPickup);
            EventManager.SubscribeItemAddedEvents(OnReceivedItemAdded);
            EventManager.SubscribeItemRemovedEvents(OnReceivedItemRemoved);
            EventManager.SubscribeAttackAimedEvents(Patches.ConstantAttacks.AimSync.OnReceived);
            EventManager.SubscribeWeaponToggledEvents(OnReceivedWeaponToggled);
            EventManager.SubscribeSpawnedObjectInCryptEvents(OnReceivedSpawnedObjectInCrypt);
            EventManager.SubscribeStartingChargingLampEvents(OnReceivedStartingToChargingLamp);
            EventManager.SubscribeStoppingChargingLampEvents(OnReceivedStoppingChargingLamp);
            EventManager.SubscribeRunClockEvents(OnReceivedRunClock);
            EventManager.SubscribeTimerStartedEvents(OnReceivedTimerStarted);
            EventManager.SubscribeHatChangedEvents(OnReceivedHatChanged);
            EventManager.SubscribeSpawnedReviverEvents(OnReceivedSpawnedReviver);
            EventManager.SubscribePlayerRespawnedEvents(OnReceivedPlayerRespawned);
            EventManager.SubscribeAddXpEvents(OnReceivedAddXp);
            EventManager.SubscribeCloseEncounterStampedEvents(OnReceivedCloseEncounterStamped);
            EventManager.SubscribeReadinessRoundStartedEvents(OnReceivedReadinessRoundStarted);
            EventManager.SubscribeReadinessRoundReAskEvents(BroadcastReadinessRound);
            EventManager.SubscribeReleaseBarrierEvents(ReleaseBarrier);
            EventManager.SubscribePlayerSuspendedEvents((_, _) => ReleaseIfEveryoneChose());
            EventManager.SubscribeGoldChangedEvents(OnReceivedChangeGold);
            EventManager.SubscribeChargeShrineCompletedEvents(OnReceivedChargeShrineCompleted);
            EventManager.SubscribeShrineChargersChangedEvents(OnReceivedShrineChargersChanged);
            EventManager.SubscribeMineExplodedEvents(Patches.Projectiles.ProjectileMinesPatches.OnReceivedMineExploded);
            EventManager.SubscribeFlaskExplodedEvents(Patches.Projectiles.ProjectilePoisonFlaskPatches.OnReceivedFlaskExploded);
            EventManager.SubscribeEnemyHitEffectsEvents(WeaponHitSparks.OnReceived);
            EventManager.SubscribeItemVisualEffectsEvents(ItemVisualSync.OnReceived);

            cancellationToken = cancellationTokenSource.Token;
            this.udpClientService = udpClientService;
            this.stateBroadcastService = stateBroadcastService;
        }

        public bool IsLoading()
        {
            return currentState == State.Loading;
        }

        public bool IsLobbyReady()
        {
            var host = playerManagerService.GetHost();
            if (host == null)
            {
                logger.LogWarning("No host found when checking if lobby is ready.");
                return false;
            }

            // No minimum of two: whoever is left when the others have gone still gets the next stage.
            // Defects B/C: the host reads the barrier, not the replicated IsReady flag, which gets overwritten.
            if (IsServerMode() ?? false)
            {
                return readinessService.AreAllParticipantsReady() && udpClientService.HasAllPeersConnected();
            }

            // The team is in the middle of this stage and waits for nobody. But the map has to stand.
            if (RunReturn.IsReturning)
            {
                return EnemyManager.Instance?.summonerController?.timeline != null;
            }

            // Defect C: replicated IsReady can be last round's, so a client also needs the host's ack for this round.
            return readinessService.HasStamp
                && acknowledgedRoundId == readinessService.RoundId
                && playerManagerService.GetAllPlayers().All(p => p.IsReady)
                && udpClientService.HasAllPeersConnected();
        }

        public bool? IsServerMode()
        {
            return udpClientService.IsHost();
        }

        public void Reset()
        {
            currentState = State.None;
            lobbySettingsService.Reset();
            endlessRunService.Reset();
#if DEBUG
            Helpers.TestLoadout.Reset();
#endif
            DesyncDetectorService.ClearEnemyDiedReceived();
            pendingSharedXp = 0;
            pendingSharedGold = 0;
            forAvatars.Clear();
            toSpawns.Clear();
            toUpdate.Clear();
            cryptUpdateAttempts.Clear();
            spawnAttempts.Clear();

            shrineChargingPlayers.Clear();
            pylonChargingPlayers.Clear();
            lampsChargingPlayers.Clear();

            // OB-9: leak only; enemy ids are never reused.
            pendingRescaledHp.Clear();

            enemyDamageAggregator.Clear();

            // Left latched, the next session's first portal would never open.
            hasHandledBossDefeatedThisStage = false;

            // The generation bump is what reliably stops the retry routine; Stop() alone can race it.
            readyGeneration++;
            CoroutineRunner.Instance.Stop(readyRetryRoutine);
            readyRetryRoutine = null;
            readinessService.ResetSession();

            lobbyViewService.ResetReadyState();

            encounterService.ClearClosedEncounters();

            // SE-5: round state is per run; teardown is the only place it is dropped.
            encounterService.ResetSession();
            Patches.PlayerHealthPatches.IsLocalPlayerDown = false;
            EncounterWindowPatches.Reset();
            TeamVote.Stop();
            BigBonk.StopCall();
            TeammateLook.Reset();
            Patches.ConstantAttacks.AimSync.Reset();

            cancellationTokenSource.Cancel();
            cancellationTokenSource = new CancellationTokenSource();
            cancellationToken = cancellationTokenSource.Token;
            PrepareForNextLevel();
            playerManagerService.Reset();

            Plugin.Instance.HasDungeonTimerStarted = false;
        }

        public void OnSpawnedObject(GameObject obj)
        {
            if (GameManager.Instance == null || GameManager.Instance.player == null)
            {
                return; //Game not started yet, ignore menu interactables !
            }
            var id = spawnedObjectManagerService.AddSpawnedObject(obj);
            SendSpawnedObject(id, obj);
        }

        public void OnNewObjectToSpawn(SpawnedObject toSpawn)
        {
            toSpawns.Add(toSpawn);
        }

        public void OnPlayerUpdate(PlayerUpdate playerUpdate)
        {
            if (currentState < State.Started)
            {
                return;
            }

            if (playerUpdate == null)
            {
                logger.LogWarning("Received null PlayerUpdate.");
                return;
            }

            if (playerUpdate.ConnectionId == playerManagerService.GetLocalPlayer().ConnectionId) // Ignore updates for local player
            {
                return;
            }

            // Spawn a missing avatar here; otherwise a peer that missed the lobby-ready spawn stays invisible.
            var netplayer = playerManagerService.EnsureNetPlayerSpawned(playerUpdate.ConnectionId);

            if (netplayer == null)
            {
                // Unknown peer. GetPlayer already logs (throttled); don't log at 60 Hz here.
                return;
            }

            netplayer.AddUpdate(playerUpdate);

            netplayer.Inventory.playerHealth.hp = (int)playerUpdate.Hp;
            netplayer.Inventory.playerHealth.maxHp = (int)playerUpdate.MaxHp;
            //netplayer.Inventory.playerXp.xp = (int)playerUpdate.Xp;
            netplayer.Inventory.playerHealth.shield = (int)playerUpdate.Shield;
            netplayer.Inventory.playerHealth.maxShield = (int)playerUpdate.MaxShield;

            Plugin.Instance.NetPlayersDisplayer.OnUpdate(playerUpdate);
        }

        private void OnReceivedProjectilesUpdate(IEnumerable<Projectile> projectiles)
        {
            if (currentState < State.Started)
            {
                return;
            }

            if (projectiles == null)
            {
                return;
            }

            var now = Time.timeAsDouble;
            var projectileSnapshots = new List<ProjectileSnapshot>();
            foreach (var proj in projectiles)
            {
                var (position, rotation) = (Quantizer.Dequantize(proj.Position), Quantizer.Dequantize(proj.FordwardVector));
                ReceivedProjectileDiagnostics.Snapshot(proj.Id, position, rotation);
                projectileSnapshots.Add(new ProjectileSnapshot { Timestamp = now, Id = proj.Id, Position = position, Rotation = rotation });
            }

            projectileManagerService.UpdateProjectileSnapshots(projectileSnapshots);
        }

        private bool SpawnObject(SpawnedObject toSpawn)
        {
            var prefab = Plugin.Instance.GetPrefab(toSpawn.PrefabName);
            if (prefab == null)
            {
                return false;
            }

            // Inactive so Awake (which can cache transforms) runs after the position is set. P0-6: restored in finally.
            var prefabWasActive = prefab.activeSelf;
            GameObject spawned;

            try
            {
                prefab.SetActive(false);
                spawned = HandleSpawn(prefab);
            }
            finally
            {
                prefab.SetActive(prefabWasActive);
            }

            if (spawned == null)
            {
                logger.LogWarning($"Failed to instantiate prefab: {toSpawn.PrefabName}");
                return false;
            }

            spawned.transform.position = toSpawn.Position.ToUnityVector3();
            spawned.transform.rotation = toSpawn.Rotation.ToUnityQuaternion();
            spawned.transform.localScale = toSpawn.Scale.ToUnityVector3();

            // Before the GetComponentInChildren lookups below, which skip inactive hierarchies.
            if (prefabWasActive && !IsDeferredRevealSpawn(toSpawn.PrefabName))
            {
                spawned.SetActive(true);
            }

            spawnedObjectManagerService.SetSpawnedObject(toSpawn.Id, spawned);

            if (toSpawn.SpecificData != null && toSpawn.SpecificData.ShadyGuyRarity >= 0)
            {
                var shadyGuy = spawned.GetComponentInChildren<InteractableShadyGuy>();
                if (shadyGuy != null)
                {
                    DynamicData.For(shadyGuy).Set("rarity", (EItemRarity)toSpawn.SpecificData.ShadyGuyRarity);
                }

                var microWave = spawned.GetComponentInChildren<InteractableMicrowave>();
                if (microWave != null)
                {
                    DynamicData.For(microWave).Set("rarity", (EItemRarity)toSpawn.SpecificData.ShadyGuyRarity);
                }
            }

            DynamicData.For(spawned).Set("netplayId", toSpawn.Id);
            return true;
        }

        /// <summary>What stands where in the crypt. Made once for all the objects that arrived together: a search through every piece for each
        /// of them stopped the game for a moment.</summary>
        private static Dictionary<(int, int, int), GameObject> CryptObjectsByPosition()
        {
            var found = new Dictionary<(int, int, int), GameObject>();
            var rsg = RsgController.Instance;
            if (rsg == null || rsg.allPieces == null)
            {
                return found;
            }

            foreach (var piece in rsg.allPieces)
            {
                if (piece == null || piece.children == null)
                {
                    continue;
                }

                foreach (var child in Il2CppFindHelper.RuntimeGetComponentsInChildren<Transform>(piece.children))
                {
                    if (!Patches.MapGeneration.RsgControllerGenerateMapPatches.IsShared(child.name))
                    {
                        continue; // something else may stand on the same spot
                    }

                    var at = Quantizer.Quantize(child.position);
                    found.TryAdd((at.QuantizedX, at.QuantizedY, at.QuantizedZ), child.gameObject);
                }
            }

            return found;
        }

        /// <summary>False to retry. Must not throw: a throw kills <see cref="NewObjectToSpawnRoutine"/>.</summary>
        private bool UpdateObject(SpawnedObjectInCrypt toUpdate, ref Dictionary<(int, int, int), GameObject> inCrypt)
        {
            var rsg = RsgController.Instance;
            if (rsg == null || rsg.allPieces == null)
            {
                return true;
            }

            if (toUpdate.IsCryptLeave)
            {
                if (rsg.rsgEnd == null)
                {
                    return true;
                }

                spawnedObjectManagerService.SetSpawnedObject(toUpdate.NetplayId, rsg.rsgEnd.gameObject);
                DynamicData.For(rsg.rsgEnd.gameObject).Set("netplayId", toUpdate.NetplayId);
                return true;
            }

            inCrypt ??= CryptObjectsByPosition();
            var position = toUpdate.Position;
            if (!inCrypt.TryGetValue((position.QuantizedX, position.QuantizedY, position.QuantizedZ), out var found) || found == null)
            {
                return false;
            }

            spawnedObjectManagerService.SetSpawnedObject(toUpdate.NetplayId, found);
            DynamicData.For(found).Set("netplayId", toUpdate.NetplayId);
            return true;
        }

        /// <summary>Desert-grave chain objects, left inactive for the grave sequence to reveal.</summary>
        private static bool IsDeferredRevealSpawn(string prefabName)
        {
            return prefabName != null
                && (prefabName.Contains("DesertGrave") || prefabName.Contains("SkeletonKingStatue"));
        }

        private GameObject HandleSpawn(GameObject toSpawn)
        {
            if (!IsDeferredRevealSpawn(toSpawn.name))
            {
                return GameObject.Instantiate(toSpawn);
            }

            if (toSpawn.name == "SkeletonKingStatue")
            {
                var skeletonKingStatue = GameObject.Instantiate(toSpawn);
                specificDesertGraves.Add(skeletonKingStatue);
                skeletonKingStatue.gameObject.SetActive(false);
                return skeletonKingStatue;
            }

            if (toSpawn.name.EndsWith("4"))
            {
                var skeletonKingStatue = FindGrave("SkeletonKingStatue");
                if (skeletonKingStatue != null)
                {
                    var desertGrave4 = GameObject.Instantiate(toSpawn);
                    desertGrave4.GetComponent<InteractableDesertGrave>().nextShrine = skeletonKingStatue.GetComponent<ShrineSpawnAnimation>();
                    specificDesertGraves.Add(desertGrave4);
                    desertGrave4.gameObject.SetActive(false);
                    return desertGrave4;
                }

                return null;
            }

            if (toSpawn.name.EndsWith("3"))
            {
                var desertGrave4 = FindGrave("DesertGrave4");
                if (desertGrave4 != null)
                {
                    var desertGrave3 = GameObject.Instantiate(toSpawn);
                    desertGrave3.GetComponent<InteractableDesertGrave>().nextShrine = desertGrave4.GetComponent<ShrineSpawnAnimation>();
                    specificDesertGraves.Add(desertGrave3);
                    desertGrave3.gameObject.SetActive(false);
                    return desertGrave3;
                }
                return null;
            }

            if (toSpawn.name.EndsWith("2"))
            {
                var desertGrave3 = FindGrave("DesertGrave3");
                if (desertGrave3 != null)
                {
                    var desertGrave2 = GameObject.Instantiate(toSpawn);
                    desertGrave2.GetComponent<InteractableDesertGrave>().nextShrine = desertGrave3.GetComponent<ShrineSpawnAnimation>();
                    specificDesertGraves.Add(desertGrave2);
                    desertGrave2.gameObject.SetActive(false);
                    return desertGrave2;
                }
                return null;
            }

            if (toSpawn.name.EndsWith("1"))
            {
                var desertGrave2 = FindGrave("DesertGrave2");
                if (desertGrave2 != null)
                {
                    var desertGrave1 = GameObject.Instantiate(toSpawn);
                    desertGrave1.GetComponent<InteractableDesertGrave>().nextShrine = desertGrave2.GetComponent<ShrineSpawnAnimation>();
                    specificDesertGraves.Add(desertGrave1);
                    return desertGrave1;
                }
                return null;
            }

            return null;
        }

        /// <summary>A used one is gone, and only asking for its name would throw.</summary>
        private GameObject FindGrave(string name) => specificDesertGraves.Find(g => g != null && g.name.Contains(name));

        public void StartGame()
        {
            if (currentState >= State.Started)
            {
                logger.LogWarning("Game has already started.");
                return;
            }

            currentState = State.Started;
            EventManager.OnGameStarted();

            // Now it can be seen for certain.
            var me = playerManagerService.GetLocalPlayer();
            if (me != null)
            {
                var worn = Skins.Mine((ECharacter)me.Character);
                logger.LogInfo($"[skin] wearing '{worn}', the team was told '{me.Skin}'.");
                if (worn.Length > 0 && worn != me.Skin)
                {
                    OnSelectedCharacter();
                }
            }

#if DEBUG
            // OB-45 test loadout. After Started, so the item-add postfix replicates each item.
            Helpers.TestLoadout.GrantOnce();

            // The lobby is closed once a run starts; stop test bots joining from the room-code file.
            if (IsServerMode() ?? false)
            {
                BotRoomCodeFile.Delete();
            }
#endif

            var pause = UiManager.Instance.pause; //Disable restart buttons in pause menu
            var buttons = Il2CppFindHelper.RuntimeGetComponentsInChildren<MyButton>(pause);
            foreach (var button in buttons)
            {
                if (button.name == "B_Restart") //If one day we want to disable setting : button.name == "B_Settings" 
                {
                    button.state = MyButton.EButtonState.Inactive;
                    button.RefreshState();
                }
            }

#if DEBUG
            logger.LogInfo($"[orbs] A new pickup manager: layer {PickupManager.Instance.whatIsPickups.value}, at most {PickupManager.Instance.xpList.maxObjects}.");
#endif
            PickupManager.Instance.xpList.maxObjects = 1_000_000;
            PickupManager.Instance.goldList.maxObjects = 1_000_000; // see StackOrbs
            if (IsServerMode() == false)
            {
                PickupManager.Instance.whatIsPickups = 0; // finds no neighbour to add to: the host says which orbs become one
            }

            foreach (var netPlayer in playerManagerService.GetAllPlayersExceptLocal())
            {
                ShowTeammate(netPlayer);
            }

            gameBalanceService.Initialize();
            ChallengeStats.Check();

            Plugin.Instance.PreventDeath();
        }

        /// <summary>Card, avatar and the arrow on the map.</summary>
        private void ShowTeammate(Player netPlayer)
        {
            Plugin.Instance.NetPlayersDisplayer.AddPlayer(netPlayer);
            var spawnedPlayer = playerManagerService.EnsureNetPlayerSpawned(netPlayer.ConnectionId);

            // Both null checks are needed: a throw here kills StartGame and WaitForLobbyReady.
            if (spawnedPlayer == null)
            {
                logger.LogWarning(
                    $"[netplayer] {netPlayer.ConnectionId} is in the roster but has no avatar, so "
                    + "it gets no minimap arrow. EnsureNetPlayerSpawned refused to build one - "
                    + "look for its reason above this line.");
                return;
            }

            if (spawnedPlayer.Model == null)
            {
                logger.LogWarning(
                    $"[netplayer] {netPlayer.ConnectionId} has an avatar but no model, so it gets "
                    + "no minimap arrow and will be invisible. Initialize did not build one.");
                return;
            }

            GameManager.Instance.player.minimapCamera.GetComponent<MinimapCamera>().AddArrow(spawnedPlayer.Model.transform, PlayerColours.Of(netPlayer.ConnectionId));
        }

        private void SendSpawnedObject(uint netplayId, GameObject obj)
        {
            DynamicData.For(obj).Set("netplayId", netplayId);

            var characterFight = obj.GetComponentInChildren<InteractableCharacterFight>();
            if (characterFight != null)
            {
                DynamicData.For(characterFight.gameObject).Set("netplayId", netplayId);
            }

            var shadyGuy = obj.GetComponentInChildren<InteractableShadyGuy>();
            EItemRarity? rarity = null;
            if (shadyGuy != null)
            {
                rarity = shadyGuy.rarity;
            }

            var microWave = obj.GetComponentInChildren<InteractableMicrowave>();
            if (microWave != null)
            {
                rarity = microWave.rarity;
            }

            var prefabName = obj.name.Split('(').FirstOrDefault();

            IGameNetworkMessage message = new SpawnedObject
            {
                Id = netplayId,
                PrefabName = prefabName,
                Position = obj.transform.position.ToNumericsVector3(),
                Rotation = obj.transform.rotation.ToNumericsQuaternion(),
                Scale = obj.transform.localScale.ToNumericsVector3(),
                SpecificData = new Specific
                {
                    ShadyGuyRarity = rarity.HasValue ? (int)rarity.Value : -1
                }
            };

            udpClientService.SendToAllClients(message, NetDelivery.ReliableUnordered);

        }

        public void TransitionToState(GameEvent gameEvent)
        {
            switch (gameEvent)
            {
                case GameEvent.Loading:
#if DEBUG
                    logger.LogInfo($"[orbs] The game's limits: {PickupManager.maxXpObjects} XP, {PickupManager.maxGoldObjects} gold.");
#endif
                    PickupManager.maxXpObjects = 10000;
                    PickupManager.maxGoldObjects = 10000;
                    PickupManager.maxPowerupsOnMap = 1000;

                    currentState = State.Loading;
                    break;
                case GameEvent.Ready:
                    if (currentState == State.Ready)
                    {
                        logger.LogWarning("Client is already in Ready state.");
                        break;
                    }
                    currentState = State.Ready;

                    Plugin.Instance.HasDungeonTimerStarted = false;

                    var isServer = IsServerMode() ?? false;
                    Player player = isServer ? playerManagerService.GetHost() : playerManagerService.GetLocalPlayer();

                    logger.LogInfo($"Players in lobby: {string.Join(", ", playerManagerService.GetAllPlayers().Select(p => p.ConnectionId.ToString()))}");

                    if (player == null)
                    {
                        logger.LogWarning("no player not found when transitioning to Ready state.");
                        break;
                    }

                    if (isServer)
                    {
                        // Host only: ClientReadyRoutine reads a client's IsReady as the host's ack.
                        player.IsReady = true;
                        playerManagerService.UpdatePlayer(player);

                        // Participants captured once; a live count moves under the barrier (cf. SE-6).
                        var participants = playerManagerService.GetAllPlayers().Select(p => p.ConnectionId).ToList();
                        var stamp = readinessService.OpenRound(participants);

                        readinessService.TryMarkReady(player.ConnectionId, stamp.SessionId, stamp.RoundId);

                        BroadcastReadinessRound();
                    }
                    else
                    {
                        HandleGameEvent(gameEvent);
                    }

                    break;
                case GameEvent.Start:
                    if (currentState < State.Ready)
                    {
                        logger.LogWarning("Cannot start game when not in Ready state.");
                        break;
                    }
                    if (!IsLobbyReady())
                    {
                        logger.LogWarning("Cannot start game when lobby is not ready.");
                        break;
                    }

                    playerManagerService.SpawnPlayers();

                    StartGame();
                    InteractableReviver.StartStage();

                    if (IsServerMode() == false)
                    {
                        CoroutineRunner.Instance.Stop(newObjectToSpawnRoutine);
                        newObjectToSpawnRoutine = CoroutineRunner.Instance.Run(NewObjectToSpawnRoutine());

                        CoroutineRunner.Instance.Stop(pendingEnemySpawnRoutine);
                        pendingEnemySpawnRoutine = CoroutineRunner.Instance.Run(PendingEnemySpawnRoutine());

                        EnemyManager.Instance.summonerController.timeline.events.Clear(); //Remove all timelines events from client, will be handled by server
                        if (RunReturn.IsReturning)
                        {
                            RunReturn.OnMapLoaded();
                        }
                    }
                    else
                    {
                        RunReturn.OnStageStarted();
                    }

                    break;
                case GameEvent.PortalOpened:
                    currentState = State.LoadingNextLevel;

                    QuestBook.OnStageLeft();
                    RunReturn.OnStageLeft();
                    TeamVote.Stop();
                    BigBonk.StopCall();
                    TeammateLook.Reset();
                    EncounterWindowPatches.BeforeNextLevel();

                    // Before ResetForNextLevel, so the previous round cannot read as satisfied mid-transition.
                    readinessService.CloseRound();

                    playerManagerService.ResetForNextLevel();
                    PrepareForNextLevel();
                    Plugin.Instance.ClearPrefabs();
                    Plugin.Instance.RestoreDeath(false);

                    // OB-20: after RestoreDeath, which resets the spectator camera.
                    ReviveLocalPlayerIfDeadForNextLevel();

                    Protection.Stop();

                    EventManager.OnPortalOpened();

                    break;
                case GameEvent.FinalPortalOpened:
                    currentState = State.Endgame;
                    OwnRunFile.Delete();
                    RunReturn.OnRunOver();
                    QuestBook.OnStageLeft();
                    break;
                case GameEvent.GameOver:
                    currentState = State.GameOver;
                    OwnRunFile.Delete();
                    RunReturn.OnRunOver();
                    TeamVote.Stop();
                    BigBonk.StopCall();
                    TeamBreak.Reset();
                    EncounterWindowPatches.RunOver();
                    Patches.PlayerHealthPatches.StayDead();
                    Plugin.Instance.RestoreDeath(true);
                    break;
                default:
                    logger.LogWarning($"Unhandled client event: {gameEvent}");
                    break;
            }
        }

        public void PrepareForNextLevel()
        {
            // OB-40. Pooled enemies are reused by the next stage.
            Patches.Enemies.DebuffAttribution.Clear();
            DesyncDetectorService.ClearEnemyDiedReceived();

            encounterService.ClearClosedEncounters();

            hasHandledBossDefeatedThisStage = false;

            spawnedObjectManagerService.ResetForNextLevel();
            shrineChargingPlayers.Clear(); // their ids start over
            pylonChargingPlayers.Clear();
            lampsChargingPlayers.Clear();
            enemyManagerService.ResetForNextLevel();
            enemyDamageAggregator.Clear();
            projectileManagerService.ResetForNextLevel();
            pickupManagerService.ResetForNextLevel();
            chestManagerService.ResetForNextLevel();
            startedFights.Clear();
            specificDesertGraves.Clear();
            currentCoffin = null;
            cryptExitId = 0;

            pendingEnemySpawns.Clear();
            enemiesDiedBeforeSpawn.Clear();
            interpolatorOf.Clear();
            pendingRescaledHp.Clear();

            // Queued objects belong to the level they were sent in.
            while (toUpdate.TryTake(out _)) { }
            cryptUpdateAttempts.Clear();

            while (toSpawns.TryTake(out _)) { }
            usedTooEarly.Clear();
            usedUp.Clear();
            spawnAttempts.Clear();
            requestedShrineCompletions.Clear();
            Patches.Enemies.EnemyPatch.EnemiesDistanceThrottler.ClearAll();

            Plugin.Instance.NetPlayersDisplayer.ResetCards();
            Plugin.Instance.ClearMapEventsManager();
        }

        private void HandleGameEvent(GameEvent gameEvent)
        {
            switch (gameEvent)
            {
                case GameEvent.Ready when RunReturn.IsReturning:
                    break;
                case GameEvent.Ready:
                    CoroutineRunner.Instance.Stop(readyRetryRoutine);

                    // Diagnostic: if a round stalls and this line is missing, the routine never started.
                    logger.LogInfo($"[readiness] Starting the report routine (generation {readyGeneration + 1}).");
                    readyRetryRoutine = CoroutineRunner.Instance.Run(ClientReadyRoutine(++readyGeneration));
                    break;
                case GameEvent.Start:
                    break;
                default:
                    logger.LogWarning($"Unhandled game event: {gameEvent}");
                    break;
            }
        }
        /// <summary>Host. Resent when a report names the wrong round.</summary>
        private void BroadcastReadinessRound()
        {
            if (!(IsServerMode() ?? false) || !readinessService.HasStamp)
            {
                return;
            }

            var missing = readinessService.MissingParticipants();
            if (missing.Count > 0)
            {
                logger.LogInfo(
                    $"[readiness] Announcing round {readinessService.RoundId}; still waiting on " +
                    $"{missing.Count} peer(s): {string.Join(", ", missing)}.");
            }

            IGameNetworkMessage message = new ReadinessRoundStarted
            {
                SessionId = readinessService.SessionId,
                RoundId = readinessService.RoundId,
            };

            udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
        }

        /// <summary>Client. <see cref="ClientReadyRoutine"/> picks the stamp up, so arrival order does not matter (defect D).</summary>
        private void OnReceivedReadinessRoundStarted(ReadinessRoundStarted started)
        {
            if (readinessService.AdoptStamp(started.SessionId, started.RoundId))
            {
                logger.LogInfo($"[readiness] Adopted round {started.RoundId} (session {started.SessionId}).");
            }
        }

        /// <summary>
        /// Defect A: re-reports until the host's replicated <c>IsReady</c> acks it; the host can drop a reliable report (B, C).
        /// <b>UNVERIFIED</b> in-game.
        /// </summary>
        private IEnumerator ClientReadyRoutine(int generation)
        {
            var localPlayer = playerManagerService.GetLocalPlayer();
            if (localPlayer == null)
            {
                logger.LogWarning("[readiness] Cannot report: no local player.");
                yield break;
            }

            var connectionId = localPlayer.ConnectionId;

            // 0 = nothing reported yet; open round ids are never 0.
            uint reportedRoundId = 0;

            acknowledgedRoundId = 0;

            for (var attempt = 1; ; attempt++)
            {
                if (generation != readyGeneration || currentState != State.Ready)
                {
                    logger.LogInfo(
                        $"[readiness] Stopping the report routine before attempt {attempt}: " +
                        (generation != readyGeneration
                            ? $"generation {generation} superseded by {readyGeneration}."
                            : $"state is {currentState}, not Ready."));
                    yield break;
                }

                // No stamp yet: wait rather than send a report the host would reject.
                if (readinessService.HasStamp)
                {
                    IGameNetworkMessage message = new ClientReadyStamped
                    {
                        ConnectionId = connectionId,
                        SessionId = readinessService.SessionId,
                        RoundId = readinessService.RoundId,
                    };

                    udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);
                    reportedRoundId = readinessService.RoundId;

                    if (attempt == 1)
                    {
                        logger.LogInfo(
                            $"[readiness] Reported ready for round {readinessService.RoundId} " +
                            $"(session {readinessService.SessionId}).");
                    }

                    if (attempt > 1)
                    {
                        logger.LogInfo(
                            $"[readiness] Re-reporting for round {readinessService.RoundId} " +
                            $"(attempt {attempt}).");
                    }
                }
                else if (attempt > 1)
                {
                    logger.LogInfo($"[readiness] Still waiting for the host to name a round (attempt {attempt}).");
                }

                // WaitForSeconds stalls at timeScale 0; WaitForSecondsRealtime under IL2CPP is unverified.
                var waited = 0f;
                while (waited < ReadyRetrySeconds)
                {
                    yield return null;
                    waited += Time.unscaledDeltaTime;

                    if (generation != readyGeneration || currentState != State.Ready)
                    {
                        logger.LogInfo(
                            $"[readiness] Stopping the report routine while waiting on attempt {attempt}: " +
                            (generation != readyGeneration
                                ? $"generation {generation} superseded by {readyGeneration}."
                                : $"state is {currentState}, not Ready."));
                        yield break;
                    }

                    // Read fresh (the record is replaced wholesale). Defect C: IsReady may be last round's.
                    var acknowledged = playerManagerService.GetPlayer(connectionId);
                    if (acknowledged != null
                        && acknowledged.IsReady
                        && readinessService.HasStamp
                        && reportedRoundId == readinessService.RoundId)
                    {
                        acknowledgedRoundId = readinessService.RoundId;
                        logger.LogInfo(
                            $"[readiness] The host acknowledged round {readinessService.RoundId}; " +
                            "stopping the report routine.");
                        yield break;
                    }
                }
            }
        }

        private IEnumerator NewObjectToSpawnRoutine()
        {
            var token = cancellationToken;
            while (!token.IsCancellationRequested)
            {
                if (currentState == State.Started)
                {
                    var canSpawn = toSpawns.Count > 0;
                    var unspawnedYet = new List<SpawnedObject>();
                    while (canSpawn)
                    {
                        if (toSpawns.TryTake(out var toSpawn))
                        {
                            bool isDone;
                            try
                            {
                                isDone = SpawnObject(toSpawn);
                            }
                            catch (Exception ex)
                            {
                                logger.LogWarning($"Dropped {toSpawn.PrefabName} ({toSpawn.Id}), which could not be placed: {ex.Message}");
                                isDone = true; // the others still have to come
                            }

                            if (isDone)
                            {
                                spawnAttempts.Remove(toSpawn.Id);
                            }
                            else
                            {
                                spawnAttempts.TryGetValue(toSpawn.Id, out var attempts);
                                if (++attempts >= MAX_SPAWN_ATTEMPTS)
                                {
                                    spawnAttempts.Remove(toSpawn.Id);
                                    logger.LogInfo($"Gave up spawning {toSpawn.PrefabName} ({toSpawn.Id}) after {MAX_SPAWN_ATTEMPTS / 2} s; there is no such prefab here.");
                                }
                                else
                                {
                                    spawnAttempts[toSpawn.Id] = attempts;
                                    unspawnedYet.Add(toSpawn);
                                }
                            }
                        }
                        canSpawn = toSpawns.Count > 0;
                    }

                    foreach (var item in unspawnedYet) //Add back to retry later; logged once, when given up
                    {
                        toSpawns.Add(item);
                    }

                    var early = usedTooEarly.ToArray();
                    usedTooEarly.Clear();
                    foreach (var used in early)
                    {
                        try
                        {
                            OnReceivedInteractableUsed(used);
                        }
                        catch (Exception ex)
                        {
                            logger.LogWarning($"[interactable] {used.OwnerId}'s early interaction with {used.NetplayId} failed: {ex}"); // the rest of the map still has to come
                        }
                    }

                    var canUpdate = toUpdate.Count > 0;
                    var unupdatedYet = new List<SpawnedObjectInCrypt>();
                    Dictionary<(int, int, int), GameObject> inCrypt = null;
                    while (canUpdate)
                    {
                        if (toUpdate.TryTake(out var toUpd))
                        {
                            bool success;
                            try
                            {
                                success = UpdateObject(toUpd, ref inCrypt);
                            }
                            catch (Exception ex)
                            {
                                logger.LogWarning($"Dropped a crypt object update that failed: {ex.Message}");
                                success = true;
                            }

                            if (success)
                            {
                                cryptUpdateAttempts.Remove(toUpd.NetplayId);
                            }
                            else
                            {
                                cryptUpdateAttempts.TryGetValue(toUpd.NetplayId, out var attempts);
                                if (++attempts >= MAX_CRYPT_UPDATE_ATTEMPTS)
                                {
                                    cryptUpdateAttempts.Remove(toUpd.NetplayId);
                                    logger.LogInfo($"Gave up matching crypt object {toUpd.NetplayId} after {MAX_CRYPT_UPDATE_ATTEMPTS / 2} s; its crypt is not here.");
                                }
                                else
                                {
                                    cryptUpdateAttempts[toUpd.NetplayId] = attempts;
                                    unupdatedYet.Add(toUpd);
                                }
                            }
                        }
                        canUpdate = toUpdate.Count > 0;
                    }

                    foreach (var item in unupdatedYet) //Add back to retry later; logged once, when given up
                    {
                        toUpdate.Add(item);
                    }
                }

                yield return new WaitForSeconds(0.5f);
            }
        }

        public bool HasNetplaySessionStarted()
        {
            return currentState == State.Started;
        }

        public bool IsInLobby => currentState == State.None;

        public bool HasRunEnded() => currentState is State.GameOver or State.Endgame;

        public bool HasNetplaySessionInitialized()
        {
            return Plugin.Instance.NetworkHandler.HasSession;
        }

        public void OnSpawnedEnemy(Enemy enemy, EEnemy enemyName, Vector3 position, int waveNumber, bool forceSpawn, EEnemyFlag flag, bool canBeElite, float extraSizeMultiplier)
        {
            if (enemy == null)
            {
                logger.LogWarning("Enemy is null ?? when processing OnSpawnedEnemy.");
                return;
            }

            var dynEnemy = DynamicData.For(enemy);
            var targetId = dynEnemy.Get<uint?>("targetId");

            if (!targetId.HasValue)
            {
                logger.LogWarning("Enemy targetId not found in DynamicData when processing OnSpawnedEnemy.");
                EnemyManager.Instance.RemoveEnemy(enemy);
                return;
            }

            var netplayId = enemyManagerService.AddSpawnedEnemy(enemy);

            IGameNetworkMessage message = new SpawnedEnemy
            {
                Flag = enemy.IsElite() ? (int)EEnemyFlag.Elite : (int)flag,
                Id = netplayId,
                TargetId = targetId.Value,
                Name = (int)enemyName,
                ShouldForce = forceSpawn,
                Position = position.ToNumericsVector3(),
                Wave = waveNumber,
                CanBeElite = enemy.IsElite(),
                Hp = enemy.hp,
                ExtraSizeMultiplier = extraSizeMultiplier
            };

            udpClientService.SendToAllClients(message, NetDelivery.ReliableUnordered);

            if (BossDiagnostics.IsBoss(enemy))
            {
                BossDiagnostics.LogEvent($"host sent spawn (flag {flag})", netplayId, enemy, enemy.hp);
                BossNews.Tell(enemy, flag);
            }
        }

        #region OB-9 — HP rescaled after the spawn message went out

        /// <summary>OB-9. Corrections that outran their spawn (both are ReliableUnordered), by enemy id.</summary>
        private readonly Dictionary<uint, float> pendingRescaledHp = [];

        /// <summary>OB-9. Host side; see <c>EnemyPatch.SetSwarmMultiplierHp_Postfix</c>.</summary>
        public void OnEnemyHpRescaled(Enemy enemy)
        {
            var registered = enemyManagerService.GetEnemyByReference(enemy);
            if (registered.Value == null)
            {
                return;
            }

            IGameNetworkMessage message = new EnemyMaxHpScaled
            {
                Id = registered.Key,
                Hp = enemy.hp
            };

            if (BossDiagnostics.IsBoss(enemy))
            {
                BossDiagnostics.LogEvent("host sent max-HP rescale", registered.Key, enemy, enemy.hp);
            }

            // Reliable: one-shot; the 40 Hz delta carries current HP only, never the max.
            udpClientService.SendToAllClients(message, NetDelivery.ReliableUnordered);
        }

        /// <summary>OB-9. Client side.</summary>
        private void OnReceivedEnemyMaxHpScaled(EnemyMaxHpScaled scaled)
        {
            var enemy = enemyManagerService.GetEnemyById(scaled.Id);
            if (enemy == null)
            {
                if (enemiesDiedBeforeSpawn.Contains(scaled.Id) || DesyncDetectorService.HasDied(scaled.Id))
                {
                    return; // it will not come any more
                }

                pendingRescaledHp[scaled.Id] = scaled.Hp;
                return;
            }

            ApplyRescaledHp(enemy, scaled.Hp);
            if (BossDiagnostics.IsBoss(enemy))
            {
                BossDiagnostics.LogEvent("client applied max-HP rescale", scaled.Id, enemy, scaled.Hp);
            }
        }

        /// <summary>OB-9. Same four fields as the spawn path; a fresh enemy has current == max.</summary>
        private static void ApplyRescaledHp(Enemy enemy, float hp)
        {
            enemy.hp = hp;
            enemy.controlHp = hp;
            enemy.maxHp = hp;
            enemy._hp_k__BackingField = hp;
        }

        /// <summary>OB-9. Applies a correction that outran its spawn.</summary>
        private void ApplyPendingRescaledHp(uint netplayId, Enemy enemy)
        {
            if (!pendingRescaledHp.TryGetValue(netplayId, out var hp))
            {
                return;
            }

            pendingRescaledHp.Remove(netplayId);
            ApplyRescaledHp(enemy, hp);
        }

        #endregion

        private void OnReceivedSpawnedEnemy(SpawnedEnemy spawnedEnemy)
        {
            // Accept in Ready too: the host's held final boss (OB-8) can arrive before our start.
            if (currentState != State.Started && currentState != State.Ready)
            {
                return;
            }

            pendingEnemySpawns.Enqueue(spawnedEnemy);
        }

        private IEnumerator PendingEnemySpawnRoutine()
        {
            var token = cancellationToken;
            while (!token.IsCancellationRequested)
            {
                var budget = MAX_ENEMY_SPAWNS_PER_FRAME;
                while (budget-- > 0 && currentState == State.Started && pendingEnemySpawns.TryDequeue(out var spawnedEnemy))
                {
                    if (enemiesDiedBeforeSpawn.Remove(spawnedEnemy.Id))
                    {
                        continue; //Death message already arrived, don't spawn a ghost
                    }

                    try
                    {
                        ProcessSpawnedEnemy(spawnedEnemy);
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning($"Failed to process spawned enemy {spawnedEnemy.Id}: {ex}");
                    }
                }

                yield return null;
            }
        }

        private void ProcessSpawnedEnemy(SpawnedEnemy spawnedEnemy)
        {
            var enemy = EnemyManager.Instance.SpawnEnemy
                (DataManager.Instance.GetEnemyData((EEnemy)spawnedEnemy.Name),
                spawnedEnemy.Position.ToUnityVector3(),
                spawnedEnemy.Wave,
                true,
                (EEnemyFlag)spawnedEnemy.Flag,
                spawnedEnemy.CanBeElite,
                spawnedEnemy.ExtraSizeMultiplier
            );

            if (enemy == null)
            {
                logger.LogWarning($"Failed to spawn enemy: {(EEnemy)spawnedEnemy.Name} at position: {spawnedEnemy.Position.ToUnityVector3()}");
                return;
            }

            enemy.hp = spawnedEnemy.Hp;
            enemy.controlHp = spawnedEnemy.Hp;
            enemy.maxHp = spawnedEnemy.Hp;
            enemy._hp_k__BackingField = spawnedEnemy.Hp;

            // First of all: if something below fails, it is still an enemy that moves and can die.
            // Enemies are pooled: another one with every use made a guest's game slower the longer a run went on.
            var interpolator = enemy.gameObject.GetComponent<EnemyInterpolator>();
            if (interpolator == null)
            {
                interpolator = enemy.gameObject.AddComponent<EnemyInterpolator>();
            }

            interpolator.Initialize(enemy);
            interpolatorOf[spawnedEnemy.Id] = interpolator;
            enemyManagerService.SetSpawnedEnemy(spawnedEnemy.Id, enemy);

            // OB-9: apply a rescale that outran this spawn.
            ApplyPendingRescaledHp(spawnedEnemy.Id, enemy);

            DynamicData.For(enemy).Set("targetId", spawnedEnemy.TargetId);

            var enemyName = enemy.enemyData.enemyName;
            var extraMaterial = spawnedObjectManagerService.GetExtraEnemyMaterial(enemyName);
            if (extraMaterial != null)
            {
                var original = enemy.renderer.sharedMaterial;

                if (!clonedExtraEnemyMaterials.TryGetValue(enemyName, out var clone) || clone == null)
                {
                    clone = new Material(extraMaterial);
                    clonedExtraEnemyMaterials[enemyName] = clone;
                }

                Il2CppFindHelper.RuntimeSetSharedMaterials(enemy.renderer, [original, clone]);
            }

            if (BossDiagnostics.IsBoss(enemy))
            {
                BossDiagnostics.LogEvent($"client applied spawn (flag {spawnedEnemy.Flag})", spawnedEnemy.Id, enemy, spawnedEnemy.Hp);
                BossNews.Tell(enemy, (EEnemyFlag)spawnedEnemy.Flag);
            }

            if (enemy.IsFinalBoss())
            {
                MusicController.Instance.finalFightController.boss = enemy;
                MusicController.Instance.finalFightController.numWeaponsToTake = GameManager.Instance.player.inventory.weaponInventory.GetNumWeapons();
                MusicController.Instance.finalFightController.takeWeaponAtTime = MyTime.time + 4.0f;
            }

            if (MapController.currentMap.eMap == Assets.Scripts._Data.MapsAndStages.EMap.Desert) //TODO to test
            {
                var ghostGrave = enemy.enemyData.enemyName switch
                {
                    EEnemy.Ghost => FindGrave("DesertGrave1"),
                    EEnemy.GreaterGhost => FindGrave("DesertGrave2"),
                    EEnemy.GhostPurple => FindGrave("DesertGrave3"),
                    EEnemy.GhostRed => FindGrave("DesertGrave4"),
                    _ => null,
                };
                if (ghostGrave != null)
                {
                    ghostGrave.GetComponent<InteractableDesertGrave>().myEnemy = enemy;
                }

                if (enemy.enemyData.enemyName == EEnemy.CalciumDad)
                {
                    InteractableSkeletonKingStatue skeletonStatue = FindGrave("SkeletonKingStatue")?.GetComponent<InteractableSkeletonKingStatue>();
                    if (skeletonStatue == null)
                    {
                        logger.LogWarning("SkeletonKingStatue not found for CalciumDad enemy.");
                    }

                    if (skeletonStatue != null) skeletonStatue.myEnemy = enemy;
                }
            }

            if (MapController.currentMap.eMap == Assets.Scripts._Data.MapsAndStages.EMap.Graveyard) //TODO to test
            {
                if (BossNews.IsFromCoffin(enemy))
                {
                    // Two can be opened one right after the other: the one it rose from, not the one that was opened last.
                    var from = Il2CppFindHelper.FindAll<InteractableCoffin>().Where(c => c.minibossEnemies != null)
                        .OrderBy(c => Vector3.Distance(c.transform.position, enemy.transform.position)).FirstOrDefault() ?? currentCoffin;
                    from?.minibossEnemies?.Add(enemy);
                }

                if (enemy.enemyData.enemyName == EEnemy.GhostKing)
                {
                    RsgController.Instance.roomBoss.bossEnemy = enemy;
                    RsgController.Instance.roomBoss.RefreshBossArmor();
                    UiManager.Instance.objective.OnBossSpawned();
                }
            }

        }

        /// <summary>A gun has no muzzle yet on its first shot; the bullet's own place is close enough, and losing the shot is not.</summary>
        private static Transform MuzzleOf(ProjectileBase projectile)
        {
            var attack = projectile.weaponAttack;
            return attack != null && attack.muzzle != null ? attack.muzzle.transform : projectile.transform;
        }

        public void OnSpawnedProjectile(Il2CppObjectBase proj, uint? owner = null)
        {
            var instance = IL2CPP.PointerToValueGeneric<ProjectileBase>(proj.Pointer, false, false);

            OnProjectileDone(instance); // the game took it out of its pool again without having said that it had ended

            // FIX P2-5: the manager needs the owner.
            var ownerId = owner ?? playerManagerService.GetLocalPlayer().ConnectionId;
            var netplayId = projectileManagerService.AddSpawnedProjectile(instance, ownerId);
            TeammateLook.Apply(instance.gameObject, ownerId);
            ReceivedProjectileDiagnostics.Count(ownerId, (int)instance.weaponBase.weaponData.eWeapon);

            IGameNetworkMessage message;

            switch (OtherMods.KindOf(instance.weaponBase.weaponData))
            {
                case EWeapon.Shotgun:
                    var shotgun = IL2CPP.PointerToValueGeneric<ProjectileShotgun>(proj.Pointer, false, false);
                    var muzzle = MuzzleOf(shotgun);
                    message = new SpawnedShotgunProjectile
                    {
                        Id = netplayId,
                        OwnerId = ownerId,
                        Rotation = Quantizer.Quantize(instance.transform.eulerAngles),
                        Position = Quantizer.Quantize(instance.transform.position),
                        Weapon = (int)instance.weaponBase.weaponData.eWeapon,
                        MuzzlePosition = Quantizer.Quantize(muzzle.position),
                        MuzzleRotation = Quantizer.Quantize(muzzle.eulerAngles)
                    };
                    break;
                case EWeapon.Revolver:
                    var revolver = IL2CPP.PointerToValueGeneric<ProjectileBasic>(proj.Pointer, false, false);
                    message = new SpawnedRevolverProjectile
                    {
                        Id = netplayId,
                        OwnerId = ownerId,
                        Rotation = Quantizer.Quantize(instance.transform.eulerAngles),
                        Position = Quantizer.Quantize(instance.transform.position),
                        Weapon = (int)instance.weaponBase.weaponData.eWeapon,
                        MuzzlePosition = Quantizer.Quantize(MuzzleOf(revolver).position),
                        MuzzleRotation = Quantizer.Quantize(MuzzleOf(revolver).eulerAngles)
                    };
                    break;
                case EWeapon.Axe:
                    var axe = IL2CPP.PointerToValueGeneric<ProjectileAxe>(proj.Pointer, false, false);
                    message = new SpawnedAxeProjectile
                    {
                        Id = netplayId,
                        OwnerId = ownerId,
                        Rotation = Quantizer.Quantize(instance.transform.eulerAngles),
                        Position = Quantizer.Quantize(instance.transform.position),
                        Weapon = (int)instance.weaponBase.weaponData.eWeapon,
                        StartPosition = Quantizer.Quantize(axe.startPosition),
                        DesiredPosition = Quantizer.Quantize(axe.desiredPosition),
                    };
                    break;
                case EWeapon.BlackHole:
                    var blackHole = IL2CPP.PointerToValueGeneric<ProjectileBlackHole>(proj.Pointer, false, false);
                    message = new SpawnedBlackHoleProjectile
                    {
                        Id = netplayId,
                        OwnerId = ownerId,
                        Rotation = Quantizer.Quantize(instance.transform.eulerAngles),
                        Position = Quantizer.Quantize(instance.transform.position),
                        Weapon = (int)instance.weaponBase.weaponData.eWeapon,
                        StartPosition = Quantizer.Quantize(blackHole.startPosition),
                        DesiredPosition = Quantizer.Quantize(blackHole.desiredPosition),
                        StartScaleSize = Quantizer.Quantize(blackHole.startScaleSize)
                    };
                    break;
                case EWeapon.CorruptSword:
                    var cringeSword = IL2CPP.PointerToValueGeneric<ProjectileCringeSword>(proj.Pointer, false, false);
                    message = new SpawnedCringeSwordProjectile
                    {
                        Id = netplayId,
                        OwnerId = ownerId,
                        Rotation = Quantizer.Quantize(instance.transform.eulerAngles),
                        Position = Quantizer.Quantize(instance.transform.position),
                        Weapon = (int)instance.weaponBase.weaponData.eWeapon,
                        MovingProjectilePosition = Quantizer.Quantize(cringeSword.movingProjectilePosition),
                        MovingProjectileRotation = Quantizer.Quantize(cringeSword.movingProjectileRotation)
                    };
                    break;
                case EWeapon.Flamewalker:
                    var flameWalker = IL2CPP.PointerToValueGeneric<ProjectileFirefield>(proj.Pointer, false, false);
                    message = new SpawnedFireFieldProjectile
                    {
                        Id = netplayId,
                        OwnerId = ownerId,
                        Rotation = Quantizer.Quantize(instance.transform.eulerAngles),
                        Position = Quantizer.Quantize(instance.transform.position),
                        Weapon = (int)instance.weaponBase.weaponData.eWeapon,
                        ExpirationTime = flameWalker.expirationTime
                    };
                    break;
                case EWeapon.HeroSword:
                    var heroSword = IL2CPP.PointerToValueGeneric<ProjectileHeroSword>(proj.Pointer, false, false);
                    message = new SpawnedHeroSwordProjectile
                    {
                        Id = netplayId,
                        OwnerId = ownerId,
                        Rotation = Quantizer.Quantize(instance.transform.eulerAngles),
                        Position = Quantizer.Quantize(instance.transform.position),
                        Weapon = (int)instance.weaponBase.weaponData.eWeapon,
                        MovingProjectilePosition = Quantizer.Quantize(heroSword.movingProjectilePosition),
                        MovingProjectileRotation = Quantizer.Quantize(heroSword.movingProjectileRotation)
                    };
                    break;
                case EWeapon.Rockets:
                    var rocketProj = IL2CPP.PointerToValueGeneric<ProjectileRocket>(proj.Pointer, false, false);
                    message = new SpawnedRocketProjectile
                    {
                        Id = netplayId,
                        OwnerId = ownerId,
                        Rotation = Quantizer.Quantize(instance.transform.eulerAngles),
                        Position = Quantizer.Quantize(instance.transform.position),
                        Weapon = (int)instance.weaponBase.weaponData.eWeapon,
                        RocketPosition = Quantizer.Quantize(rocketProj.rocket.transform.position),
                        RocketRotation = Quantizer.Quantize(rocketProj.rocket.transform.eulerAngles)
                    };
                    break;
                case EWeapon.Dexecutioner:
                    var dexecutionerProj = IL2CPP.PointerToValueGeneric<ProjectileDexecutioner>(proj.Pointer, false, false);
                    message = new SpawnedDexecutionerProjectile
                    {
                        Id = netplayId,
                        OwnerId = ownerId,
                        Rotation = Quantizer.Quantize(instance.transform.eulerAngles),
                        Position = Quantizer.Quantize(instance.transform.position),
                        Weapon = (int)instance.weaponBase.weaponData.eWeapon,
                        AttackDir = Quantizer.Quantize(dexecutionerProj.attackDir),
                        Chance = dexecutionerProj.executionChance,
                        ForwardOffset = dexecutionerProj.forwardOffset,
                        ProjectileDistance = dexecutionerProj.projectileDistance,
                        UpOffset = dexecutionerProj.upOffset,
                        UseAudio = dexecutionerProj.useAudio
                    };
                    break;
                case EWeapon.Sniper:
                    var sniperProj = IL2CPP.PointerToValueGeneric<ProjectileSniper>(proj.Pointer, false, false);

                    var sniperMuzzle = MuzzleOf(sniperProj);
                    message = new SpawnedSniperProjectile
                    {
                        Id = netplayId,
                        OwnerId = ownerId,
                        Rotation = Quantizer.Quantize(instance.transform.eulerAngles),
                        Position = Quantizer.Quantize(instance.transform.position),
                        Weapon = (int)instance.weaponBase.weaponData.eWeapon,
                        MuzzlePosition = Quantizer.Quantize(sniperMuzzle.position),
                        MuzzleRotation = Quantizer.Quantize(sniperMuzzle.eulerAngles),
                    };
                    break;
                default:
                    message = new SpawnedProjectile
                    {
                        Id = netplayId,
                        OwnerId = ownerId,
                        Rotation = Quantizer.Quantize(instance.transform.eulerAngles),
                        Position = Quantizer.Quantize(instance.transform.position),
                        Weapon = (int)instance.weaponBase.weaponData.eWeapon
                    };
                    break;
            }

            DynamicData.For(instance).Set("netplayId", netplayId);
            DynamicData.For(instance).Set("ownerId", ownerId);

            udpClientService.SendToAllClients(message, NetDelivery.ReliableUnordered);

            // At point-blank range it hits while it is being made: the game ends it first and reports it as spawned afterwards. Nobody would
            // ever hear of its end, and every guest kept a copy for the rest of the stage.
            if (!instance.gameObject.activeSelf)
            {
                OnProjectileDone(instance);
            }
        }

        private void OnReceivedSpawnedProjectile(AbstractSpawnedProjectile projectile)
        {
            GameObject proj = null;
            try
            {
                PlayerInventory owner;

                if (playerManagerService.IsLocalConnectionId(projectile.OwnerId))
                {
                    owner = GameManager.Instance.player.inventory;
                }
                else
                {
                    // Null once the owner has left; their late projectiles are dropped.
                    var netPlayer = playerManagerService.GetNetPlayerByNetplayId(projectile.OwnerId);
                    if (netPlayer == null)
                    {
                        return;
                    }

                    owner = netPlayer.Inventory;
                }

                var weapons = owner.weaponInventory.weapons;
                var eweapon = (EWeapon)projectile.Weapon;
                if (weapons.TryGetValue(eweapon, out var weapon))
                {
                    var attack = weapon.weaponData.attack.GetComponent<WeaponAttack>();
                    attack.weaponBase = weapon;
                    proj = GameObject.Instantiate(attack.prefabProjectile);

                    PoolHelper.EnsureWeaponPoolExists(eweapon);

                    switch (OtherMods.KindOf(weapon.weaponData))
                    {
                        case EWeapon.Axe:
                            var axeProjectile = projectile as SpawnedAxeProjectile;
                            var axeProjectileInstance = proj.GetComponent<ProjectileAxe>();
                            axeProjectileInstance.startPosition = Quantizer.Dequantize(axeProjectile.StartPosition);
                            axeProjectileInstance.desiredPosition = Quantizer.Dequantize(axeProjectile.DesiredPosition);
                            axeProjectileInstance.weaponBase = weapon;
                            axeProjectileInstance.weaponAttack = attack;
                            axeProjectileInstance.hitEnemies = new();

                            axeProjectileInstance.transform.position = Quantizer.Dequantize(projectile.Position);
                            axeProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            DynamicData.For(axeProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(axeProjectileInstance).Set("ownerId", projectile.OwnerId);
                            break;
                        case EWeapon.BlackHole:
                            var blackHoleProjectile = projectile as SpawnedBlackHoleProjectile;
                            var blackHoleProjectileInstance = proj.GetComponent<ProjectileBlackHole>();
                            blackHoleProjectileInstance.startPosition = Quantizer.Dequantize(blackHoleProjectile.StartPosition);
                            blackHoleProjectileInstance.desiredPosition = Quantizer.Dequantize(blackHoleProjectile.DesiredPosition);
                            blackHoleProjectileInstance.weaponBase = weapon;
                            blackHoleProjectileInstance.weaponAttack = attack;
                            blackHoleProjectileInstance.hitEnemies = new();
                            blackHoleProjectileInstance.transform.position = Quantizer.Dequantize(projectile.Position);
                            blackHoleProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            blackHoleProjectileInstance.startScaleSize = Quantizer.Dequantize(blackHoleProjectile.StartScaleSize);

                            DynamicData.For(blackHoleProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(blackHoleProjectileInstance).Set("ownerId", projectile.OwnerId);
                            break;
                        case EWeapon.CorruptSword:
                            var cringeSwordProjectile = projectile as SpawnedCringeSwordProjectile;
                            var cringeSwordProjectileInstance = proj.GetComponent<ProjectileCringeSword>();
                            cringeSwordProjectileInstance.weaponBase = weapon;
                            cringeSwordProjectileInstance.weaponAttack = attack;
                            cringeSwordProjectileInstance.hitEnemies = new();
                            cringeSwordProjectileInstance.transform.position = Quantizer.Dequantize(projectile.Position);
                            cringeSwordProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            cringeSwordProjectileInstance.movingProjectile.transform.position = Quantizer.Dequantize(cringeSwordProjectile.MovingProjectilePosition);
                            cringeSwordProjectileInstance.movingProjectile.transform.rotation = Quantizer.Dequantize(cringeSwordProjectile.MovingProjectileRotation);
                            DynamicData.For(cringeSwordProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(cringeSwordProjectileInstance).Set("ownerId", projectile.OwnerId);
                            break;
                        case EWeapon.Flamewalker:
                            var fireFieldProjectile = projectile as SpawnedFireFieldProjectile;
                            var fireFieldProjectileInstance = proj.GetComponent<ProjectileFirefield>();
                            fireFieldProjectileInstance.expirationTime = fireFieldProjectile.ExpirationTime;
                            fireFieldProjectileInstance.weaponBase = weapon;
                            fireFieldProjectileInstance.weaponAttack = attack;
                            fireFieldProjectileInstance.hitEnemies = new();
                            fireFieldProjectileInstance.transform.position = Quantizer.Dequantize(projectile.Position);
                            fireFieldProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            fireFieldProjectileInstance.TryInit(0);
                            DynamicData.For(fireFieldProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(fireFieldProjectileInstance).Set("ownerId", projectile.OwnerId);
                            break;
                        case EWeapon.HeroSword:
                            var heroSwordProjectile = projectile as SpawnedHeroSwordProjectile;
                            var heroSwordProjectileInstance = proj.GetComponent<ProjectileHeroSword>();
                            heroSwordProjectileInstance.weaponBase = weapon;
                            heroSwordProjectileInstance.weaponAttack = attack;
                            heroSwordProjectileInstance.hitEnemies = new();
                            heroSwordProjectileInstance.transform.position = Quantizer.Dequantize(projectile.Position);
                            heroSwordProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            heroSwordProjectileInstance.movingProjectile.transform.position = Quantizer.Dequantize(heroSwordProjectile.MovingProjectilePosition);
                            heroSwordProjectileInstance.movingProjectile.transform.rotation = Quantizer.Dequantize(heroSwordProjectile.MovingProjectileRotation);
                            DynamicData.For(heroSwordProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(heroSwordProjectileInstance).Set("ownerId", projectile.OwnerId);
                            break;
                        case EWeapon.Rockets:
                            var rocketProjectile = projectile as SpawnedRocketProjectile;
                            var rocketProjectileInstance = proj.GetComponent<ProjectileRocket>();
                            rocketProjectileInstance.weaponBase = weapon;
                            rocketProjectileInstance.weaponAttack = attack;
                            rocketProjectileInstance.hitEnemies = new();
                            rocketProjectileInstance.transform.position = Quantizer.Dequantize(projectile.Position);
                            rocketProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            rocketProjectileInstance.rocket.transform.position = Quantizer.Dequantize(rocketProjectile.RocketPosition);
                            rocketProjectileInstance.rocket.transform.eulerAngles = Quantizer.Dequantize(rocketProjectile.RocketRotation);
                            DynamicData.For(rocketProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(rocketProjectileInstance.rocket).Set("ownerId", projectile.OwnerId);
                            Patches.Projectiles.RocketPatches.MarkReceived(rocketProjectileInstance.rocket);
                            break;
                        case EWeapon.Shotgun:
                            var message = projectile as SpawnedShotgunProjectile;
                            var projectileShotgun = proj.GetComponent<ProjectileShotgun>();
                            projectileShotgun.weaponBase = weapon;
                            projectileShotgun.weaponAttack = attack;
                            projectileShotgun.hitEnemies = new();
                            projectileShotgun.TryInit(0);
                            projectileShotgun.psBullets.transform.position = Quantizer.Dequantize(projectile.Position);
                            projectileShotgun.psBullets.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            DynamicData.For(projectileShotgun).Set("netplayId", projectile.Id);
                            DynamicData.For(projectileShotgun).Set("ownerId", projectile.OwnerId);

                            PlayMuzzle(attack, weapon, Quantizer.Dequantize(message.MuzzlePosition), Quantizer.Dequantize(message.MuzzleRotation));
                            break;
                        case EWeapon.Sword:
                            var swordProjectileInstance = proj.GetComponent<ProjectileMelee>();
                            swordProjectileInstance.weaponBase = weapon;
                            swordProjectileInstance.weaponAttack = attack;
                            swordProjectileInstance.hitEnemies = new();
                            swordProjectileInstance.transform.position = Quantizer.Dequantize(projectile.Position);
                            swordProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            DynamicData.For(swordProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(swordProjectileInstance).Set("ownerId", projectile.OwnerId);
                            break;
                        case EWeapon.Dexecutioner:
                            var dexecutionerProjectile = projectile as SpawnedDexecutionerProjectile;
                            var dexecutionerProjectileInstance = proj.GetComponent<ProjectileDexecutioner>();
                            dexecutionerProjectileInstance.attackDir = Quantizer.Dequantize(dexecutionerProjectile.AttackDir);
                            dexecutionerProjectileInstance.executionChance = dexecutionerProjectile.Chance;
                            dexecutionerProjectileInstance.forwardOffset = dexecutionerProjectile.ForwardOffset;
                            dexecutionerProjectileInstance.upOffset = dexecutionerProjectile.UpOffset;
                            dexecutionerProjectileInstance.projectileDistance = dexecutionerProjectile.ProjectileDistance;
                            dexecutionerProjectileInstance.useAudio = dexecutionerProjectile.UseAudio;
                            dexecutionerProjectileInstance.weaponBase = weapon;
                            dexecutionerProjectileInstance.weaponAttack = attack;
                            dexecutionerProjectileInstance.hitEnemies = new();
                            dexecutionerProjectileInstance.transform.position = Quantizer.Dequantize(projectile.Position);
                            dexecutionerProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            DynamicData.For(dexecutionerProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(dexecutionerProjectileInstance).Set("ownerId", projectile.OwnerId);
                            break;
                        case EWeapon.Bananarang:
                            var bananarangProjectileInstance = proj.GetComponent<ProjectileBanana>();
                            bananarangProjectileInstance.weaponBase = weapon;
                            bananarangProjectileInstance.weaponAttack = attack;
                            bananarangProjectileInstance.hitEnemies = new();
                            bananarangProjectileInstance.transform.position = Quantizer.Dequantize(projectile.Position);
                            bananarangProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            bananarangProjectileInstance.rb.velocity = new Vector3(10, 10, 10); //Hack to avoid staying stuck at 0,0,0
                            DynamicData.For(bananarangProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(bananarangProjectileInstance).Set("ownerId", projectile.OwnerId);
                            break;
                        case EWeapon.Scythe:
                            var scytheProjectileInstance = proj.GetComponent<ProjectileScythe>();
                            scytheProjectileInstance.weaponBase = weapon;
                            scytheProjectileInstance.weaponAttack = attack;
                            scytheProjectileInstance.hitEnemies = new();
                            scytheProjectileInstance.transform.position = Quantizer.Dequantize(projectile.Position);
                            scytheProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            scytheProjectileInstance.expirationTime = 5f; //Hack to avoid staying stuck at 0,0,0
                            DynamicData.For(scytheProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(scytheProjectileInstance).Set("ownerId", projectile.OwnerId);
                            break;
                        case EWeapon.Revolver:
                            var messageRevolver = projectile as SpawnedRevolverProjectile;
                            var revolverProjectileInstance = proj.GetComponent<ProjectileBasic>();
                            revolverProjectileInstance.weaponBase = weapon;
                            revolverProjectileInstance.weaponAttack = attack;
                            revolverProjectileInstance.hitEnemies = new();
                            revolverProjectileInstance.transform.position = Quantizer.Dequantize(projectile.Position);
                            revolverProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            DynamicData.For(revolverProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(revolverProjectileInstance).Set("ownerId", projectile.OwnerId);

                            PlayMuzzle(attack, weapon, Quantizer.Dequantize(messageRevolver.MuzzlePosition), Quantizer.Dequantize(messageRevolver.MuzzleRotation));
                            break;
                        case EWeapon.Sniper:
                            var messageSniper = projectile as SpawnedSniperProjectile;
                            var sniperProjectileInstance = proj.GetComponent<ProjectileSniper>();
                            sniperProjectileInstance.weaponBase = weapon;
                            sniperProjectileInstance.weaponAttack = attack;
                            sniperProjectileInstance.hitEnemies = new();
                            sniperProjectileInstance.transform.position = Quantizer.Dequantize(projectile.Position);
                            sniperProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            DynamicData.For(sniperProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(sniperProjectileInstance).Set("ownerId", projectile.OwnerId);
                            PlayMuzzle(attack, weapon, Quantizer.Dequantize(messageSniper.MuzzlePosition), Quantizer.Dequantize(messageSniper.MuzzleRotation));
                            break;

                        default:
                            var projectileBase = proj.GetComponent<ProjectileBase>();
                            projectileBase.weaponBase = weapon;
                            projectileBase.weaponAttack = attack;
                            projectileBase.hitEnemies = new();

                            projectileBase.transform.position = Quantizer.Dequantize(projectile.Position);
                            projectileBase.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            DynamicData.For(projectileBase).Set("netplayId", projectile.Id);
                            DynamicData.For(projectileBase).Set("ownerId", projectile.OwnerId);
                            break;
                    }

                    if (attack.prefabMuzzle == null)
                    {
                        RandomSfx sfx = proj.GetComponentInChildren<RandomSfx>();
                        if (sfx != null)
                        {
                            sfx.Play();
                        }
                    }


                    Patches.Projectiles.ProjectileBasePatches.MarkReceived(proj.GetComponent<ProjectileBase>());
                    Patches.Projectiles.ReceivedProjectileSize.Apply(proj.GetComponent<ProjectileBase>(), attack, weapon);

                    var mine = proj.GetComponent<ProjectileMines>();
                    if (mine != null)
                    {
                        Patches.Projectiles.ProjectileMinesPatches.InitReceived(mine, weapon);
                    }

                    TeammateLook.Apply(proj, projectile.OwnerId);
                    ReceivedProjectileDiagnostics.Describe(projectile.Weapon, projectile.Id, proj);
                    ReceivedProjectileDiagnostics.Count(projectile.OwnerId, projectile.Weapon);

                    // FIX P2-5: owner registered so these are dropped when that peer leaves.
                    projectileManagerService.RegisterProjectileForInterpolation(projectile.Id, proj, projectile.OwnerId);

                }
            }
            catch (Exception ex)
            {
                logger.LogError($"Error in OnReceivedSpawnedProjectile: {ex}");
                if (proj != null && projectileManagerService.GetReceivedProjectile(projectile.Id) != proj)
                {
                    GameObject.Destroy(proj); // half made, and nobody would ever move or end it
                }
            }
        }


        /// <summary>The flash and the sound of a teammate's shot. Every shot brings its own, so it has to go again.</summary>
        private static void PlayMuzzle(WeaponAttack attack, WeaponBase weapon, Vector3 position, Vector3 angles)
        {
            if (attack.prefabMuzzle == null)
            {
                return;
            }

            var muzzle = GameObject.Instantiate(attack.prefabMuzzle);
            GameObject.Destroy(muzzle, 3f);
            muzzle.transform.position = position;
            muzzle.transform.eulerAngles = angles;

            var flash = muzzle.GetComponent<AttackMuzzle>();
            if (flash != null) // a weapon from another mod may have none
            {
                flash.Set(1, WeaponUtility.GetBurstInterval(weapon));
                flash.Play();
            }

            var sound = muzzle.GetComponent<RandomSfx>();
            if (sound != null)
            {
                sound.Play();
            }
        }

        public void OnSelectedCharacter()
        {
            ECharacter character = CharacterMenu.selectedCharacter;

            var localPlayer = playerManagerService.GetLocalPlayer();
            localPlayer.Character = (uint)character;
            localPlayer.Skin = Skins.Mine(character);
            playerManagerService.UpdatePlayer(localPlayer);

            var isHost = IsServerMode() ?? false;

            IGameNetworkMessage message = new SelectedCharacter
            {
                ConnectionId = localPlayer.ConnectionId,
                Skin = localPlayer.Skin,
                Character = (uint)character,
                Unlocks = Helpers.TeamUnlocks.Mine()
            };

            if (!isHost)
            {
                udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
        }

        private void OnReceivedSelectedCharacter(SelectedCharacter character)
        {
            logger.LogInfo(
                $"[netplayer] {character.ConnectionId} selected character {character.Character}, " +
                $"skin '{character.Skin}'.");

            var localPlayer = playerManagerService.GetLocalPlayer();
            if (localPlayer.ConnectionId == character.ConnectionId)
            {
                return;
            }

            var player = playerManagerService.GetPlayer(character.ConnectionId);
            if (player == null)
            {
                logger.LogWarning($"Player not found for ConnectionId: {character.ConnectionId}");
                return;
            }

            player.Character = character.Character;
            player.Skin = character.Skin;
            player.IsStillInRun = false;
            playerManagerService.UpdatePlayer(player);
        }

        /// <summary>Guest: asking the game for it, for every enemy in every update, is thousands of calls a second.</summary>
        private readonly Dictionary<uint, EnemyInterpolator> interpolatorOf = [];

        private void OnReceivedEnemiesUpdate(IEnumerable<EnemyModel> enemiesModel)
        {
            var now = Time.timeAsDouble;
            foreach (var enemyModel in enemiesModel)
            {
                var enemy = enemyManagerService.GetEnemyById(enemyModel.Id);
                if (enemy == null)
                {
                    continue;
                }

                if (!interpolatorOf.TryGetValue(enemyModel.Id, out var interpolator))
                {
                    interpolator = enemy.GetComponent<EnemyInterpolator>();
                    if (interpolator == null)
                    {
                        continue;
                    }

                    interpolatorOf[enemyModel.Id] = interpolator;
                }

                if (enemyModel.Debuffs != 0 || !interpolator.HasNoDebuffs)
                {
                    EnemyDebuffMirror.Apply(enemy, enemyModel.Debuffs);
                }

                interpolator.AddSnapshot(enemyModel.ToSnapshot(now));
            }
        }

        public void OnEnemyDamaged(Enemy instance, DamageContainer damageContainer)
        {
            var enemySpawned = enemyManagerService.GetEnemyByReference(instance);
            if (enemySpawned.Value == null)
            {
                return; //Might already be dead
            }

            // OB-14: the hit's real attacker (from the tracker), not the forwarding host.
            var attackerId = trackerService.GetCurrentPlayerId() ?? playerManagerService.GetLocalPlayer().ConnectionId;
            var damageSource = DamageSourceHelper.Normalize(damageContainer.damageSource);

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                ReceivedProjectileDiagnostics.Hit(attackerId, damageSource, damageContainer.damage);
                ReceivedProjectileDiagnostics.Hit(attackerId, damageSource + " hits", 1);
                // OB-34: summed per enemy tick; flushed by FlushEnemyDamage and OnEnemyDied.
                enemyDamageAggregator.Add(
                    enemySpawned.Key,
                    attackerId,
                    damageSource,
                    damageContainer.damage,
                    (int)damageContainer.damageEffect,
                    damageContainer.damageBlockedByArmor,
                    damageContainer.procCoefficient,
                    (int)damageContainer.element,
                    (int)damageContainer.flags,
                    damageContainer.knockback,
                    damageContainer.crit,
                    apart: !playerManagerService.IsLocalConnectionId(attackerId));
                return;
            }

            IGameNetworkMessage message = new EnemyDamaged
            {
                EnemyId = enemySpawned.Key,
                Damage = damageContainer.damage,
                DamageEffect = (int)damageContainer.damageEffect,
                DamageBlockedByArmor = damageContainer.damageBlockedByArmor,
                DamageSource = damageSource,
                DamageIsCrit = damageContainer.crit,
                DamageProcCoefficient = damageContainer.procCoefficient,
                DamageElement = (int)damageContainer.element,
                DamageFlags = (int)damageContainer.flags,
                DamageKnockback = damageContainer.knockback,
                AttackerId = attackerId
            };

            udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);
        }

        public void FlushEnemyDamage()
        {
            enemyDamageAggregator.Flush(sendEnemyDamagedToClients);
        }

        /// <summary>Serialized here to check size: an oversize batch goes reliable, since unreliable over the MTU is lost.</summary>
        private void SendEnemyDamagedBatch(EnemyDamagedBatch batch)
        {
            var payload = MemoryPackSerializer.Serialize<IGameNetworkMessage>(batch);
            var delivery = payload.Length >= Tunables.MAX_PACKET_SIZE_BYTES
                ? NetDelivery.ReliableOrdered
                : NetDelivery.Unreliable;

            udpClientService.SendToAllClients(payload, delivery, nameof(EnemyDamagedBatch));
        }

        /// <summary>Client side. Each entry replays exactly like one <see cref="EnemyDamaged"/>.</summary>
        private void OnReceivedEnemyDamagedBatch(EnemyDamagedBatch batch)
        {
            if (!batch.IsWellFormed())
            {
                logger.LogWarning($"Dropped a malformed EnemyDamagedBatch ({batch.EnemyIds?.Count ?? 0} entries).");
                return;
            }

            for (var i = 0; i < batch.EnemyIds.Count; i++)
            {
                ApplyReceivedEnemyDamage(
                    batch.EnemyIds[i],
                    batch.AttackerIds[batch.AttackerIndices[i]],
                    batch.DamageSources[batch.SourceIndices[i]],
                    batch.Damages[i],
                    batch.DamageEffects[i],
                    batch.DamagesBlockedByArmor[i],
                    batch.ProcCoefficients[i],
                    batch.DamageElements[i],
                    batch.DamageFlags[i],
                    batch.Knockbacks[i],
                    batch.DamageIsCrits[i]);
            }
        }

        private void OnReceivedEnemyDamaged(EnemyDamaged damaged)
        {
            ApplyReceivedEnemyDamage(
                damaged.EnemyId,
                damaged.AttackerId,
                damaged.DamageSource,
                damaged.Damage,
                damaged.DamageEffect,
                damaged.DamageBlockedByArmor,
                damaged.DamageProcCoefficient,
                damaged.DamageElement,
                damaged.DamageFlags,
                damaged.DamageKnockback,
                damaged.DamageIsCrit);
        }

        public void HitEnemy(uint enemyId, uint attackerId, string source, float damage, float knockback) =>
            ApplyReceivedEnemyDamage(enemyId, attackerId, source, damage, (int)EDamageEffect.Bonk, 0, 0f, 0, 0, knockback, false);

        private void ApplyReceivedEnemyDamage(
            uint enemyId,
            uint attackerId,
            string rawDamageSource,
            float damage,
            int damageEffect,
            int damageBlockedByArmor,
            float damageProcCoefficient,
            int damageElement,
            int damageFlags,
            float damageKnockback,
            bool damageIsCrit)
        {
            if (!float.IsFinite(damage) || !float.IsFinite(damageProcCoefficient) || !float.IsFinite(damageKnockback))
            {
                return; // from another computer, and an enemy with such health could never die
            }

            Peaks.Note(attackerId, "damage", damage);
            var enemy = enemyManagerService.GetEnemyById(enemyId);
            if (enemy == null)
            {
                return; //Might already be dead
            }

            // A null source makes RunStats.OnEnemyDamaged throw inside enemy.Damage.
            var damageSource = DamageSourceHelper.Normalize(rawDamageSource);

            var damageContainer = new DamageContainer(damageProcCoefficient, damageSource)
            {
                damage = damage,
                damageEffect = (EDamageEffect)damageEffect,
                damageBlockedByArmor = damageBlockedByArmor,
                crit = damageIsCrit,
                element = (EElement)damageElement,
                flags = (DcFlags)damageFlags,
                knockback = damageKnockback,
                damageSource = damageSource
            };

            // P1-10: restored in finally; a latched CAN_DAMAGE_ENEMIES resolves damage locally for the run.
            Plugin.Instance.CAN_DAMAGE_ENEMIES = true;
            playerManagerService.AddGetNetplayerPositionRequest(attackerId);
            trackerService.SetCurrentPlayerId(attackerId);

            try
            {
                enemy.Damage(damageContainer);

                // OB-42/OB-37: only the host procs on-hit items; HitItemOwnership redirects to the sender.
                if ((IsServerMode() ?? false) && damageContainer.procCoefficient > 0f)
                {
                    damageContainer.enemy = enemy;
                    GameManager.Instance?.player?.inventory?.itemInventory?.PostDamage(damageContainer);
                }
            }
            finally
            {
                trackerService.UnsetCurrentPlayerId();
                playerManagerService.UnqueueNetplayerPositionRequest();
                Plugin.Instance.CAN_DAMAGE_ENEMIES = false;
            }
        }


        public void OnEnemyDied(Enemy enemy, DamageContainer dc = null, uint? diedByOwnerId = null)
        {
            var enemySpawned = enemyManagerService.GetEnemyByReference(enemy);
            if (enemySpawned.Value == null)
            {
                // Two hits in one moment kill it twice; the first one was sent.
                logger.LogDebug($"[enemy] {enemy.enemyData?.enemyName} ({DynamicData.For(enemy).Get<uint?>("netplayId")}) died again, or was never registered.");
                return;
            }

            enemyManagerService.RemoveEnemyById(enemySpawned.Key);
            BigBonk.OnKill(enemy);

            var procCoefficient = dc != null ? dc.procCoefficient : 0f;

            IGameNetworkMessage message = new EnemyDied
            {
                EnemyId = enemySpawned.Key,
                DiedByOwnerId = diedByOwnerId ?? playerManagerService.GetLocalPlayer().ConnectionId,
                DamageProcCoefficient = procCoefficient,
                DamageSource = dc != null ? DamageSourceHelper.Normalize(dc.damageSource) : string.Empty
            };

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                // Flush pending hits first; clients drop hits for an already removed enemy.
                enemyDamageAggregator.FlushIfPending(enemySpawned.Key, sendEnemyDamagedToClients);
                udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                //Manually invoke boss defeated event client side. OB-44: only once no stage boss is left.
                if (enemy.IsStageBoss() && !enemy.IsFinalBoss() && !IsAnotherStageBossAlive(enemySpawned.Key))
                {
                    OnBossDefeated();
                }

                udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);
            }
        }

        private void OnReceivedEnemyDied(EnemyDied died)
        {
            // OB-51 diagnostic: did a lingering enemy's death ever arrive?
            DesyncDetectorService.NoteEnemyDiedReceived(died.EnemyId);
            interpolatorOf.Remove(died.EnemyId);

            var enemy = enemyManagerService.GetEnemyById(died.EnemyId);
            if (enemy == null)
            {
                //don't spawn a ghost :/
                enemiesDiedBeforeSpawn.Add(died.EnemyId);
                return;
            }

            var damageContainer = new DamageContainer(0.0f, DamageSourceHelper.Normalize(died.DamageSource))
            {
                damage = enemy.hp + 1,
                enemy = enemy
            }; //TODO track dmgContainer ?

            damageContainer.procCoefficient = died.DamageProcCoefficient;

            using (Plugin.SuppressOutbound())
            {
                // try/finally: the death sequence can throw, which would latch the tracker (OB-14).
                trackerService.SetCurrentPlayerId(died.DiedByOwnerId);

                try
                {
                    enemy.EnemyDied(damageContainer);
                }
                catch (Exception ex)
                {
                    // What follows has to happen all the same: without it a dead boss leaves no portal here.
                    logger.LogWarning($"[enemy] The death of {died.EnemyId} failed halfway: {ex.Message}");
                }
                finally
                {
                    trackerService.UnsetCurrentPlayerId();
                }
            }

            var isHost = IsServerMode() ?? false;
            if (!isHost)
            {
                // OB-37: no client-side on-hit procs here; the host runs them (HitItemOwnership).

                //Manually invoke boss defeated event client side. OB-44: only once no stage boss is left.
                if (enemy.IsStageBoss() && !enemy.IsFinalBoss() && !IsAnotherStageBossAlive(died.EnemyId))
                {
                    OnBossDefeated();
                }
            }

            if (enemy.enemyData.enemyName != EEnemy.BoomerSpider) //Will be removed when exploding
            {
                enemyManagerService.RemoveEnemyById(died.EnemyId);
            }
        }

        /// <summary>OB-44: the portal waits for every spawner boss (<c>InteractableBossSpawner.OnEnemyReleasedFromPool</c>, VA 0x1804C5B80).</summary>
        private bool IsAnotherStageBossAlive(uint dyingEnemyId)
        {
            foreach (var kv in enemyManagerService.GetAllRegisteredEnemies())
            {
                if (kv.Key == dyingEnemyId)
                {
                    continue;
                }

                var other = kv.Value;
                if (other != null && other.IsStageBoss() && !other.IsFinalBoss() && !other.IsDead())
                {
                    logger.LogInfo($"[boss] OB-44: a stage boss died but another (id {kv.Key}) is still alive; the portal waits for it.");
                    return true;
                }
            }

            return false;
        }

        /// <summary>Idempotent per stage: a killing client reaches this twice, locally and via the host (SE-2).</summary>
        private void OnBossDefeated()
        {
            if (hasHandledBossDefeatedThisStage)
            {
                return;
            }
            hasHandledBossDefeatedThisStage = true;

            // OB-46: CanSpawnPortal (VA 0x1804C5540); the tier's last stage raises A_BossDefeated(false).
            var bossSpawner = spawnedObjectManagerService.GetSpecific<InteractableBossSpawner>();
            var canSpawnPortal = bossSpawner == null || bossSpawner.CanSpawnPortal();
            logger.LogInfo(canSpawnPortal
                ? "Boss defeated, activating portal."
                : "Boss defeated; the tier's last stage has no portal (OB-46).");

            if (bossSpawner != null && canSpawnPortal)
            {
                bossSpawner.portal.SetActive(true);
            }
            InteractableBossSpawner.A_BossDefeated?.Invoke(canSpawnPortal);
        }

        public void OnProjectileDone(ProjectileBase instance)
        {
            var projectileSpawned = projectileManagerService.GetProjectileByReference(instance);
            if (projectileSpawned.Value == null)
            {
                return;
            }

            projectileManagerService.RemoveProjectileById(projectileSpawned.Key);

            IGameNetworkMessage message = new ProjectileDone
            {
                ProjectileId = projectileSpawned.Key,
                SenderConnectionId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);
            }
        }

        private void OnReceivedProjectileDone(ProjectileDone done)
        {
            projectileManagerService.UnregisterProjectileFromInterpolation(done.ProjectileId);
        }

        public void OnPickupSpawned(Pickup pickup, EPickup ePickup, Vector3 pos, int value)
        {
            if (IsServerMode() == false)
            {
                return;
            }

            if (ePickup == EPickup.Xp && !IsSharedExperienceEnabled() && !isStackingOrbs)
            {
                var more = gameBalanceService.GetPickupXpValue() - 1;
                pickup.AddValue(more);
                value += more;
            }

            // SpawnPickup (VA 0x1804DED60) adds to an orb that lies close by and returns that one. For the others it is a new orb in place
            // of the old one: that way every orb has one id, and nobody has to find the same neighbour.
            var data = DynamicData.For(pickup);
            var (before, owner) = (data.Get<uint?>("pickupId"), data.Get<uint?>("ownerId"));
            var isMerged = ePickup is EPickup.Xp or EPickup.Gold && before.HasValue && pickupManagerService.GetSpawnedPickupById(before.Value)?.NativePointer() == pickup.NativePointer();
            data.Data.Clear();
            if (isMerged)
            {
                udpClientService.SendToAllClients(new PickupApplied { PickupId = before.Value, OwnerId = playerManagerService.GetLocalPlayer().ConnectionId }, NetDelivery.ReliableOrdered);
                pickupManagerService.DropId(before.Value);
                pos = pickup.transform.position;
                value = pickup.value;
            }

            var netplayId = pickupManagerService.AddSpawnedPickup(pickup);

            data.Set("pickupId", netplayId);

            IGameNetworkMessage message = new SpawnedPickup
            {
                Id = netplayId,
                Pickup = (int)ePickup,
                Position = pos.ToNumericsVector3(),
                Value = value
            };

            udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
            if (isMerged && owner.HasValue)
            {
                HandleWantToStartFollowingPickup(owner.Value, netplayId); // it was already on its way to somebody
            }
        }

        private const int MostOrbs = 300, OrbsAtOnce = 30, OrbsPerStack = 10;
        private bool isStackingOrbs;
        private float stackOrbsAt;
#if DEBUG
        private int stacked;
#endif

        /// <summary>
        /// The game turns old orbs into fewer, bigger ones once there are 300, or a long swarm leaves thousands, and each costs time in every
        /// frame. On its own each machine would pick others, so the host does it for all: the oldest orbs that nobody is after are gone as if
        /// picked up, and one with all they were worth is dropped where the oldest lay.
        /// </summary>
        private void StackOrbs(EPickup kind)
        {
            if (pickupManagerService.TrackedPickupCount < MostOrbs + OrbsAtOnce) // the game's own list keeps some that are gone
            {
                return;
            }

            var oldest = pickupManagerService.GetOldest(kind, OrbsAtOnce).Select(o => (o.Id, o.Pickup, At: o.Pickup.transform.position)).ToList();
            isStackingOrbs = true;
            try
            {
                while (oldest.Count >= OrbsPerStack)
                {
                    var place = oldest[0].At;
                    var stack = oldest.OrderBy(o => (o.At - place).sqrMagnitude).Take(OrbsPerStack).ToList();
                    var worth = 0;
                    foreach (var orb in stack)
                    {
                        oldest.Remove(orb);
                        worth += orb.Pickup.value;
                        udpClientService.SendToAllClients(new PickupApplied { PickupId = orb.Id, OwnerId = playerManagerService.GetLocalPlayer().ConnectionId }, NetDelivery.ReliableOrdered);
                        Forget(orb.Id, orb.Pickup);
                    }

                    PickupManager.Instance.SpawnPickup(kind, place, worth, false);
                }
            }
            finally
            {
                isStackingOrbs = false;
            }

#if DEBUG
            if (++stacked % 20 == 0)
            {
                logger.LogInfo($"[orbs] {kind}: stacked {stacked} times, {pickupManagerService.TrackedPickupCount} left, the game lists {PickupManager.Instance.xpList.pickupsList.Count} XP and {PickupManager.Instance.goldList.pickupsList.Count} gold.");
            }
#endif
        }

        private void Forget(uint id, Pickup pickup)
        {
            // The game uses its orbs again: this one can be another one by now, and that has to stay.
            if ((DynamicData.For(pickup).Get<uint?>("pickupId") ?? id) == id)
            {
                DynamicData.For(pickup).Data.Clear();
                if (pickup.gameObject.activeSelf && PickupManager.Instance != null) // the game did it already for one that was given to this player
                {
                    PickupManager.Instance.DespawnPickup(pickup);
                }
            }

            pickupManagerService.RemoveSpawnedPickupById(id);
        }

        private void OnReceivedSpawnedPickup(SpawnedPickup pickup)
        {
            // FIX (P1-10, P0-6): restored in finally so a throw cannot latch the flag.
            Plugin.CAN_SPAWN_PICKUPS = true;
            Pickup spawnedPickup;
            try
            {
                spawnedPickup = PickupManager.Instance.SpawnPickup((EPickup)pickup.Pickup, pickup.Position.ToUnityVector3(), pickup.Value, false);
            }
            finally
            {
                Plugin.CAN_SPAWN_PICKUPS = false;
            }

            if (spawnedPickup == null)
            {
                return;
            }


            var dynP = DynamicData.For(spawnedPickup);
            dynP.Data.Clear();

            pickupManagerService.SetSpawnedPickup(pickup.Id, spawnedPickup);
            dynP.Set("pickupId", pickup.Id);
        }

        public void OnPickupOrbSpawned(EPickup ePickup, Vector3 pos)
        {
            IGameNetworkMessage message = new SpawnedPickupOrb
            {
                Pickup = (int)ePickup,
                Position = pos.ToNumericsVector3(),
            };

            udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
        }

        private void OnReceivedSpawnedOrbPickup(SpawnedPickupOrb pickup)
        {
            // FIX (P1-10, P0-6): restored in finally so a throw cannot latch the flag.
            Plugin.CAN_SPAWN_PICKUPS = true;
            try
            {
                EffectManager.Instance.SpawnPickupOrb((EPickup)pickup.Pickup, pickup.Position.ToUnityVector3());
            }
            finally
            {
                Plugin.CAN_SPAWN_PICKUPS = false;
            }
        }

        public void OnPickupApplied(Pickup instance, uint pickupId, EPickup kind)
        {
            if (pickupId == 0)
            {
                PickupLifetimeDiagnostics.RecordMiss("OnPickupApplied", pickupId);
                DynamicData.For(instance).Data.Clear();
                PickupManager.Instance.DespawnPickup(instance);

                return;
            }

            if (pickupManagerService.GetSpawnedPickupById(pickupId) != null)
            {
                pickupManagerService.RemoveSpawnedPickupById(pickupId);
                DynamicData.For(instance).Data.Clear();
            }
            else
            {
                logger.LogInfo($"[pickup] {kind} {pickupId} was taken, and the game made another pickup out of it at once.");
            }

#if DEBUG
            if (kind is not (EPickup.Xp or EPickup.Gold))
            {
                logger.LogInfo($"[pickup-test] took {pickupId} {kind}.");
            }
#endif
            if (Patches.PickupPatches.IsForTeam(kind))
            {
                ShowPowerup(kind, null);
            }

            IGameNetworkMessage message = new PickupApplied
            {
                PickupId = pickupId,
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);
            }
        }

        public void Enrage(uint[] who)
        {
            foreach (var id in who)
            {
                if (playerManagerService.IsRemoteConnectionId(id))
                {
                    ShowPowerup(EPickup.Rage, id);
                }
                else if (GameManager.Instance?.player is { } me && !me.IsDead())
                {
                    me.inventory.statusEffects.OnPickupTriggered(EPickup.Rage);
                    GameObject.Instantiate(EffectManager.Instance.ragePickup).GetComponent<StatusEffectPickup>().Set();
                }
            }
        }

        /// <summary>Shows it on that teammate, or on all of them, and on the host, which fires everybody's weapons, enrages those too.</summary>
        private void ShowPowerup(EPickup pickup, uint? only)
        {
            var effects = EffectManager.Instance;
            var effect = pickup switch
            {
                EPickup.Rage => effects.ragePickup,
                EPickup.Shield => effects.shieldPickup,
                EPickup.Haste => effects.hastePickup,
                _ => null, // Stonks shows on the picker's own screen only
            };

            foreach (var player in playerManagerService.GetAllPlayersAlive().Where(p => playerManagerService.IsRemoteConnectionId(p.ConnectionId) && (only ?? p.ConnectionId) == p.ConnectionId).ToArray())
            {
                var netPlayer = playerManagerService.GetNetPlayerByNetplayId(player.ConnectionId);
                if (netPlayer == null || netPlayer.Model == null)
                {
                    continue;
                }

                playerManagerService.AddGetNetplayerPositionRequest(player.ConnectionId);
                try
                {
                    if (IsServerMode() == true && pickup == EPickup.Rage)
                    {
                        netPlayer.Inventory?.statusEffects.OnPickupTriggered(pickup);
                    }

                    if (effect != null)
                    {
                        var copy = GameObject.Instantiate(effect).GetComponent<StatusEffectPickup>();
                        copy.useFeetPosition = false;
                        copy.Set();
                        if (pickup == EPickup.Shield)
                        {
                            copy.transform.position += Vector3.up * Plugin.PLAYER_FEET_OFFSET_Y;
                        }
                    }
                }
                catch (Exception ex)
                {
                    logger.LogError($"Error applying pickup {pickup} for player {player.ConnectionId}: {ex}");
                }
                finally
                {
                    playerManagerService.UnqueueNetplayerPositionRequest();
                }
            }
        }

        private void OnReceivedPickupApplied(PickupApplied applied)
        {
            var pickup = pickupManagerService.GetSpawnedPickupById(applied.PickupId);
            if (pickup == null)
            {
                PickupLifetimeDiagnostics.RecordMiss("OnReceivedPickupApplied", applied.PickupId);
                return;
            }

#if DEBUG
            if (pickup.ePickup is not (EPickup.Xp or EPickup.Gold))
            {
                logger.LogInfo($"[pickup-test] told {applied.PickupId} {pickup.ePickup} by {applied.OwnerId}.");
            }
#endif
            if (Patches.PickupPatches.IsForTeam(pickup.ePickup))
            {
                var me = GameManager.Instance?.player;
                if (me != null && (!me.IsDead() || Patches.PickupPatches.IsForAll(pickup.ePickup)))
                {
                    using (Plugin.SuppressOutbound())
                    {
                        Patches.PickupPatches.IsGivenByTeam = true;
                        try
                        {
                            pickup.ApplyPickup();
                        }
                        catch (Exception ex)
                        {
                            logger.LogWarning($"[powerup] {pickup.ePickup} did not work here: {ex}"); // it has to go all the same
                        }
                        finally
                        {
                            Patches.PickupPatches.IsGivenByTeam = false;
                        }
                    }
                }

                ShowPowerup(pickup.ePickup, null);
#if DEBUG
                var effects = me == null ? "nobody" : string.Join(" ", Enum.GetValues<EStatusEffect>().Where(e => me.inventory.statusEffects.statusEffects.ContainsKey(e)));
                logger.LogInfo($"[powerup] {pickup.ePickup} from {applied.OwnerId} for the team; this player has: {effects}.");
#endif
            }
            //else if (pickup.ePickup == EPickup.Xp && IsSharedExperienceEnabled()) //Apply xp pickup for all clients if shared xp enabled
            //{
            //    Plugin.CAN_SEND_MESSAGES = false;
            //    pickup.ApplyPickup();
            //    Plugin.CAN_SEND_MESSAGES = true;

            //    logger.LogInfo($"received Current player XP : {MyPlayer.Instance.inventory.playerXp.GetXpInt()} , Pending XP : {MyPlayer.Instance.inventory.pendingXp}");
            //}
            else if (pickup.ePickup is EPickup.Rage or EPickup.Haste or EPickup.Shield)
            {
                ShowPowerup(pickup.ePickup, applied.OwnerId);
            }
            else
            {
                var netPlayer = playerManagerService.GetNetPlayerByNetplayId(applied.OwnerId);

                playerManagerService.AddGetNetplayerPositionRequest(applied.OwnerId);
                try
                {
                    switch (pickup.ePickup)
                    {
                        case EPickup.Nuke when netPlayer != null && netPlayer.Model != null:
                            var nuke = EffectManager.Instance.nukePickup;
                            var explosion = GameObject.Instantiate(nuke).GetComponent<Explosion>();
                            explosion.transform.position = netPlayer.Model.transform.position;
                            break;
                        default:
                            break;
                    }
                }
                catch (Exception ex)
                {
                    logger.LogError($"Error applying pickup {pickup.ePickup} for player {applied.OwnerId}: {ex}");
                }
                finally
                {
                    playerManagerService.UnqueueNetplayerPositionRequest();
                }
            }

            Forget(applied.PickupId, pickup);
        }

        private void OnReceivedPickupFollowingPlayer(PickupFollowingPlayer player)
        {
            var pickup = pickupManagerService.GetSpawnedPickupById(player.PickupId);
            if (pickup == null)
            {
                PickupLifetimeDiagnostics.RecordMiss("OnReceivedPickupFollowingPlayer", player.PickupId);
                return;
            }

            Transform target;
            var netPlayer = playerManagerService.GetNetPlayerByNetplayId(player.PlayerId);
            if (netPlayer == null || netPlayer.Model == null)
            {
                if (player.PlayerId == playerManagerService.GetLocalPlayer().ConnectionId)
                {
                    target = GameManager.Instance.player.transform;
                }
                else
                {
                    logger.LogWarning("NetPlayer not found in PlayerManager when processing OnReceivedPickupFollowingPlayer.");
                    return;
                }
            }
            else
            {
                target = netPlayer.Model.transform;
            }

            var dynPickup = DynamicData.For(pickup);
            dynPickup.Set("ownerId", player.PlayerId);

            using (Plugin.SuppressOutbound())
            {
                pickup.StartFollowingPlayer(target);
            }
        }

        public void OnWantToStartFollowingPickup(Pickup instance)
        {
            var isServer = IsServerMode() ?? false;
            var pickupId = pickupManagerService.GetPickupByReference(instance).Key;
            if (!isServer)
            {
                DynamicData.For(instance).Set("hasSentAlready", true);
                if (pickupId == 0)
                {
                    return; // the host does not know it
                }

                IGameNetworkMessage message = new WantToStartFollowingPickup
                {
                    PickupId = pickupId,
                    OwnerId = playerManagerService.GetLocalPlayer().ConnectionId
                };

                udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                HandleWantToStartFollowingPickup(playerManagerService.GetLocalPlayer().ConnectionId, pickupId);
            }
        }

        private bool HasBody(uint player)
        {
            if (playerManagerService.IsLocalConnectionId(player))
            {
                return true;
            }

            var netPlayer = playerManagerService.GetNetPlayerByNetplayId(player);
            return netPlayer != null && netPlayer.Model != null;
        }

        private void HandleWantToStartFollowingPickup(uint ownerId, uint pickupId)
        {
            var pickup = pickupManagerService.GetSpawnedPickupById(pickupId);
            if (pickup == null)
            {
                PickupLifetimeDiagnostics.RecordMiss("HandleWantToStartFollowingPickup", pickupId);

                // 3.1.0 and older make one orb out of two on their own, and may have picked others. Theirs would lie there for good.
                if (pickupId != 0 && playerManagerService.IsRemoteConnectionId(ownerId))
                {
                    udpClientService.SendToAllClients(new PickupFollowingPlayer { PickupId = pickupId, PlayerId = ownerId }, NetDelivery.ReliableOrdered);
                }

                return;
            }

            var currentOwnerId = DynamicData.For(pickup).Get<uint?>("ownerId");
            if (currentOwnerId.HasValue && HasBody(currentOwnerId.Value)) // or it lies there for good, promised to somebody who left
            {
                if (currentOwnerId.Value != ownerId)
                {
                    IGameNetworkMessage msg = new PickupFollowingPlayer
                    {
                        PickupId = pickupId,
                        PlayerId = currentOwnerId.Value
                    };
                    udpClientService.SendToAllClients(msg, NetDelivery.ReliableOrdered);
                }

                return;
            }

            DynamicData.For(pickup).Set("ownerId", ownerId);

            IGameNetworkMessage message = new PickupFollowingPlayer
            {
                PickupId = pickupId,
                PlayerId = ownerId
            };

            udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
            OnReceivedPickupFollowingPlayer((PickupFollowingPlayer)message);
        }

        private void OnReceivedWantToStartFollowingPickup(WantToStartFollowingPickup pickupMessage)
        {
            HandleWantToStartFollowingPickup(pickupMessage.OwnerId, pickupMessage.PickupId);
        }

        public void SendPickupFollowingPlayer(uint ownerId, uint pickupId)
        {
            IGameNetworkMessage message = new PickupFollowingPlayer
            {
                PickupId = pickupId,
                PlayerId = ownerId
            };
            udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
        }

        public void OnSpawnedChest(Vector3 position, Quaternion rotation, UnityEngine.Object obj)
        {
            var chestId = chestManagerService.AddChest(obj);

            IGameNetworkMessage message = new SpawnedChest
            {
                Position = position.ToNumericsVector3(),
                Rotation = rotation.ToNumericsQuaternion(),
                ChestId = chestId
            };

            udpClientService.SendToAllClients(message, NetDelivery.ReliableUnordered);
        }

        private void OnReceivedSpawnedChest(SpawnedChest chest)
        {
            chestManagerService.PushNextChestId(chest.ChestId);
            // FIX (P1-10, P0-6): restored in finally so a throw cannot latch the flag.
            Plugin.CAN_SPAWN_CHESTS = true;
            try
            {
                EffectManager.Instance.SpawnChest(EffectManager.Instance.openChestNormal, chest.Position.ToUnityVector3());
            }
            finally
            {
                Plugin.CAN_SPAWN_CHESTS = false;
                chestManagerService.DropNextChestId(); // left over, the next chest would get it, and every one after that a wrong one
            }
        }

        public void OnChestOpened(OpenChest instance)
        {
            var chestSpawned = chestManagerService.GetChestByReference(instance);

            if (chestSpawned.Value == null)
            {
                logger.LogWarning("Chest not found in ChestManagerService when processing OnChestOpened.");
                return;
            }

            // Two players can touch it at the same moment; then both have opened it, and neither gets it twice.
            chestManagerService.RemoveChest(chestSpawned.Key);
            IGameNetworkMessage message = new ChestOpened
            {
                ChestId = chestSpawned.Key,
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId
            };
            var isHost = IsServerMode() ?? false;

            if (isHost)
            {
                udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);
            }
        }

        private void OnReceivedChestOpened(ChestOpened opened)
        {
            var chestObject = chestManagerService.GetChest(opened.ChestId);
            var isHost = IsServerMode() ?? false;
            if (!chestManagerService.TryOpen(opened.ChestId, isHost))
            {
                logger.LogInfo($"[chest] {opened.OwnerId} opened chest {opened.ChestId}, which was open already or never there.");
                return;
            }

            if (isHost)
            {
                udpClientService.SendToAllClientsExcept(opened.OwnerId, opened);
            }

            if (chestObject == null)
            {
                // The item is still due: without it this player falls behind, and the team waits for a choice that never comes.
                logger.LogWarning($"[chest] {opened.OwnerId} opened chest {opened.ChestId}, which is not here; its item is given anyway.");
            }

            if (IsSharedExperienceEnabled())
            {
                // Skipped: the opener has no window, so nobody waits.
                if (lobbySettingsService.SkipsChestAnimation() && !GameManager.Instance.player.IsDead())
                {
                    ChestUtility.OpenChestNoAnimation(EChest.Normal);
                }
                else
                {
                    Patches.EncounterWindowPatches.Announce(opened.OwnerId, "opened a chest");
                    AddChestWindow(EChest.Normal);
                }
            }

            if (chestObject != null)
            {
                GameObject.DestroyImmediate(chestObject);
            }
        }

        public void OnWeaponAdded(WeaponInventory instance, WeaponData weaponData, Il2CppSystem.Collections.Generic.List<StatModifier> upgradeOffer)
        {
            var upgrades = new List<StatModifierModel>();

            if (upgradeOffer != null)
            {
                foreach (var modifier in upgradeOffer)
                {
                    upgrades.Add(new StatModifierModel
                    {
                        StatType = (int)modifier.stat,
                        Value = modifier.modification,
                        ModificationType = (int)modifier.modifyType
                    });
                }
            }

            IGameNetworkMessage msg = new WeaponAdded
            {
                Weapon = (int)weaponData.eWeapon,
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId,
                Upgrades = upgrades
            };

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                udpClientService.SendToAllClients(msg, NetDelivery.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(msg, NetDelivery.ReliableOrdered);
            }
        }

        private void OnReceivedWeaponAdded(WeaponAdded added)
        {
            ApplyForAvatars();
            var player = playerManagerService.GetNetPlayerByNetplayId(added.OwnerId);
            if (player == null)
            {
                forAvatars.Add((added.OwnerId, () => OnReceivedWeaponAdded(added)));
                return;
            }

            if (DataManager.Instance.weapons.TryGetValue((EWeapon)added.Weapon, out var weaponData))
            {
                var upgradeModifiers = new Il2CppSystem.Collections.Generic.List<StatModifier>();
                foreach (var upgrade in added.Upgrades)
                {
                    var modifier = new StatModifier
                    {
                        stat = (EStat)upgrade.StatType,
                        modification = upgrade.Value,
                        modifyType = (EStatModifyType)upgrade.ModificationType
                    };
                    upgradeModifiers.Add(modifier);
                }

                // try/finally (P0-6 shape): a throw must not leave messages off and game statics nulled.
                using (Plugin.SuppressOutbound())
                {
                    Plugin.Instance.SavePlayerInventoryActions();
                    try
                    {
                        player.Inventory.weaponInventory.AddWeapon(weaponData, upgradeModifiers);
                        player.RefreshConstantAttack(upgradeModifiers);
                    }
                    finally
                    {
                        Plugin.Instance.RestorePlayerInventoryActions();
                    }
                }
            }
        }

        public void OnTomeAdded(TomeInventory instance, TomeData tomeData, Il2CppSystem.Collections.Generic.List<StatModifier> upgradeOffer, ERarity rarity)
        {
            var upgrades = new List<StatModifierModel>();
            if (upgradeOffer != null)
            {
                foreach (var modifier in upgradeOffer)
                {
                    upgrades.Add(new StatModifierModel
                    {
                        StatType = (int)modifier.stat,
                        Value = modifier.modification,
                        ModificationType = (int)modifier.modifyType
                    });
                }
            }

            IGameNetworkMessage msg = new TomeAdded
            {
                Tome = (int)tomeData.eTome,
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId,
                Upgrades = upgrades,
                Rarity = (int)rarity
            };
            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                udpClientService.SendToAllClients(msg, NetDelivery.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(msg, NetDelivery.ReliableOrdered);
            }
        }

        private void OnReceivedTomeAdded(TomeAdded added)
        {
            ApplyForAvatars();
            var player = playerManagerService.GetNetPlayerByNetplayId(added.OwnerId);
            if (player == null)
            {
                forAvatars.Add((added.OwnerId, () => OnReceivedTomeAdded(added)));
                return;
            }

            if (DataManager.Instance.tomeData.TryGetValue((ETome)added.Tome, out var tomeData))
            {
                var upgradeModifiers = new Il2CppSystem.Collections.Generic.List<StatModifier>();
                foreach (var upgrade in added.Upgrades)
                {
                    var modifier = new StatModifier
                    {
                        stat = (EStat)upgrade.StatType,
                        modification = upgrade.Value,
                        modifyType = (EStatModifyType)upgrade.ModificationType
                    };
                    upgradeModifiers.Add(modifier);
                }
                using (Plugin.SuppressOutbound())
                {
                    // P1-9 shape: restore the nulled game static in finally, or tome upgrades die for the process.
                    var callbacks = TomeInventory.A_TomeUpgrade;
                    TomeInventory.A_TomeUpgrade = null;
                    try
                    {
                        player.Inventory.tomeInventory.AddTome(tomeData, upgradeModifiers, (ERarity)added.Rarity);
                        player.RefreshConstantAttack(upgradeModifiers);
                    }
                    finally
                    {
                        TomeInventory.A_TomeUpgrade = callbacks;
                    }
                }
            }
        }

        public void OnInteractableUsed(BaseInteractable instance)
        {
            var netplayId = DynamicData.For(instance.gameObject).Get<uint?>("netplayId");
            var isCryptExit = cryptExitId != 0 && instance.GetComponent<InteractableCryptLeave>() != null;
            if (isCryptExit)
            {
                netplayId = cryptExitId;
            }

            var keyDoor = instance.GetComponentInChildren<InteractableCrypt>();
            if (keyDoor != null && !keyDoor.IsOpen())
            {
                return; // only tells this player what is missing
            }

            QuestBook.OnUsed(instance);
            if (SharedFinds.Share(instance))
            {
                return;
            }

            // What is used here is only a part of the thing that has the id.
            if (!netplayId.HasValue && IsPartOfAnObject(instance))
            {
                netplayId = spawnedObjectManagerService.GetByReferenceOrParent(instance.gameObject);
            }

            // Not "in children": the portal is a child of the boss altar, and using the altar once the portal is open is not leaving.
            var isPortal = instance.GetComponent<InteractablePortal>() != null;
            var isFinalPortal = instance.GetComponentInChildren<InteractablePortalFinal>() != null;
            var isCryptKey = instance.GetComponentInChildren<InteractableCageKey>() != null && instance.name.Contains("CryptKeyPickup");
            if (isCryptKey)
            {
                var coffin = Il2CppFindHelper.FindAll<InteractableCoffin>().FirstOrDefault(c => c.keyPickup != null && instance.transform.IsChildOf(c.keyPickup.transform));
                netplayId = coffin == null ? null : spawnedObjectManagerService.GetByReferenceOrParent(coffin.gameObject);
            }

            if (!isPortal && !isFinalPortal && !isCryptKey && !isCryptExit)
            {
                if (!netplayId.HasValue)
                {
                    if (!instance.name.Contains("ShadyGuy") && !instance.name.Contains("Microwave")) //TODO: those guys are so shady that they don't work on client side for some reason ¯\_(ツ)_/¯ (edit, they might work like interactable character fight ?)
                    {
                        logger.LogWarning("Interactable does not have a netplayId when processing OnInteractableUsed.");
                    }
                    return;
                }

                var interactable = spawnedObjectManagerService.GetSpawnedObject(netplayId.Value);

                if (interactable == null)
                {
                    logger.LogWarning("Interactable not found in SpawnedObjectManagerService when processing OnInteractableUsed.");
                    return;
                }
            }

            if (netplayId.HasValue)
            {
                usedUp.Add(netplayId.Value);
            }

            IGameNetworkMessage message = new InteractableUsed
            {
                NetplayId = netplayId.HasValue ? netplayId.Value : 0,
                Action = IsSharedExperienceEnabled() && !IsPersonal(instance) ? InteractableAction.Interact : GetActionByInteractable(instance),
                IsPortal = isPortal,
                IsFinalPortal = isFinalPortal,
                IsCryptKey = isCryptKey,
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            var isHost = IsServerMode() ?? false;

            if (instance.GetComponentInChildren<InteractableCoffin>() != null)
            {
                currentCoffin = instance.GetComponentInChildren<InteractableCoffin>();
            }

            if (isHost)
            {
                udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                if (instance.GetComponentInChildren<InteractableCoffin>() != null)
                {
                    currentCoffin.minibossEnemies = new Il2CppSystem.Collections.Generic.HashSet<Enemy>();
                }

                udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);
            }

            if (isPortal || instance.GetComponentInChildren<InteractableBossSpawnerFinal>() != null)
            {
                TransitionToState(GameEvent.PortalOpened);
            }

            if (isFinalPortal)
            {
                // Endless: a final boss's portal leads to the next room, not to the end of the run.
                TransitionToState(endlessRunService.NextRoomKnown ? GameEvent.PortalOpened : GameEvent.FinalPortalOpened);
            }
        }

        private static bool IsPartOfAnObject(BaseInteractable interactable) =>
            interactable.GetComponent<InteractableCharacterFight>() != null
            || interactable.GetComponent<InteractableBoombox>() != null
            || interactable.GetComponent<InteractableCoffin>() != null
            || interactable.GetComponent<InteractableGift>() != null
            || interactable.GetComponent<InteractableCrypt>() != null
            || interactable.GetComponent<InteractableTumbleWeed>() != null
            || interactable.GetComponent<InteractableReviver>() != null
            || interactable.GetComponent<InteractableEgg>() != null
            || interactable.GetComponent<InteractableShadyGuy>() != null
            || interactable.GetComponent<InteractableShrineMoai>() != null
            || interactable.GetComponent<InteractableMicrowave>() != null;

        /// <summary>Everyone can use these for themselves, whoever got there first.</summary>
        private static bool IsPersonal(BaseInteractable interactable) =>
            interactable.GetComponentInChildren<InteractableShadyGuy>() != null || interactable.GetComponentInChildren<InteractableMicrowave>() != null;

        private static InteractableAction GetActionByInteractable(BaseInteractable interactable)
        {
            if (interactable == null) return InteractableAction.Used;

            if (interactable.GetComponentInChildren<InteractableCharacterFight>() != null)
            {
                return InteractableAction.Interact;
            }

            if (interactable.GetComponentInChildren<InteractableChest>() != null)
            {
                return InteractableAction.Destroy;
            }

            if (
                interactable.GetComponentInChildren<InteractableShrineCursed>() != null ||
                interactable.GetComponentInChildren<InteractableShrineGreed>() != null ||
                interactable.GetComponentInChildren<InteractableShrineChallenge>() != null ||
                interactable.GetComponentInChildren<InteractableShrineMagnet>() != null ||
                interactable.GetComponentInChildren<InteractableBossSpawner>() != null ||
                interactable.GetComponentInChildren<InteractablePortal>() != null ||
                interactable.GetComponentInChildren<InteractableBossSpawnerFinal>() != null ||
                interactable.GetComponentInChildren<InteractablePortalFinal>() != null ||
                interactable.GetComponentInChildren<InteractableTumbleWeed>() != null ||
                interactable.GetComponentInChildren<InteractablePot>() != null ||
                interactable.GetComponentInChildren<InteractableBoombox>() != null ||
                interactable.GetComponentInChildren<InteractableDesertGrave>() != null ||
                interactable.GetComponentInChildren<InteractableSkeletonKingStatue>() != null ||
                interactable.GetComponentInChildren<InteractableCryptLeave>() != null ||
                interactable.GetComponentInChildren<InteractableCoffin>() != null ||
                interactable.GetComponentInChildren<InteractableCageKey>() != null ||
                interactable.GetComponentInChildren<InteractableCrypt>() != null ||
                interactable.GetComponentInChildren<InteractableGhostBossLeave>() != null ||
                interactable.GetComponentInChildren<InteractableGift>() != null ||
                interactable.GetComponentInChildren<InteractableGravestone>() != null ||
                interactable.GetComponentInChildren<InteractableReviver>() != null ||
                interactable.GetComponentInChildren<InteractableEgg>() != null
            )
            {
                return InteractableAction.Interact;
            }

            return InteractableAction.Used;
        }

        /// <summary>OB-12. The try stays one level above the helper: its interop call can throw <c>MissingMethodException</c> at JIT time.</summary>
        private void CountInteractableAsUsed(GameObject interactableObj)
        {
            try
            {
                Helpers.InteractableCounterHelper.CountAsUsed(interactableObj);
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    $"[interactable-count] Could not count a replicated interaction: {ex.GetType().Name}: {ex.Message}");
            }
        }

        /// <summary>OB-12. Try placement as in <see cref="CountInteractableAsUsed"/>.</summary>
        private Helpers.InteractableCounterHelper.Snapshot SnapshotInteractableCounter(GameObject interactableObj)
        {
            try
            {
                return Helpers.InteractableCounterHelper.Take(interactableObj);
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    $"[interactable-count] Could not read the counter before dispatch: {ex.GetType().Name}: {ex.Message}");
                return default;
            }
        }

        /// <summary>OB-12. Counts only if the dispatch did not — see the helper for why measured.</summary>
        private void CountInteractableIfDispatchDidNot(
            GameObject interactableObj, Helpers.InteractableCounterHelper.Snapshot before)
        {
            try
            {
                Helpers.InteractableCounterHelper.CountIfDispatchDidNot(interactableObj, before);
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    $"[interactable-count] Could not count a replicated interaction: {ex.GetType().Name}: {ex.Message}");
            }
        }

        /// <summary>A teammate opened a chest: this player gets their own item from it and pays what they can of the price.</summary>
        private void OpenChestForMe(InteractableChest chest, GameObject chestObject)
        {
            var price = Patches.TeamItems.IsFree(chest) ? 0 : chest.GetPrice();
            if (GameManager.Instance.player.IsDead())
            {
                AddChestWindow(chest.chestType);
                if (price > 0)
                {
                    // Pays like everyone else, or being down leaves this player with more gold than the team.
                    var own = GameManager.Instance.player.inventory;
                    own.ChangeGold(-Math.Min(price, own.goldInt));
                    Assets.Scripts.Inventory__Items__Pickups.GoldAndMoney.MoneyUtility.IncreaseChestPrice();
                }

                GameObject.Destroy(chestObject);
                return;
            }

            var inventory = GameManager.Instance.player.inventory;
            var missing = price - inventory.goldInt;
            if (missing > 0)
            {
                AddExactGold(inventory, missing);
            }

            chest.Interact();
        }

        /// <summary>With instant chests this player has theirs in the next frame (EncounterWindowPatches.TakeInstantChests), and it holds up no round.</summary>
        private void AddChestWindow(EChest type)
        {
            var windows = UiManager.Instance.encounterWindows;
            var encounter = ChestUtility.ChestTypeToEncounter(type);
            if (GameManager.Instance.player.IsDead() && lobbySettingsService.SkipsChestAnimation())
            {
                Patches.EncounterWindowPatches.Owe(encounter);
                return;
            }

            windows.AddEncounter(encounter);
        }

        private readonly List<InteractableUsed> usedTooEarly = [];

        /// <summary>
        /// Chests, Moais, balance shrines and pots, which are gone after one use. When two players use one in the same moment, the word of
        /// both can come here in one frame, before the game has taken it away, and this player got it twice.
        /// </summary>
        private readonly HashSet<uint> usedUp = [];

        private static bool IsUsedUp(GameObject what) =>
            what.GetComponent<InteractableChest>() != null || what.GetComponent<InteractablePot>() != null
            || what.GetComponentInChildren<InteractableShrineMoai>() != null || what.GetComponentInChildren<InteractableShrineBalance>() != null;

        private void OnReceivedInteractableUsed(InteractableUsed used)
        {
            // SE-11 / OB-12: drop our own echo (the relay's exclude filter can be empty); it would replay the interaction.
            var localPlayerForEcho = playerManagerService.GetLocalPlayer();
            if (localPlayerForEcho != null && used.OwnerId == localPlayerForEcho.ConnectionId)
            {
                logger.LogDebug(
                    $"OB-12: dropping our own InteractableUsed coming back (owner {used.OwnerId}, " +
                    $"action {used.Action}).");
                return;
            }

            // Two players at two exits in the same moment: this one is on its way already, and ids start over on the next stage.
            if (currentState == State.LoadingNextLevel)
            {
                logger.LogInfo($"[interactable] {used.OwnerId}'s interaction with object {used.NetplayId} came while leaving; skipped.");
                return;
            }

            if (used.IsPortal)
            {
                var bossSpawner = spawnedObjectManagerService.GetSpecific<InteractableBossSpawner>();
                InteractablePortal portal = null;
                if (bossSpawner != null && bossSpawner.portal != null)
                {
                    if (!bossSpawner.portal.activeSelf || !bossSpawner.portal.activeInHierarchy)
                    {
                        bossSpawner.portal.SetActive(true); //We might not received boss death yet, so...
                    }

                    portal = bossSpawner.portal.GetComponent<InteractablePortal>();
                }

                if (portal == null)
                {
                    portal = UnityEngine.Object.FindObjectOfType<InteractablePortal>(true);
                    logger.LogWarning($"[portal] {used.OwnerId} left through one that is not in the list here; {(portal == null ? "there is none" : "took the one in the scene")}.");
                }

                if (portal != null)
                {
                    using (Plugin.SuppressOutbound())
                    {
                        portal.Interact();
                        TransitionToState(GameEvent.PortalOpened);
                    }
                }

                return;
            }

            if (used.IsFinalPortal)
            {
                var finalPortal = UnityEngine.Object.FindObjectOfType<InteractablePortalFinal>(true);
                if (finalPortal != null)
                {
                    // Read before Interact: in Endless that already counts the stage change.
                    var endlessExit = endlessRunService.NextRoomKnown;
                    using (Plugin.SuppressOutbound())
                    {
                        finalPortal.Interact();
                        TransitionToState(endlessExit ? GameEvent.PortalOpened : GameEvent.FinalPortalOpened);
                    }

                    // Falling through would look up object 0 and stall the shared-experience barrier.
                    return;
                }
                else
                {
                    logger.LogWarning("Final Portal not found ?");
                    return;
                }
            }

            if (used.IsCryptKey)
            {
                // Whoever is on an older version names no coffin.
                var ofKey = used.NetplayId == 0 ? null : spawnedObjectManagerService.GetSpawnedObject(used.NetplayId);
                var coffin = ofKey == null ? currentCoffin : ofKey.GetComponentInChildren<InteractableCoffin>() ?? currentCoffin;
                var key = coffin == null || coffin.keyPickup == null ? null : coffin.keyPickup.GetComponentInChildren<InteractableCageKey>();
                if (key != null)
                {
                    coffin.OnInteracted(key, key.Interact());
                }
                else
                {
                    logger.LogWarning("Crypt Key not found ?");
                }
                return;
            }

            var interactableObj = cryptExitId != 0 && used.NetplayId == cryptExitId && RsgController.Instance?.rsgEnd != null
                ? RsgController.Instance.rsgEnd.gameObject
                : spawnedObjectManagerService.GetSpawnedObject(used.NetplayId);

            // It stands in the queue still, for whoever loaded slowly or came back into the run.
            if (interactableObj == null && toSpawns.Any(s => s.Id == used.NetplayId))
            {
                usedTooEarly.Add(used);
                return;
            }

            // Skip, don't join the barrier: a pot or crypt exit opens no window on the sender, which never reports.
            if (interactableObj == null)
            {
                // Mostly a shady guy who left here already.
                logger.LogDebug(
                    $"[interactable] {used.OwnerId}'s interaction with {spawnedObjectManagerService.NameOf(used.NetplayId)} {used.NetplayId} ({used.Action}) "
                    + $"has no match here ({spawnedObjectManagerService.GetAllSpawnedObjects().Count()} registered); skipped.");
                return;
            }

            if (used.Action == InteractableAction.Interact && IsUsedUp(interactableObj) && !usedUp.Add(used.NetplayId))
            {
                logger.LogInfo($"[interactable] {used.OwnerId} used {interactableObj.name} {used.NetplayId} in the same moment as somebody else.");
                return;
            }

            // OB-12: snapshot the tally so the Interact branch can be counted whichever sub-path ran.
            var counterBefore = SnapshotInteractableCounter(interactableObj);

            using (Plugin.SuppressOutbound())
            {
                switch (used.Action)
                {
                    case InteractableAction.Destroy:
                        CountInteractableAsUsed(interactableObj);
                        GameObject.DestroyImmediate(interactableObj);
                        break;
                    case InteractableAction.Used:
                        CountInteractableAsUsed(interactableObj);
                        logger.LogDebug($"Net player used interactable with ID: {used.NetplayId}");
                        break;
                    case InteractableAction.Interact:
                        var shrineBalance = interactableObj.GetComponentInChildren<InteractableShrineBalance>();
                        if (shrineBalance != null)
                        {
                            // Dead or alive.
                            Patches.EncounterWindowPatches.Announce(used.OwnerId, "used a shrine");
                            shrineBalance.Interact();
                            break;
                        }

                        var moai = interactableObj.GetComponentInChildren<InteractableShrineMoai>();
                        if (moai != null)
                        {
                            // Dead or alive.
                            Patches.EncounterWindowPatches.Announce(used.OwnerId, "used a shrine");
                            moai.Interact();
                            break;
                        }

                        var chest = interactableObj.GetComponent<InteractableChest>();
                        if (chest != null)
                        {
                            Patches.EncounterWindowPatches.Announce(used.OwnerId, "opened a chest");
                            OpenChestForMe(chest, interactableObj);
                            break;
                        }

                        var shrineCursed = interactableObj.GetComponent<InteractableShrineCursed>();
                        if (shrineCursed != null)
                        {
                            shrineCursed.Interact();
                            break;
                        }

                        var shrineGreed = interactableObj.GetComponent<InteractableShrineGreed>();
                        if (shrineGreed != null)
                        {
                            shrineGreed.Interact();
                            break;
                        }

                        var shrineChallenge = interactableObj.GetComponent<InteractableShrineChallenge>();
                        if (shrineChallenge != null)
                        {
                            var isHost = IsServerMode() ?? false;
                            if (isHost)
                            {
                                shrineChallenge.Interact();
                            }
                            else
                            {
                                Patches.Interactables.InteractableShrineChallengePatches.ShowDone(shrineChallenge);
                            }

                            break;
                        }

                        var shrineMagnet = interactableObj.GetComponent<InteractableShrineMagnet>();
                        if (shrineMagnet != null)
                        {
                            shrineMagnet.Interact();
                            break;
                        }

                        var bossSpawner = interactableObj.GetComponent<InteractableBossSpawner>();
                        if (bossSpawner != null)
                        {
                            bossSpawner.Interact();
                            break;
                        }

                        var finalBossSpawner = interactableObj.GetComponent<InteractableBossSpawnerFinal>();
                        if (finalBossSpawner != null)
                        {
                            finalBossSpawner.Interact();
                            TransitionToState(GameEvent.PortalOpened);
                            break;
                        }

                        var characterFight = interactableObj.GetComponentInChildren<InteractableCharacterFight>();
                        if (characterFight != null)
                        {
                            characterFight.chargeFx.SetActive(true);
                            interactableObj.SetActive(false);
                            break;
                        }

                        var interactableTumbleWeed = interactableObj.GetComponent<InteractableTumbleWeed>();
                        if (interactableTumbleWeed != null)
                        {
                            playerManagerService.AddGetNetplayerPositionRequest(used.OwnerId);
                            try
                            {
                                interactableTumbleWeed.Interact();
                            }
                            finally
                            {
                                playerManagerService.UnqueueNetplayerPositionRequest();
                            }

                            break;
                        }

                        var interactablePot = interactableObj.GetComponent<InteractablePot>();
                        if (interactablePot != null)
                        {
                            // P1-11: finally, or a throw strands the request and redirects our position reads.
                            playerManagerService.AddGetNetplayerPositionRequest(used.OwnerId);
                            try
                            {
                                interactablePot.Interact();
                            }
                            finally
                            {
                                playerManagerService.UnqueueNetplayerPositionRequest();
                            }
                            break;
                        }

                        var interactableBoombox = interactableObj.GetComponentInChildren<InteractableBoombox>();
                        if (interactableBoombox != null)
                        {
                            interactableBoombox.Interact();
                            break;
                        }

                        var interactableDesertGrave = interactableObj.GetComponentInChildren<InteractableDesertGrave>();
                        if (interactableDesertGrave != null)
                        {
                            interactableDesertGrave.Interact();
                            interactableObj.SetActive(false);
                            break;
                        }

                        var interactableSkeletonKingStatue = interactableObj.GetComponentInChildren<InteractableSkeletonKingStatue>();
                        if (interactableSkeletonKingStatue != null)
                        {
                            interactableSkeletonKingStatue.Interact();
                            interactableObj.SetActive(false);
                            break;
                        }

                        var interactableCryptLeave = interactableObj.GetComponentInChildren<InteractableCryptLeave>();
                        if (interactableCryptLeave != null)
                        {
                            interactableCryptLeave.Interact();
                            break;
                        }

                        var interactableCoffin = interactableObj.GetComponentInChildren<InteractableCoffin>();
                        if (interactableCoffin != null)
                        {
                            interactableCoffin.Interact();
                            currentCoffin = interactableCoffin;

                            if (IsServerMode() == false)
                            {
                                currentCoffin.minibossEnemies = new Il2CppSystem.Collections.Generic.HashSet<Enemy>();
                            }
                            break;
                        }

                        var interactableCrypt = interactableObj.GetComponentInChildren<InteractableCrypt>();
                        if (interactableCrypt != null)
                        {
                            // It was open for them, so it is for the team: whoever missed a key would be left behind here.
                            var items = GameManager.Instance.player.inventory.itemInventory;
                            for (var missing = 0; missing < 4 && !interactableCrypt.IsOpen(); missing++)
                            {
                                items.AddItem(Assets.Scripts.Inventory__Items__Pickups.Items.EItem.CryptKey);
                            }

                            interactableCrypt.Interact();
                            break;
                        }

                        var interactableGhostBossLeave = interactableObj.GetComponentInChildren<InteractableGhostBossLeave>();
                        if (interactableGhostBossLeave != null)
                        {
                            interactableGhostBossLeave.isBossDead |= IsServerMode() == false; // it was for the host, who knows best
                            interactableGhostBossLeave.Interact();
                            break;
                        }

                        var interactableGift = interactableObj.GetComponentInChildren<InteractableGift>();
                        if (interactableGift != null)
                        {
                            interactableGift.Interact();
                            break;
                        }

                        var interactableGravestone = interactableObj.GetComponentInChildren<InteractableGravestone>();
                        if (interactableGravestone != null)
                        {
                            interactableGravestone.Interact();
                            break;
                        }

                        var interactableEgg = interactableObj.GetComponentInChildren<InteractableEgg>();
                        if (interactableEgg != null)
                        {
                            var isHost = IsServerMode() ?? false;
                            if (isHost)
                            {
                                interactableEgg.Interact();
                            }
                            else
                            {
                                interactableEgg.done = true;
                                interactableEgg.breakFx.SetActive(true);
                                GameObject.Destroy(interactableObj);
                            }
                            break;
                        }

                        // Something only for whoever took it, like a quest's banana.
                        logger.LogInfo($"[interactable] {used.OwnerId} used {interactableObj.name}; nothing to do here.");

                        break;
                }
            }

            // OB-12: outside the switch so Interact counts exactly once whichever exit ran.
            if (used.Action == InteractableAction.Interact)
            {
                CountInteractableIfDispatchDidNot(interactableObj, counterBefore);
            }
        }

        /// <summary>FIX P2-3. P0-1: occupancy check before the write, or a rejected charger overwrites the current one.</summary>
        /// <returns>True when the vanilla charge start should run locally.</returns>
        /// <param name="replayOnEveryPeer">
        /// Safe only for an idempotent trigger: <c>ChargeShrine$$OnTriggerEnter</c> returns early if charging.
        /// Pylon and lamp are <b>UNVERIFIED</b>, so they pass <c>false</c>.
        /// </param>
        private bool HandleChargingStart(
            uint netplayId,
            ConcurrentDictionary<uint, ICollection<uint>> chargingPlayers,
            IGameNetworkMessage message,
            string label,
            bool replayOnEveryPeer = false)
        {
            var isHost = IsServerMode() ?? false;

            if (!isHost)
            {
                udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);
                return false;
            }

            var localId = playerManagerService.GetLocalPlayer().ConnectionId;

            if (chargingPlayers.TryGetValue(netplayId, out var chargers)
                && chargers != null && chargers.Count > 0)
            {
                logger.LogDebug(
                    $"Another player is already charging this {label} {netplayId}. Preventing re "
                    + $"trigger. Chargers: [{string.Join(", ", chargers)}], joining: {localId}.");

                // Record the second charger, or their stop is later ignored.
                if (!chargers.Contains(localId))
                {
                    chargers.Add(localId);
                }

                if (replayOnEveryPeer)
                {
                    udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
                }

                return false;
            }

            chargingPlayers[netplayId] = [localId];

            udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);

            return true;
        }

        /// <summary>FIX P2-3. P0-2: a stop can arrive with no recorded start.</summary>
        /// <returns>True when this was the last charger.</returns>
        private bool HandleChargingStop(
            uint netplayId,
            ConcurrentDictionary<uint, ICollection<uint>> chargingPlayers,
            IGameNetworkMessage message,
            string label)
        {
            var isHost = IsServerMode() ?? false;

            if (!isHost)
            {
                udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);
                return false;
            }

            if (!chargingPlayers.TryGetValue(netplayId, out var chargers)
                || chargers == null || chargers.Count == 0)
            {
                logger.LogInfo(
                    $"No one is charging this {label} {netplayId}; ignoring stop from "
                    + $"{playerManagerService.GetLocalPlayer()?.ConnectionId}.");
                return false;
            }

            chargers.Remove(playerManagerService.GetLocalPlayer().ConnectionId);

            if (chargers.Count > 0)
            {
                // Ids logged: a never-removed charger makes the object charge forever.
                logger.LogDebug(
                    $"Another player is still charging this {label} {netplayId}. Preventing stop "
                    + $"trigger. Remaining chargers: [{string.Join(", ", chargers)}].");
                return false;
            }

            udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);

            return true;
        }

        /// <summary>Host, out of the ring of something that is finished: every step over its edge told the whole team.</summary>
        private bool HasNothingToStop(uint netplayId, ConcurrentDictionary<uint, ICollection<uint>> chargingPlayers) =>
            (IsServerMode() ?? false) && !(chargingPlayers.TryGetValue(netplayId, out var chargers) && chargers?.Count > 0);

        public bool OnStartingToChargingShrine(uint shrineNetplayId)
        {
            IGameNetworkMessage message = new StartingChargingShrine
            {
                ShrineNetplayId = shrineNetplayId,
                PlayerChargingId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            var shouldRunVanilla = HandleChargingStart(shrineNetplayId, shrineChargingPlayers, message, "shrine", replayOnEveryPeer: true);
            BroadcastChargerCount(shrineNetplayId, shrineChargingPlayers);

            return shouldRunVanilla;
        }

        /// <summary>
        /// Duo Shrines (and pylons and lamps), host only. Must be sent after StartingChargingShrine (both ReliableOrdered): a
        /// replayed OnTriggerEnter resets the required time, so the count has to land second.
        /// </summary>
        private void BroadcastChargerCount(uint shrineNetplayId, ConcurrentDictionary<uint, ICollection<uint>> chargingPlayers)
        {
            if (!(IsServerMode() ?? false) || !lobbySettingsService.ShrineDuoBoost)
            {
                return;
            }

            var count = 0;
            if (chargingPlayers.TryGetValue(shrineNetplayId, out var chargers) && chargers != null)
            {
                count = chargers.Count;
            }

            var message = new ShrineChargersChanged
            {
                ShrineNetplayId = shrineNetplayId,
                ChargerCount = (byte)Math.Min(count, byte.MaxValue),
                SpeedMultiplier = Math.Max(1, count), // three players are as fast as three shrines apart
            };

            udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
            ApplyShrineChargeSpeed(message);
        }

        private void OnReceivedShrineChargersChanged(ShrineChargersChanged changed)
        {
            ApplyShrineChargeSpeed(changed);
        }

        /// <summary>
        /// <c>ChargeShrine$$Update</c> (VA 0x1804C2E20) adds <c>dt / currentChargeTime</c> (0x5C) to <c>chargeProgress</c> (0x60).
        /// <c>FindChargeTime</c> (VA 0x1804C22A0) resets it from <c>chargeTime</c> (0x58) + Wrench, so the divide never compounds.
        /// </summary>
        private void ApplyShrineChargeSpeed(ShrineChargersChanged changed)
        {
            var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(changed.ShrineNetplayId);
            var shrine = spawnedObj != null ? spawnedObj.GetComponent<ChargeShrine>() : null;
            var pylon = spawnedObj != null && shrine == null ? spawnedObj.GetComponent<BossPylon>() : null;
            var lamp = spawnedObj != null && shrine == null && pylon == null ? spawnedObj.GetComponent<BossLamp>() : null;
            var speed = Math.Max(1f, changed.SpeedMultiplier);

            // Much the same code in all three, but nothing they share by type.
            string what;
            float required;
            UnityEngine.UI.Image circle;
            if (shrine != null)
            {
                shrine.FindChargeTime();
                (what, required, circle) = ("shrine", shrine.currentChargeTime /= speed, shrine.circleProgress);
            }
            else if (pylon != null)
            {
                pylon.FindChargeTime();
                (what, required, circle) = ("pylon", pylon.currentChargeTime /= speed, pylon.circleProgress);
            }
            else if (lamp != null)
            {
                (what, required, circle) = ("lamp", lamp.chargeTime = gameBalanceService.GetBossLampRequiredCharge() / speed, lamp.circleProgress);
            }
            else
            {
                return;
            }

            DuoMark.Set(circle, speed);
            logger.LogDebug($"[shrine-duo] {what} {changed.ShrineNetplayId}: {changed.ChargerCount} charging, x{speed:F2}, required {required:F2}s.");
        }

        /// <summary>Host. Whoever is gone or down sends no stop, so whatever they were charging would charge on without them.</summary>
        private void RemoveCharger(uint connectionId)
        {
            foreach (var entry in shrineChargingPlayers)
            {
                if (entry.Value != null && entry.Value.Contains(connectionId))
                {
                    OnReceivedStoppingChargingShrine(new StoppingChargingShrine { ShrineNetplayId = entry.Key, PlayerChargingId = connectionId });
                }
            }

            foreach (var entry in pylonChargingPlayers)
            {
                if (entry.Value != null && entry.Value.Contains(connectionId))
                {
                    OnReceivedStoppingChargingPylon(new StoppingChargingPylon { PylonNetplayId = entry.Key, PlayerChargingId = connectionId });
                }
            }

            foreach (var entry in lampsChargingPlayers)
            {
                if (entry.Value != null && entry.Value.Contains(connectionId))
                {
                    OnReceivedStoppingChargingLamp(new StoppingChargingLamp { LampNetplayId = entry.Key, PlayerChargingId = connectionId });
                }
            }
        }

        private void OnReceivedStartingToChargingShrine(StartingChargingShrine shrine)
        {
            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                // FIX P0-1 / P2-2 — see OnStartingToChargingShrine.
                if (shrineChargingPlayers.TryGetValue(shrine.ShrineNetplayId, out var chargers)
                    && chargers != null && chargers.Count > 0)
                {
                    // Record the joiner and still broadcast, so every peer runs its trigger visuals.
                    if (!chargers.Contains(shrine.PlayerChargingId))
                    {
                        chargers.Add(shrine.PlayerChargingId);
                    }

                    logger.LogInfo(
                        $"Shrine {shrine.ShrineNetplayId}: {shrine.PlayerChargingId} joined an "
                        + $"in-progress charge. Chargers: [{string.Join(", ", chargers)}].");

                    udpClientService.SendToAllClients(shrine, NetDelivery.ReliableOrdered);
                    BroadcastChargerCount(shrine.ShrineNetplayId, shrineChargingPlayers);
                    return;
                }

                shrineChargingPlayers[shrine.ShrineNetplayId] = [shrine.PlayerChargingId];

                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(shrine.ShrineNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Spawned object not found in SpawnedObjectManagerService when processing OnReceivedStartingToChargingShrine.");
                    return;
                }

                var shrineObj = spawnedObj.GetComponent<ChargeShrine>();
                if (shrineObj == null)
                {
                    logger.LogWarning("ChargeShrine component not found on spawned object when processing OnReceivedStartingToChargingShrine.");
                    return;
                }


                using (Plugin.SuppressOutbound())
                {
                    shrineObj.OnTriggerEnter();
                }

                udpClientService.SendToAllClients(shrine, NetDelivery.ReliableOrdered);
                BroadcastChargerCount(shrine.ShrineNetplayId, shrineChargingPlayers);
            }
            else
            {

                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(shrine.ShrineNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Spawned object not found in SpawnedObjectManagerService when processing OnReceivedStartingToChargingShrine.");
                    return;
                }

                var shrineObj = spawnedObj.GetComponent<ChargeShrine>();
                if (shrineObj == null)
                {
                    logger.LogWarning("ChargeShrine component not found on spawned object when processing OnReceivedStartingToChargingShrine.");
                    return;
                }

                using (Plugin.SuppressOutbound())
                {
                    shrineObj.OnTriggerEnter();
                }

            }
        }

        public bool OnStoppingChargingShrine(uint shrineNetplayId)
        {
            if (HasNothingToStop(shrineNetplayId, shrineChargingPlayers))
            {
                return false;
            }

            IGameNetworkMessage message = new StoppingChargingShrine
            {
                ShrineNetplayId = shrineNetplayId,
                PlayerChargingId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            var shouldRunVanilla = HandleChargingStop(shrineNetplayId, shrineChargingPlayers, message, "shrine");
            BroadcastChargerCount(shrineNetplayId, shrineChargingPlayers);

            return shouldRunVanilla;
        }

        private void OnReceivedStoppingChargingShrine(StoppingChargingShrine shrine)
        {
            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                // FIX P0-2 / P2-2 — see OnStoppingChargingShrine.
                if (!shrineChargingPlayers.TryGetValue(shrine.ShrineNetplayId, out var chargers)
                    || chargers == null || chargers.Count == 0)
                {
                    return;
                }

                var removed = chargers.Remove(shrine.PlayerChargingId);

                // Logged: a stop for an unrecorded charger is what leaves a set non-empty forever.
                logger.LogInfo(
                    $"Shrine {shrine.ShrineNetplayId}: {shrine.PlayerChargingId} stopped charging "
                    + $"(was recorded: {removed}). Remaining: [{string.Join(", ", chargers)}].");

                BroadcastChargerCount(shrine.ShrineNetplayId, shrineChargingPlayers);

                if (chargers.Count > 0)
                {
                    return;
                }

                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(shrine.ShrineNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Spawned object not found in SpawnedObjectManagerService when processing OnReceivedStoppingChargingShrine.");
                    return;
                }

                var shrineObj = spawnedObj.GetComponent<ChargeShrine>();
                if (shrineObj == null)
                {
                    logger.LogWarning("ChargeShrine component not found on spawned object when processing OnReceivedStoppingChargingShrine.");
                    return;
                }


                using (Plugin.SuppressOutbound())
                {
                    shrineObj.OnTriggerExit();
                }

                udpClientService.SendToAllClients(shrine, NetDelivery.ReliableOrdered);
            }
            else
            {
                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(shrine.ShrineNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Spawned object not found in SpawnedObjectManagerService when processing OnReceivedStoppingChargingShrine.");
                    return;
                }

                var shrineObj = spawnedObj.GetComponent<ChargeShrine>();
                if (shrineObj == null)
                {
                    logger.LogWarning("ChargeShrine component not found on spawned object when processing OnReceivedStoppingChargingShrine.");
                    return;
                }

                using (Plugin.SuppressOutbound())
                {
                    shrineObj.OnTriggerExit();
                }

            }
        }

        public void OnEnemyExploder(Enemy enemy)
        {
            var enemySpawned = enemyManagerService.GetEnemyByReference(enemy);
            if (enemySpawned.Value == null)
            {
                logger.LogWarning("Enemy not found in EnemyManagerService when processing OnEnemyExploder.");
                return;
            }

            IGameNetworkMessage message = new EnemyExploder
            {
                EnemyId = enemySpawned.Key,
                SenderId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);
            }
        }

        private void OnReceivedEnemyExploder(EnemyExploder exploder)
        {
            var enemy = enemyManagerService.GetEnemyById(exploder.EnemyId);
            if (enemy == null)
            {
                logger.LogWarning("Enemy not found when processing OnReceivedEnemyExploder.");
                return;
            }

            // FIX (P1-10, P0-6): restored in finally so a throw cannot latch the flag.
            Plugin.CAN_ENEMY_EXPLODE = true;
            try
            {
                EffectManager.Instance.ExploderEnemy(enemy);
            }
            finally
            {
                Plugin.CAN_ENEMY_EXPLODE = false;
                enemyManagerService.RemoveEnemyById(exploder.EnemyId);
            }
        }

        public void OnSpawnedEnemySpecialAttack(Enemy enemy, EnemySpecialAttack attack)
        {
            var enemySpawned = enemyManagerService.GetEnemyByReference(enemy);
            if (enemySpawned.Value == null)
            {
                return;
            }

            var targetId = DynamicData.For(enemy).Get<uint?>("targetId");
            if (targetId == null)
            {
                logger.LogWarning("Enemy has no targetId when processing OnSpawnedEnemySpecialAttack.");
                return;
            }


            // FIX P1-4 / P1-6: one allocation, and null instead of a throw when nobody is alive.
            var randomTargetId = playerManagerService.GetRandomPlayerAliveConnectionId();
            if (!randomTargetId.HasValue)
            {
                return; // nobody alive to target — the run is over
            }

            DynamicData.For(enemy).Set("targetId", randomTargetId.Value); //Random target

            IGameNetworkMessage message = new SpawnedEnemySpecialAttack
            {
                EnemyId = enemySpawned.Key,
                AttackName = attack.attackName,
                TargetId = randomTargetId.Value
            };

            udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
        }

        private void OnReceivedSpawnedEnemySpecialAttack(SpawnedEnemySpecialAttack attack)
        {
            var enemy = enemyManagerService.GetEnemyById(attack.EnemyId);
            if (enemy == null)
            {
                logger.LogWarning("Enemy not found in EnemyManagerService when processing OnReceivedSpawnedEnemySpecialAttack.");
                return;
            }

            if (enemy.specialAttackController == null)
            {
                logger.LogWarning("EnemySpecialAttackController is null on enemy when processing OnReceivedSpawnedEnemySpecialAttack.");
                return;
            }

            EnemySpecialAttack specialAttack = null;
            foreach (var specialAtt in enemy.specialAttackController.attacks)
            {
                if (specialAtt.attackName == attack.AttackName)
                {
                    specialAttack = specialAtt;
                    break;
                }
            }

            if (specialAttack == null)
            {
                logger.LogWarning("EnemySpecialAttack not found on enemy when processing OnReceivedSpawnedEnemySpecialAttack.");
                return;
            }

            DynamicData.For(enemy).Set("targetId", attack.TargetId); //Target might have changed

            // FIX (P1-10, P0-6): restored in finally so a throw cannot latch the flag.
            Plugin.CAN_ENEMY_USE_SPECIAL_ATTACK = true;
            try
            {
                enemy.specialAttackController.UseSpecialAttack(specialAttack);
            }
            finally
            {
                Plugin.CAN_ENEMY_USE_SPECIAL_ATTACK = false;
            }
        }

        public bool IsLoadingNextLevel()
        {
            return currentState == State.LoadingNextLevel;
        }

        public bool OnStartingToChargingPylon(uint pylonNetplayId)
        {
            IGameNetworkMessage message = new StartingChargingPylon
            {
                PylonNetplayId = pylonNetplayId,
                PlayerChargingId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            var shouldRunVanilla = HandleChargingStart(pylonNetplayId, pylonChargingPlayers, message, "pylon");
            BroadcastChargerCount(pylonNetplayId, pylonChargingPlayers);

            return shouldRunVanilla;
        }

        public void ForgetPylonChargers() => pylonChargingPlayers.Clear();

        private void OnReceivedStartingToChargingPylon(StartingChargingPylon pylon)
        {
            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                // FIX P0-1 / P2-2 — see OnStartingToChargingShrine.
                if (pylonChargingPlayers.TryGetValue(pylon.PylonNetplayId, out var chargers)
                    && chargers != null && chargers.Count > 0)
                {
                    // Recorded, or it would stop when the first one steps off while this one still stands in it.
                    if (!chargers.Contains(pylon.PlayerChargingId))
                    {
                        chargers.Add(pylon.PlayerChargingId);
                    }

                    BroadcastChargerCount(pylon.PylonNetplayId, pylonChargingPlayers);
                    return;
                }

                pylonChargingPlayers[pylon.PylonNetplayId] = [pylon.PlayerChargingId];

                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(pylon.PylonNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Pylon object not found in SpawnedObjectManagerService when processing OnReceivedStartingToChargingPylon.");
                    return;
                }

                var pylonObj = spawnedObj.GetComponent<BossPylon>();
                if (pylonObj == null)
                {
                    logger.LogWarning("Pylon component not found on spawned object when processing OnReceivedStartingToChargingPylon.");
                    return;
                }


                using (Plugin.SuppressOutbound())
                {
                    pylonObj.OnTriggerEnter();
                }

                udpClientService.SendToAllClients(pylon, NetDelivery.ReliableOrdered);
                BroadcastChargerCount(pylon.PylonNetplayId, pylonChargingPlayers);
            }
            else
            {

                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(pylon.PylonNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Pylon object not found in SpawnedObjectManagerService when processing OnReceivedStartingToChargingPylon.");
                    return;
                }

                var pylonObj = spawnedObj.GetComponent<BossPylon>();
                if (pylonObj == null)
                {
                    logger.LogWarning("Pylon component not found on spawned object when processing OnReceivedStartingToChargingPylon.");
                    return;
                }

                using (Plugin.SuppressOutbound())
                {
                    pylonObj.OnTriggerEnter();
                }

            }
        }

        public bool OnStartingToChargingLamp(uint lampNetplayId)
        {
            IGameNetworkMessage message = new StartingChargingLamp
            {
                LampNetplayId = lampNetplayId,
                PlayerChargingId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            var shouldRunVanilla = HandleChargingStart(lampNetplayId, lampsChargingPlayers, message, "lamp");
            BroadcastChargerCount(lampNetplayId, lampsChargingPlayers);

            return shouldRunVanilla;
        }

        private void OnReceivedStartingToChargingLamp(StartingChargingLamp lamp)
        {
            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                // FIX P0-1 / P2-2 — see OnStartingToChargingShrine.
                if (lampsChargingPlayers.TryGetValue(lamp.LampNetplayId, out var chargers)
                    && chargers != null && chargers.Count > 0)
                {
                    // Recorded, or it would stop when the first one steps off while this one still stands in it.
                    if (!chargers.Contains(lamp.PlayerChargingId))
                    {
                        chargers.Add(lamp.PlayerChargingId);
                    }

                    BroadcastChargerCount(lamp.LampNetplayId, lampsChargingPlayers);
                    return;
                }

                lampsChargingPlayers[lamp.LampNetplayId] = [lamp.PlayerChargingId];

                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(lamp.LampNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Lamp object not found in SpawnedObjectManagerService when processing OnReceivedStartingToChargingLamp.");
                    return;
                }

                var lampObj = spawnedObj.GetComponent<BossLamp>();
                if (lampObj == null)
                {
                    logger.LogWarning("Lamp component not found on spawned object when processing OnReceivedStartingToChargingLamp.");
                    return;
                }


                using (Plugin.SuppressOutbound())
                {
                    lampObj.OnTriggerEnter();
                }

                udpClientService.SendToAllClients(lamp, NetDelivery.ReliableOrdered);
                BroadcastChargerCount(lamp.LampNetplayId, lampsChargingPlayers);
            }
            else
            {

                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(lamp.LampNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Lamp object not found in SpawnedObjectManagerService when processing OnReceivedStartingToChargingLamp.");
                    return;
                }

                var lampObj = spawnedObj.GetComponent<BossLamp>();
                if (lampObj == null)
                {
                    logger.LogWarning("Lamp component not found on spawned object when processing OnReceivedStartingToChargingLamp.");
                    return;
                }

                using (Plugin.SuppressOutbound())
                {
                    lampObj.OnTriggerEnter();
                }

            }
        }

        public bool OnStoppingChargingPylon(uint pylonNetplayId)
        {
            if (HasNothingToStop(pylonNetplayId, pylonChargingPlayers))
            {
                return false;
            }

            // Pylon-only log, kept at the call site (P2-3).
            logger.LogInfo($"Player {playerManagerService.GetLocalPlayer().ConnectionId} stopping charging pylon {pylonNetplayId}");

            IGameNetworkMessage message = new StoppingChargingPylon
            {
                PylonNetplayId = pylonNetplayId,
                PlayerChargingId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            var shouldRunVanilla = HandleChargingStop(pylonNetplayId, pylonChargingPlayers, message, "pylon");
            BroadcastChargerCount(pylonNetplayId, pylonChargingPlayers);

            return shouldRunVanilla;
        }

        private void OnReceivedStoppingChargingPylon(StoppingChargingPylon pylon)
        {
            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                // FIX P0-2 / P2-2 — see OnStoppingChargingShrine.
                if (!pylonChargingPlayers.TryGetValue(pylon.PylonNetplayId, out var chargers)
                    || chargers == null || chargers.Count == 0)
                {
                    return;
                }

                chargers.Remove(pylon.PlayerChargingId);
                BroadcastChargerCount(pylon.PylonNetplayId, pylonChargingPlayers);

                if (chargers.Count > 0)
                {
                    return;
                }

                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(pylon.PylonNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Spawned Pylon not found in SpawnedObjectManagerService when processing OnReceivedStoppingChargingPylon.");
                    return;
                }

                var pylonObj = spawnedObj.GetComponent<BossPylon>();
                if (pylonObj == null)
                {
                    logger.LogWarning("Pylon component not found on spawned object when processing OnReceivedStoppingChargingPylon.");
                    return;
                }


                using (Plugin.SuppressOutbound())
                {
                    pylonObj.OnTriggerExit();
                }

                udpClientService.SendToAllClients(pylon, NetDelivery.ReliableOrdered);
            }
            else
            {
                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(pylon.PylonNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Spawned pylon not found in SpawnedObjectManagerService when processing OnReceivedStoppingChargingPylon.");
                    return;
                }

                var pylonObj = spawnedObj.GetComponent<BossPylon>();
                if (pylonObj == null)
                {
                    logger.LogWarning("Pylon component not found on spawned object when processing OnReceivedStoppingChargingPylon.");
                    return;
                }

                using (Plugin.SuppressOutbound())
                {
                    pylonObj.OnTriggerExit();
                }
            }
        }

        public bool OnStoppingChargingLamp(uint lampNetplayId)
        {
            if (HasNothingToStop(lampNetplayId, lampsChargingPlayers))
            {
                return false;
            }

            IGameNetworkMessage message = new StoppingChargingLamp
            {
                LampNetplayId = lampNetplayId,
                PlayerChargingId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            var shouldRunVanilla = HandleChargingStop(lampNetplayId, lampsChargingPlayers, message, "lamp");
            BroadcastChargerCount(lampNetplayId, lampsChargingPlayers);

            return shouldRunVanilla;
        }

        private void OnReceivedStoppingChargingLamp(StoppingChargingLamp lamp)
        {
            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                // FIX P0-2 / P2-2 — see OnStoppingChargingShrine.
                if (!lampsChargingPlayers.TryGetValue(lamp.LampNetplayId, out var chargers)
                    || chargers == null || chargers.Count == 0)
                {
                    return;
                }

                chargers.Remove(lamp.PlayerChargingId);
                BroadcastChargerCount(lamp.LampNetplayId, lampsChargingPlayers);

                if (chargers.Count > 0)
                {
                    return;
                }

                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(lamp.LampNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Spawned Lamp not found in SpawnedObjectManagerService when processing OnReceivedStoppingChargingLamp.");
                    return;
                }

                var lampObj = spawnedObj.GetComponent<BossLamp>();
                if (lampObj == null)
                {
                    logger.LogWarning("Lamp component not found on spawned object when processing OnReceivedStoppingChargingLamp.");
                    return;
                }


                using (Plugin.SuppressOutbound())
                {
                    lampObj.OnTriggerExit();
                }

                udpClientService.SendToAllClients(lamp, NetDelivery.ReliableOrdered);
            }
            else
            {
                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(lamp.LampNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Spawned lamp not found in SpawnedObjectManagerService when processing OnReceivedStoppingChargingLamp.");
                    return;
                }

                var lampObj = spawnedObj.GetComponent<BossLamp>();
                if (lampObj == null)
                {
                    logger.LogWarning("Lamp component not found on spawned object when processing OnReceivedStoppingChargingLamp.");
                    return;
                }

                using (Plugin.SuppressOutbound())
                {
                    lampObj.OnTriggerExit();
                }
            }
        }

        public void OnFinalBossOrbsSpawned(Orb orb)
        {
            var nexts = finalBossOrbManagerService.GetNextTargetAndOrbId();

            if (nexts == null)
            {
                logger.LogWarning("No target found for final boss orb spawn.");
                return;
            }

            while (nexts != null)
            {
                (var nextTarget, var orbId) = nexts;

                IGameNetworkMessage message = new FinalBossOrbSpawned
                {
                    OrbType = orb,
                    Target = nextTarget,
                    OrbId = orbId
                };

                udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered); // its end must not overtake it

                nexts = finalBossOrbManagerService.GetNextTargetAndOrbId();
            }

            finalBossOrbManagerService.ClearQueueNextTarget();
        }

        private void OnReceivedFinalBossOrbsSpawned(FinalBossOrbSpawned spawned)
        {
            var boss = MusicController.Instance?.finalFightController?.boss;
            if (boss == null)
            {
                return; // dead here already
            }

            var bossPosition = boss.transform.position;

            switch (spawned.OrbType)
            {
                case Orb.Bleed:
                    var gameObject = GameObject.Instantiate(MusicController.Instance.finalFightController.orbBleed);
                    gameObject.transform.position = new Vector3(bossPosition.x, bossPosition.y, bossPosition.z);
                    var orbBleed = gameObject.GetComponent<BossOrbBleed>();
                    orbBleed.isFired = false;
                    orbBleed.Set(MusicController.Instance.finalFightController.boss, MusicController.Instance.finalFightController.currentPhase, MusicController.Instance.finalFightController.currentPhase + 1, 1);

                    var interpolator = gameObject.AddComponent<BossOrbInterpolator>();
                    interpolator.Initialize(gameObject);
                    finalBossOrbManagerService.SetOrbTarget(spawned.Target, gameObject, spawned.OrbId);

                    break;
                case Orb.Following:
                    var gameObjectF = GameObject.Instantiate(MusicController.Instance.finalFightController.orbFollowing);
                    gameObjectF.transform.position = new Vector3(bossPosition.x, bossPosition.y, bossPosition.z);
                    var orbFollowing = gameObjectF.GetComponent<BossOrb>();
                    orbFollowing.isFired = false;
                    orbFollowing.Set(1, MusicController.Instance.finalFightController.currentPhase, MusicController.Instance.finalFightController.boss, 1, 1);

                    var interpolatorF = gameObjectF.AddComponent<BossOrbInterpolator>();
                    interpolatorF.Initialize(gameObjectF);
                    finalBossOrbManagerService.SetOrbTarget(spawned.Target, gameObjectF, spawned.OrbId);

                    break;
                case Orb.Shooty:
                    var gameObjectS = GameObject.Instantiate(MusicController.Instance.finalFightController.orbShooty);
                    gameObjectS.transform.position = new Vector3(bossPosition.x, bossPosition.y, bossPosition.z);
                    var orbShooty = gameObjectS.GetComponent<BossOrbShooty>();
                    orbShooty.isFired = false;
                    orbShooty.Set(MusicController.Instance.finalFightController.boss, MusicController.Instance.finalFightController.currentPhase, MusicController.Instance.finalFightController.currentPhase + 1, 1);

                    var interpolatorS = gameObjectS.AddComponent<BossOrbInterpolator>();
                    interpolatorS.Initialize(gameObjectS);
                    finalBossOrbManagerService.SetOrbTarget(spawned.Target, gameObjectS, spawned.OrbId);

                    break;
            }
        }


        private void OnReceivedFinalBossOrbsUpdate(IEnumerable<BossOrbModel> bossOrbs)
        {
            var now = Time.timeAsDouble;
            foreach (var bossOrb in bossOrbs)
            {
                var obj = finalBossOrbManagerService.GetOrbById(bossOrb.Id);
                if (obj == null)
                {
                    continue;
                }

                var interpolator = obj.GetComponent<BossOrbInterpolator>();
                if (interpolator == null)
                {
                    continue;
                }

                var snapshot = new BossOrbSnapshot
                {
                    Timestamp = now,
                    Position = Quantizer.Dequantize(bossOrb.Position),
                };

                interpolator.AddSnapshot(snapshot);
            }
        }

        public void OnFinalBossOrbDestroyed(uint removed)
        {
            IGameNetworkMessage message = new FinalBossOrbDestroyed
            {
                OrbId = removed,
                SenderId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);
            }
        }

        private void OnReceivedFinalBossOrbDestroyed(FinalBossOrbDestroyed destroyed)
        {
            var orbObj = finalBossOrbManagerService.GetOrbById(destroyed.OrbId);
            if (orbObj != null)
            {
                finalBossOrbManagerService.RemoveOrbTarget(orbObj);
                GameObject.Destroy(orbObj);
            }
            else
            {
                logger.LogDebug($"Failed to destroy orb with id {destroyed.OrbId} as its not found");
            }
        }

        public void OnSwarmEvent(TimelineEvent currentEvent)
        {
            IGameNetworkMessage message = new StartedSwarmEvent
            {
                Duration = currentEvent.duration,
            };

            udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
        }

        private void OnReceivedSwarmEvent(StartedSwarmEvent startedSwarmEvent)
        {
            var timeline = new TimelineEvent
            {
                duration = startedSwarmEvent.Duration,
                enemies = new Il2CppSystem.Collections.Generic.List<EEnemy>(),
                eTimelineEvent = ETimelineEvent.ESwarm
            };
            EnemyManager.Instance.summonerController.EventSwarm(timeline);
        }

        private void OnReceivedGameOver(GameOver over)
        {
            stateBroadcastService.GameOver();
            TransitionToState(GameEvent.GameOver);
        }

        public void OnPlayerDied()
        {
            var localPlayer = playerManagerService.GetLocalPlayer();

            if (localPlayer.Hp == 0)
            {
                return;
            }

            localPlayer.Hp = 0;
            TeamStats.Downs++;
            playerManagerService.UpdatePlayer(localPlayer);
            Patches.PlayerHealthPatches.IsLocalPlayerDown = true;
            ShowLocalPlayer(false);
            Patches.EncounterWindowPatches.LeavePersonalWindow();

            var isHost = IsServerMode() ?? false;
            var playerId = localPlayer.ConnectionId;

            IGameNetworkMessage diedMessage = new PlayerDied
            {
                PlayerId = localPlayer.ConnectionId
            };

            if (!isHost)
            {
                udpClientService.SendToHost(diedMessage, NetDelivery.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToAllClients(diedMessage, NetDelivery.ReliableOrdered);

                RemoveCharger(playerId);
                MoveEnemiesOff(playerId);
                SpawnReviver(GameManager.Instance.player.transform.position, localPlayer.ConnectionId);
            }
        }

        private void OnReceivedPlayerDied(PlayerDied died)
        {
            var isServer = IsServerMode() ?? false;
            if (isServer)
            {
                var diedPlayer = playerManagerService.GetPlayer(died.PlayerId);
                if (diedPlayer == null)
                {
                    logger.LogWarning("Died player not found in PlayerManagerService when processing OnReceivedPlayerDied.");
                    return;
                }

                diedPlayer.Hp = 0;
                playerManagerService.UpdatePlayer(diedPlayer);
                TellAbout(died.PlayerId, isDown: true);

                // Even without a body here: the others have to hear of it, and without a grave nobody could bring them back.
                var netPlayer = playerManagerService.GetNetPlayerByNetplayId(died.PlayerId);
                var fellAt = netPlayer != null && netPlayer.Model != null ? netPlayer.Model.transform.position : Quantizer.Dequantize(diedPlayer.Position);
                if (netPlayer != null)
                {
                    netPlayer.OnDied();
                }

                IGameNetworkMessage diedMessage = new PlayerDied
                {
                    PlayerId = died.PlayerId
                };

                udpClientService.SendToAllClients(diedMessage, NetDelivery.ReliableOrdered);


                RemoveCharger(died.PlayerId);
                MoveEnemiesOff(died.PlayerId);
                if (InteractableReviver.Of(died.PlayerId) == null) // told twice is still one grave
                {
                    SpawnReviver(fellAt, diedPlayer.ConnectionId);
                }
            }
            else
            {
                var record = playerManagerService.GetPlayer(died.PlayerId);
                if (record != null)
                {
                    record.Hp = 0;
                    playerManagerService.UpdatePlayer(record);
                }

                var diedNetPlayer = playerManagerService.GetNetPlayerByNetplayId(died.PlayerId);
                if (diedNetPlayer != null)
                {
                    diedNetPlayer.OnDied();
                }

                TellAbout(died.PlayerId, isDown: true);
            }
        }

        /// <summary>As a banner: the game's note lies over the health bar, just when it matters most.</summary>
        private void TellAbout(uint playerId, bool isDown)
        {
            // Asking a dead player for help would be a taunt.
            var player = playerManagerService.GetPlayer(playerId);
            if (player == null || (isDown && Patches.PlayerHealthPatches.IsLocalPlayerDown))
            {
                return;
            }

            Banner.ShowNews(new Banner.Message
            {
                Title = $"{player.Name} is {(isDown ? "down" : "back")}!",
                Colour = isDown ? Scripts.Modal.MenuKit.Red : Scripts.Modal.MenuKit.Green,
                Detail = isDown ? "Stand in the ring at their grave" : "",
                Players = [playerId],
            }, isDown ? 4f : 2.5f);
            Scripts.Modal.MenuKit.PlayNoticeSfx();
        }

        private void SpawnReviver(Vector3 position, uint ownerConnectionId, uint reviverId = 0)
        {
            var desertGraves = EffectManager.Instance.desertGraves;

            // OB-53: host lifts a coffin from under the map to the surface; clients get the position.
            if (IsServerMode() ?? false)
            {
                position = SnapCoffinToSurface(position, ownerConnectionId);
            }

            logger.LogInfo($"[revive] OB-53: coffin for {ownerConnectionId} at {position}.");

            // Suppression covers only the Instantiate, which trips the spawn patches.
            GameObject desertGraveInstance;
            using (Plugin.SuppressOutbound())
            {
                desertGraveInstance = GameObject.Instantiate(desertGraves[0], position, Quaternion.Euler(-90, 0, 0));
            }

            var interactable = desertGraveInstance.GetComponent<InteractableDesertGrave>();
            var explodeFx = GameObject.Instantiate(interactable.explodeFx, desertGraveInstance.transform);

            var isHost = IsServerMode() ?? false;
            var netplayId = reviverId;

            if (isHost)
            {
                netplayId = spawnedObjectManagerService.AddSpawnedObject(desertGraveInstance);

                IGameNetworkMessage message = new SpawnedReviver
                {
                    Position = position.ToNumericsVector3(),
                    OwnerConnectionId = ownerConnectionId,
                    ReviverId = netplayId
                };

                udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                spawnedObjectManagerService.SetSpawnedObject(netplayId, desertGraveInstance);
            }

            var reviver = desertGraveInstance.AddComponent<InteractableReviver>();
            reviver.Initialize(explodeFx, ownerConnectionId);


            GameObject.Destroy(interactable);

        }

        /// <summary>OB-53. Puts a coffin where a teammate can walk to it: on the ground under the death point, or just above it.</summary>
        private Vector3 SnapCoffinToSurface(Vector3 position, uint ownerConnectionId)
        {
            // Terrain and objects only. With every layer, a boss overhead counted as ground and the coffin hung in the air.
            int ground = GameManager.Instance.whatIsGroundAndObjects;

            // 1. Ground below: stay when standing on it, come down when it is a death in mid-air.
            const float standing = 2.5f;
            const float maxDrop = 60f;
            if (Physics.Raycast(position + Vector3.up, Vector3.down, out var below, maxDrop, ground, QueryTriggerInteraction.Ignore))
            {
                return below.distance <= standing + 1f ? position : below.point + Vector3.up * 0.2f;
            }

            // 2. Just below a surface: lift a little only; a high ray could land on an unclimbable peak.
            const float rayHeight = 120f;
            const float maxLift = 6f;
            var origin = position + Vector3.up * rayHeight;
            if (Physics.Raycast(origin, Vector3.down, out var hit, rayHeight * 2f, ground, QueryTriggerInteraction.Ignore)
                && hit.point.y > position.y + 1f && hit.point.y <= position.y + maxLift)
            {
                logger.LogInfo($"[revive] OB-53: {ownerConnectionId} died just under the surface at {position}; coffin moved up to {hit.point}.");
                return hit.point + Vector3.up * 0.2f;
            }

            // 3. Under the map or in the void: beside the nearest living player is reachable by definition.
            var beside = NearestLivingPlayerPosition(position, ownerConnectionId);
            if (beside.HasValue)
            {
                var target = beside.Value;
                var spot = target + new Vector3(2f, 0f, 0f);
                if (Physics.Raycast(spot + Vector3.up * 3f, Vector3.down, out var floor, 6f, ground, QueryTriggerInteraction.Ignore)
                    && Mathf.Abs(floor.point.y - target.y) <= 2f)
                {
                    target = floor.point;
                }

                logger.LogInfo($"[revive] OB-53: {ownerConnectionId} died off the walkable map at {position}; coffin placed beside the nearest living player at {target}.");
                return target + Vector3.up * 0.2f;
            }

            logger.LogWarning($"[revive] OB-53: {ownerConnectionId} died off the walkable map at {position} and nobody is alive to place the coffin by; leaving it there.");
            return position;
        }

        /// <summary>The nearest living player's position other than <paramref name="exclude"/>, on the host.</summary>
        private Vector3? NearestLivingPlayerPosition(Vector3 from, uint exclude)
        {
            Vector3? best = null;
            var bestDistance = float.MaxValue;

            void Consider(Vector3 candidate)
            {
                var distance = (candidate - from).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = candidate;
                }
            }

            foreach (var player in playerManagerService.GetAllPlayersAlive())
            {
                if (player.ConnectionId == exclude)
                {
                    continue;
                }

                if (playerManagerService.IsLocalConnectionId(player.ConnectionId))
                {
                    var me = GameManager.Instance?.player;
                    if (me != null && !me.IsDead())
                    {
                        Consider(me.transform.position);
                    }

                    continue;
                }

                var model = playerManagerService.GetNetPlayerByNetplayId(player.ConnectionId)?.Model;
                if (model != null)
                {
                    Consider(model.transform.position);
                }
            }

            return best;
        }

        private void OnReceivedSpawnedReviver(SpawnedReviver reviver)
        {
            // Even without a body here, or nobody on this machine could bring them back.
            if (playerManagerService.GetPlayer(reviver.OwnerConnectionId) != null)
            {
                SpawnReviver(reviver.Position.ToUnityVector3(), reviver.OwnerConnectionId, reviver.ReviverId);
            }
            else
            {
                logger.LogWarning("Owner player not found in PlayerManagerService when processing OnReceivedSpawnedRviver.");
            }
        }

        private void OnReceivedRetargetedEnemies(RetargetedEnemies enemies)
        {
            var isServer = IsServerMode() ?? false;
            if (!isServer)
            {
                var playerId_rigidbody = playerManagerService.GetConnectionIdsAndRigidBodies();
                enemyManagerService.ApplyRetargetedEnemies(enemies.Enemy_NewTargetids, playerId_rigidbody);
            }
        }

        public void OnRunStarted(RunConfig runConfig)
        {
            Scripts.Modal.LobbyPanel.CloseForRun();
            TransitionToState(GameEvent.Loading);

            IGameNetworkMessage message = new RunStarted
            {
                MapData = (int)runConfig.mapData.eMap,
                StageData = runConfig.stageData.name,
                MapTierIndex = runConfig.mapTierIndex,
                MusicTrackIndex = runConfig.musicTrackIndex,
                ChallengeName = runConfig.challenge?.name ?? "",
                Seed = playerManagerService.GetSeed(),
            };

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                Rematch.Remember(runConfig);
                OwnRunFile.Delete();

                // First, on the same ReliableOrdered channel, so settings land before the run begins.
                lobbySettingsService.BroadcastToClients();
                udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);

                // After RunStarted, so the first room reaches each client behind its run start.
                endlessRunService.BeginRun(isHost: true, runConfig);
            }
        }
        private void OnReceivedRunStarted(RunStarted started)
        {
            RunReturn.OnRunStarting(started);
            var mapData = (Assets.Scripts._Data.MapsAndStages.EMap)started.MapData;
            var stageDataName = started.StageData;

            var map = DataManager.Instance.GetMap(mapData);
            var stageData = map == null ? null : map.stages.FirstOrDefault(s => s.name == stageDataName);

            if (stageData == null)
            {
                Scripts.Modal.LobbyPanel.Tell("The host started a map your game doesn't have. Do you both have the same version of Megabonk?");
                logger.LogWarning($"Stage data {stageDataName} not found in map {mapData} when processing OnReceivedRunStarted.");
                return;
            }

            var runConfig = new RunConfig
            {
                mapData = map,
                stageData = stageData,
                mapTierIndex = started.MapTierIndex,
                musicTrackIndex = started.MusicTrackIndex,
            };

            ChallengeData currentChallenge = stageData.challenges.FirstOrDefault(c => c.name == started.ChallengeName);

            if (currentChallenge != null)
            {
                runConfig.challenge = currentChallenge;
            }

            playerManagerService.SetSeed(started.Seed);
            Scripts.Modal.LobbyPanel.CloseForRun();
            logger.LogInfo($"Received RunStarted message. Starting new map {mapData} with stage {stageDataName} at index {runConfig.mapTierIndex} with challenge {started.ChallengeName}.");

            TransitionToState(GameEvent.Loading);

            MapController.StartNewMap(runConfig);
            endlessRunService.BeginRun(isHost: false, runConfig);
            RunReturn.AfterRunStart();
        }

        public void ResumeRun(RunStarted run)
        {
            if (currentState != State.None)
            {
                TransitionToState(GameEvent.PortalOpened); // it had loaded a stage that the team has left since
            }

            OnReceivedRunStarted(run);
        }

        public void ShowReturned(uint playerId)
        {
            var player = playerManagerService.GetPlayer(playerId);
            if (player == null || currentState != State.Started)
            {
                return; // the next stage shows everybody
            }

            ShowTeammate(player);
            TeamBreak.TellAgain();
            Plugin.StartNotification(("TeamBonk", "PlayerLinkBack"), ("TeamBonk", "PlayerLinkBack_Description"), [player.Name]);
        }

        private void OnReceivedPlayerDisconnected(PlayerDisconnected disconnected)
        {
            // P2-1: the websocket disconnect path may have removed the record already; cleanup needs only the id.
            var disconnectedPeer = playerManagerService.GetPlayer(disconnected.ConnectionId);

            playerManagerService.Disconnect(disconnected.ConnectionId);
            projectileManagerService.RemoveProjectilesByOwnerId(disconnected.ConnectionId);

            // Or the readiness round waits forever on them (cf. SE-6).
            readinessService.RemoveParticipant(disconnected.ConnectionId);

            RemoveCharger(disconnected.ConnectionId);
            InteractableReviver.RemoveOf(disconnected.ConnectionId);

            // They may have been in the middle of choosing, and nobody else would ever say that this is over.
            encounterService.Forget(disconnected.ConnectionId);
            TeamBreak.Forget(disconnected.ConnectionId);
            AimLock.Forget(disconnected.ConnectionId);
            ReleaseIfEveryoneChose();
            Rematch.OnLeft(disconnected.ConnectionId);

            var isHost = IsServerMode() ?? false;
            var canRetarget = isHost && GameManager.Instance != null && GameManager.Instance.player != null;

            if (canRetarget)
            {
                RetargetAfterDisconnect(disconnected.ConnectionId);
            }

            try
            {
                if (disconnectedPeer == null)
                {
                    logger.LogWarning($"Disconnected player {disconnected.ConnectionId} was already removed from PlayerManagerService (websocket ClientDisconnected won the race); cleanup ran, notification skipped.");
                }
                else
                {
                    Plugin.StartNotification(
                        ("TeamBonk", "PlayerDisconnected"),
                        ("TeamBonk", "PlayerDisconnected_Description"),
                        [disconnectedPeer.Name],
                        AudioManager.Instance.uiAbort,
                        item: EItem.BobDead
                    );
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning($"Could not show the disconnect notification for {disconnected.ConnectionId}: {ex.Message}");
            }
        }

        /// <summary>Host only: the player everybody was waiting for has left or lost their link.</summary>
        private void ReleaseIfEveryoneChose()
        {
            if (IsServerMode() != true || !IsSharedExperienceEnabled() || !encounterService.IsUnderWay
                || GameManager.Instance == null || GameManager.Instance.player == null)
            {
                return;
            }

            if (encounterService.IsClosable())
            {
                ReleaseBarrier();
            }
            else
            {
                encounterService.AnnounceWaiting(); // for one less
            }
        }

        /// <summary>Host: retarget enemies off the departed player.</summary>
        private void RetargetAfterDisconnect(uint disconnectedConnectionId)
        {
            MoveEnemiesOff(disconnectedConnectionId);
        }

        /// <summary>Host: whoever was after this player goes for somebody who is alive.</summary>
        private void MoveEnemiesOff(uint playerId)
        {
            var allPlayersAliveIdWithout = playerManagerService.GetAllPlayersAlive().Where(p => p.ConnectionId != playerId).Select(p => p.ConnectionId).ToList();
            var updated = enemyManagerService.ReTargetEnemies(playerId, allPlayersAliveIdWithout);

            // FIX 5/6 (P2-1): apply locally too; the host never receives its own broadcast.
            var updatedList = updated as IList<(uint, uint)> ?? updated.ToList();
            enemyManagerService.ApplyRetargetedEnemies(updatedList, playerManagerService.GetConnectionIdsAndRigidBodies());

            IGameNetworkMessage message = new RetargetedEnemies
            {
                Enemy_NewTargetids = updatedList
            };

            udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
        }

        public void OnLightningStrike(Enemy enemy, int bounces, DamageContainer dc, float bounceRange, float bounceProcCoefficient)
        {
            var enemySpawned = enemyManagerService.GetEnemyByReference(enemy);
            if (enemySpawned.Value == null)
            {
                //logger.LogWarning("Enemy not found in EnemyManagerService when processing OnLightningStrike.");
                return;
            }

            var ownerId = TeammateLook.DrawingFor ?? playerManagerService.GetLocalPlayer().ConnectionId; // the host strikes for its guests too

            IGameNetworkMessage message = new LightningStrike
            {
                EnemyId = enemySpawned.Key,
                Bounces = bounces,
                Damage = dc.damage,
                DamageEffect = (int)dc.damageEffect,
                DamageBlockedByArmor = dc.damageBlockedByArmor,
                DamageSource = DamageSourceHelper.Normalize(dc.damageSource),
                DamageIsCrit = dc.crit,
                DamageProcCoefficient = dc.procCoefficient,
                DamageElement = (int)dc.element,
                DamageFlags = (int)dc.flags,
                DamageKnockback = dc.knockback,
                BounceRange = bounceRange,
                BounceProcCoefficient = bounceProcCoefficient,
                OwnerId = ownerId
            };

            udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
        }

        private void OnReceivedLightningStrike(LightningStrike lightningStrike)
        {
            var enemy = enemyManagerService.GetEnemyById(lightningStrike.EnemyId);
            if (enemy == null)
            {
                //logger.LogWarning("Enemy not found in EnemyManagerService when processing OnReceivedLightningStrike.");
                return;
            }

            var damageContainer = new DamageContainer(lightningStrike.DamageProcCoefficient, DamageSourceHelper.Normalize(lightningStrike.DamageSource));
            damageContainer.damage = lightningStrike.Damage;
            damageContainer.damageEffect = (EDamageEffect)lightningStrike.DamageEffect;
            damageContainer.damageBlockedByArmor = lightningStrike.DamageBlockedByArmor;
            damageContainer.crit = lightningStrike.DamageIsCrit;
            damageContainer.element = (EElement)lightningStrike.DamageElement;
            damageContainer.flags = (DcFlags)lightningStrike.DamageFlags;
            damageContainer.knockback = lightningStrike.DamageKnockback;
            damageContainer.damageSource = DamageSourceHelper.Normalize(lightningStrike.DamageSource);
            damageContainer.procCoefficient = lightningStrike.DamageProcCoefficient;

            TeammateLook.DrawingFor = lightningStrike.OwnerId;
            try
            {
                using (Plugin.SuppressOutbound())
                {
                    WeaponUtility.LightningStrike(
                        enemy,
                        lightningStrike.Bounces,
                        damageContainer,
                        lightningStrike.BounceRange,
                        lightningStrike.BounceProcCoefficient
                    );
                }
            }
            finally
            {
                TeammateLook.DrawingFor = null;
            }
        }

        public void OnTornadoesSpawned(int amount)
        {
            IGameNetworkMessage message = new TornadoesSpawned
            {
                Amount = amount
            };

            udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
        }

        private void OnReceivedTornadoesSpawned(TornadoesSpawned spawned)
        {
            // FIX (P1-10, P0-6): restored in finally so a throw cannot latch the flag.
            Plugin.Instance.CAN_SPAWN_TORNADOES = true;
            try
            {
                EffectManager.Instance.SpawnTornadoes(spawned.Amount);
            }
            finally
            {
                Plugin.Instance.CAN_SPAWN_TORNADOES = false;
            }
        }

        public void OnStormStarted(DesertStorm desertStorm)
        {
            var stormOverAtTime = desertStorm.fadeOverTime;
            IGameNetworkMessage message = new StormStarted
            {
                StormOverAtTime = stormOverAtTime
            };
            udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
        }

        private void OnReceivedStormStarted(StormStarted started)
        {
            // FIX (P1-10, P0-6): restored in finally so a throw cannot latch the flag.
            Plugin.Instance.CAN_START_STOP_STORMS = true;
            try
            {
                var desertEvent = Plugin.Instance.GetMapEventsDesert();
                if (desertEvent == null)
                {
                    // A Desert stage this peer has left or not yet reached.
                    logger.LogInfo("A storm start arrived outside a Desert stage; ignored.");
                    return;
                }

                desertEvent.StartStorm();
                desertEvent.stormOverAtTime = float.MaxValue; // the host says when. What is sent is how long it fades, which had it over at once
            }
            finally
            {
                Plugin.Instance.CAN_START_STOP_STORMS = false;
            }
        }

        public void OnStormStopped()
        {
            IGameNetworkMessage message = new StormStopped();
            udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
        }

        private void OnReceivedStormStopped(StormStopped stopped)
        {
            // FIX (P1-10, P0-6): restored in finally so a throw cannot latch the flag.
            Plugin.Instance.CAN_START_STOP_STORMS = true;
            try
            {
                Plugin.Instance.GetMapEventsDesert()?.StopStorm();
            }
            finally
            {
                Plugin.Instance.CAN_START_STOP_STORMS = false;
            }
        }

        public void OnTumbleWeedSpawned(InteractableTumbleWeed tumbleWeed)
        {
            var netplayId = spawnedObjectManagerService.AddSpawnedObject(tumbleWeed.gameObject);

            IGameNetworkMessage message = new TumbleWeedSpawned
            {
                NetplayId = netplayId,
                Position = Quantizer.Quantize(tumbleWeed.transform.position),
                Velocity = Quantizer.Quantize(tumbleWeed.rb.velocity),
            };

            udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);

            DynamicData.For(tumbleWeed).Set("netplayId", netplayId);
        }

        private void OnReceivedTumbleWeedSpawned(TumbleWeedSpawned spawned)
        {
            var tumbleWeedObj = GameObject.Instantiate(EffectManager.Instance.tumbleweed);
            var interactable = tumbleWeedObj.GetComponent<InteractableTumbleWeed>();
            spawnedObjectManagerService.SetSpawnedObject(spawned.NetplayId, tumbleWeedObj);
            interactable.transform.position = Quantizer.Dequantize(spawned.Position);
            interactable.rb.velocity = Quantizer.Dequantize(spawned.Velocity);

            spawnedObjectManagerService.RegisterTumbleWeedForInterpolation(spawned.NetplayId, tumbleWeedObj);
        }

        private void OnReceivedTumbleWeedsUpdate(IEnumerable<TumbleWeedModel> tumbles)
        {
            if (currentState < State.Started)
            {
                return;
            }

            if (tumbles == null)
            {
                return;
            }

            var now = Time.timeAsDouble;
            var tumbleWeedSnapshots = new List<TumbleWeedSnapshot>();

            foreach (var model in tumbles)
            {
                var snapshot = new TumbleWeedSnapshot
                {
                    Timestamp = now,
                    Position = Quantizer.Dequantize(model.Position),
                    Id = model.NetplayId
                };
                tumbleWeedSnapshots.Add(snapshot);
            }

            spawnedObjectManagerService.UpdateTumbleWeedSnapshots(tumbleWeedSnapshots);
        }

        public void OnTumbleWeedDespawned(InteractableTumbleWeed instance)
        {
            var netplayId = spawnedObjectManagerService.GetByReference(instance.gameObject);
            if (!netplayId.HasValue)
            {
                netplayId = DynamicData.For(instance).Get<uint?>("netplayId"); //Second attempt
                if (!netplayId.HasValue)
                {
                    logger.LogWarning("TumbleWeed not found in SpawnedObjectManagerService when processing OnTumbleWeedDespawned.");

                    return;
                }
            }

            spawnedObjectManagerService.RemoveSpawnedObject(netplayId.Value, instance.gameObject, false);

            IGameNetworkMessage message = new TumbleWeedDespawned
            {
                NetplayId = netplayId.Value
            };
            udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
        }

        private void OnReceivedTumbleWeedDespawned(TumbleWeedDespawned despawned)
        {
            var tumbleWeedObj = spawnedObjectManagerService.GetSpawnedObject(despawned.NetplayId);
            if (tumbleWeedObj == null)
            {
                logger.LogWarning("TumbleWeed not found in SpawnedObjectManagerService when processing OnReceivedTumbleWeedDespawned.");
                return;
            }

            spawnedObjectManagerService.UnregisterTumbleWeedFromInterpolation(despawned.NetplayId);
            spawnedObjectManagerService.RemoveSpawnedObject(despawned.NetplayId, tumbleWeedObj);
        }

        public void OnInteractableFightEnemySpawned(InteractableCharacterFight instance)
        {
            var netplayId = spawnedObjectManagerService.GetByReferenceOrParent(instance.gameObject);

            if (!netplayId.HasValue)
            {
                logger.LogWarning("InteractableCharacterFight has no id when processing OnInteractableFightEnemySpawned.");
                return;
            }

            IGameNetworkMessage message = new InteractableCharacterFightEnemySpawned
            {
                NetplayId = netplayId.Value,
            };

            udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);
        }

        private void OnReceivedInteractableFightEnemySpawned(InteractableCharacterFightEnemySpawned spawned)
        {
            var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(spawned.NetplayId);
            if (spawnedObj == null)
            {
                logger.LogWarning("InteractableCharacterFight not found in SpawnedObjectManagerService when processing OnReceivedInteractableFightEnemySpawned.");
                return;
            }
            var interactable = spawnedObj.GetComponentInChildren<InteractableCharacterFight>();
            if (interactable == null)
            {
                logger.LogWarning($"Object {spawned.NetplayId} is no InteractableCharacterFight here; its enemy does not spawn.");
                return;
            }

            interactable.SpawnEnemy();
        }

        /// <summary>Host: characters of this stage that somebody has already woken up.</summary>
        private readonly HashSet<uint> startedFights = [];

        public bool TryStartFight(InteractableCharacterFight instance)
        {
            var netplayId = spawnedObjectManagerService.GetByReferenceOrParent(instance.gameObject);
            return !netplayId.HasValue || startedFights.Add(netplayId.Value);
        }

        public void OnItemAdded(EItem item)
        {
            IGameNetworkMessage message = new ItemAdded
            {
                EItem = (int)item,
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            var isServer = IsServerMode() ?? false;
            if (isServer)
            {
                udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);
            }
        }

        private void OnReceivedItemAdded(ItemAdded added)
        {
            ApplyForAvatars();
#if DEBUG
            logger.LogInfo($"[item-sync] {added.OwnerId} got {(EItem)added.EItem}.");
#endif
            var netPlayer = playerManagerService.GetNetPlayerByNetplayId(added.OwnerId);
            if (netPlayer == null)
            {
                forAvatars.Add((added.OwnerId, () => OnReceivedItemAdded(added)));
                return;
            }

            var item = (EItem)added.EItem;
            using (Plugin.SuppressOutbound())
            {
                netPlayer.AddItem(item);
            }

            if (!RunReturn.IsJustBack(added.OwnerId))
            {
                Plugin.Instance.NetPlayersDisplayer.ShowFind(added.OwnerId, item);
            }
        }

        public void OnItemRemoved(EItem item)
        {
            IGameNetworkMessage message = new ItemRemoved
            {
                EItem = (int)item,
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            var isServer = IsServerMode() ?? false;
            if (isServer)
            {
                udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);
            }
        }

        private void OnReceivedItemRemoved(ItemRemoved removed)
        {
            ApplyForAvatars();
            var netPlayer = playerManagerService.GetNetPlayerByNetplayId(removed.OwnerId);
            if (netPlayer == null)
            {
                forAvatars.Add((removed.OwnerId, () => OnReceivedItemRemoved(removed)));
                return;
            }

            var item = (EItem)removed.EItem;
            using (Plugin.SuppressOutbound())
            {
                netPlayer.RemoveItem(item);
            }
        }

        public void OnWeaponToggled(WeaponInventory instance, EWeapon eWeapon, bool enable)
        {
            IGameNetworkMessage message = new WeaponToggled
            {
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId,
                EWeapon = (int)eWeapon,
                Enabled = enable
            };

            var isServer = IsServerMode() ?? false;
            if (isServer)
            {
                udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);
            }
        }

        private void OnReceivedWeaponToggled(WeaponToggled toggled)
        {
            ApplyForAvatars();
            Scripts.NetPlayer.CustomInventoryHud.NoteWeapon(toggled.OwnerId, (EWeapon)toggled.EWeapon, toggled.Enabled); // even if their avatar is not here yet
            logger.LogInfo($"[weapons] the boss {(toggled.Enabled ? "gives" : "takes")} {(EWeapon)toggled.EWeapon} {(toggled.Enabled ? "back to" : "from")} {toggled.OwnerId}.");
            var netPlayer = playerManagerService.GetNetPlayerByNetplayId(toggled.OwnerId);
            if (netPlayer == null)
            {
                forAvatars.Add((toggled.OwnerId, () => OnReceivedWeaponToggled(toggled)));
                return;
            }

            using (Plugin.SuppressOutbound())
            {
                netPlayer.ToggleWeapon((EWeapon)toggled.EWeapon, toggled.Enabled);
            }
        }

        public void OnSpawnedObjectInCrypt(GameObject obj)
        {
            var exist = spawnedObjectManagerService.GetByReference(obj);
            if (exist.HasValue)
            {
                return; //already registered
            }

            var netplayId = spawnedObjectManagerService.AddSpawnedObject(obj);
            DynamicData.For(obj).Set("netplayId", netplayId);

            var isCryptLeave = obj == RsgController.Instance.rsgEnd.gameObject;
            if (isCryptLeave)
            {
                cryptExitId = netplayId;
            }

            IGameNetworkMessage message = new SpawnedObjectInCrypt
            {
                NetplayId = netplayId,
                Position = Quantizer.Quantize(obj.transform.position),
                IsCryptLeave = isCryptLeave
            };

            udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
        }

        private void OnReceivedSpawnedObjectInCrypt(SpawnedObjectInCrypt crypt)
        {
            if (crypt.IsCryptLeave)
            {
                cryptExitId = crypt.NetplayId;
            }

            toUpdate.Add(crypt);
        }

        public void OnTimerStarted()
        {
            IGameNetworkMessage message = new TimerStarted
            {
                IsDungeonTimer = true,
                SenderId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);
            }
        }

        /// <summary>Less than this is latency, not drift.</summary>
        private const float CLOCK_TOLERANCE_SECONDS = 0.25f;

        private void OnReceivedRunClock(RunClock clock)
        {
            // Around a stage change the two machines are briefly on different stages.
            if (currentState != State.Started || clock.Stage != MapController.index
                || Mathf.Abs(clock.RunTimer - MyTime.runTimer) < CLOCK_TOLERANCE_SECONDS)
            {
                return;
            }

            MyTime.stageTimer = clock.StageTimer;
            MyTime.runTimer = clock.RunTimer;
            MyTime.difficultyTimer = clock.DifficultyTimer;
            MyTime.finalSwarmTimer = clock.FinalSwarmTimer;
            MyTime.cryptTimer = clock.CryptTimer;
        }

        private void OnReceivedTimerStarted(TimerStarted started)
        {
            if (started.IsDungeonTimer && GameManager.Instance != null)
            {
                Plugin.Instance.HasDungeonTimerStarted = true;
                GameManager.Instance.StartDungeonTimer();
            }
        }

        public void OnHatChanged(EHat eHat)
        {
            var localPlayer = playerManagerService.GetLocalPlayer();
            if (localPlayer == null)
            {
                return;
            }

            // Recorded too: avatars rebuilt at each level transition read the record, not the event.
            localPlayer.Hat = (uint)eHat;
            playerManagerService.UpdatePlayer(localPlayer);

            IGameNetworkMessage message = new HatChanged
            {
                OwnerId = localPlayer.ConnectionId,
                EHat = (int)eHat
            };

            var isServer = IsServerMode() ?? false;
            if (isServer)
            {
                udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);
            }
        }

        private void OnReceivedHatChanged(HatChanged changed)
        {
            // First: an avatar that is built later reads the record, not the event.
            var owner = playerManagerService.GetPlayer(changed.OwnerId);
            if (owner != null)
            {
                owner.Hat = (uint)changed.EHat;
                playerManagerService.UpdatePlayer(owner);
            }

            var netPlayer = playerManagerService.GetNetPlayerByNetplayId(changed.OwnerId);
            if (netPlayer == null)
            {
                return;
            }

            var hatData = DataManager.Instance.GetHat((EHat)changed.EHat);

            using (Plugin.SuppressOutbound())
            {
                netPlayer.SetHat(hatData);
                netPlayer.BuiltWithHat = (uint)changed.EHat; // or it is put on a second time
            }
        }

        public void OnRespawn(uint ownerId, Vector3 position)
        {
            var netplayer = playerManagerService.GetNetPlayerByNetplayId(ownerId);
            if (netplayer != null)
            {
                netplayer.Respawn(position);
                var player = playerManagerService.GetPlayer(ownerId);
                if (player != null)
                {
                    player.Hp = System.Math.Max(1u, player.MaxHp); // 0 before their first report would have them down again
                    playerManagerService.UpdatePlayer(player);
                }

                TellAbout(ownerId, isDown: false);
            }
            else if (ownerId == playerManagerService.GetLocalPlayer()?.ConnectionId)
            {
                ReviveLocalPlayer(position);
            }
            else
            {
                logger.LogWarning($"[revive] {ownerId} is no longer here; nobody to bring back.");
                return;
            }

            IGameNetworkMessage message = new PlayerRespawned
            {
                OwnerId = ownerId,
                Position = Quantizer.Quantize(position)
            };

            udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);

            // After a last stand the enemies are still after players who are down.
            foreach (var down in playerManagerService.GetAllPlayers().Where(p => p.Hp == 0).Select(p => p.ConnectionId).ToList())
            {
                MoveEnemiesOff(down);
            }
        }


        private void OnReceivedPlayerRespawned(PlayerRespawned respawned)
        {
            var netplayer = playerManagerService.GetNetPlayerByNetplayId(respawned.OwnerId);
            if (netplayer != null)
            {
                netplayer.Respawn(Quantizer.Dequantize(respawned.Position));
                TellAbout(respawned.OwnerId, isDown: false);

                InteractableReviver.Open(respawned.OwnerId);
            }
            else if (respawned.OwnerId == playerManagerService.GetLocalPlayer()?.ConnectionId)
            {
                ReviveLocalPlayer(Quantizer.Dequantize(respawned.Position));
                InteractableReviver.Open(respawned.OwnerId);
            }
        }

        /// <summary>OB-20: the one local revive. <paramref name="position"/> is null at a level transition.</summary>
        private void ReviveLocalPlayer(Vector3? position)
        {
            var player = GameManager.Instance.player;

            if (position.HasValue)
            {
                player.transform.position = position.Value;

                // OB-49: the Rigidbody must move too, or the next physics step puts the player back.
                var rb = player.playerMovement?.rb;
                if (rb != null)
                {
                    rb.position = position.Value;
                    rb.velocity = Vector3.zero;
                }

                logger.LogInfo($"[revive] OB-49: respawned the local player at {position.Value}.");
                Protection.Start(ReviveProtectionSeconds); // less in the final swarm
            }

            Patches.PlayerHealthPatches.IsLocalPlayerDown = false;
            var health = player.inventory.playerHealth;
            health.hp = health.maxHp;
            PlayerHealth.A_MaxValuesChanged?.Invoke(health); // the health bar only redraws on an event

            var localPlayer = playerManagerService.GetLocalPlayer();
            if (localPlayer != null)
            {
                localPlayer.Hp = localPlayer.MaxHp;
                playerManagerService.UpdatePlayer(localPlayer);
            }

            Plugin.Instance.CameraSwitcher.ResetToLocalPlayer();

            ShowLocalPlayer(true);
        }

        private static readonly List<GameObject> hiddenWithPlayer = [];

        /// <summary>With the auras and the small health bar, which are not part of the body and stayed at the grave.</summary>
        private static void ShowLocalPlayer(bool isShown)
        {
            var player = GameManager.Instance.player;
            player.playerRenderer.gameObject.SetActive(isShown);
            foreach (var part in hiddenWithPlayer.Where(p => p != null))
            {
                part.SetActive(true);
            }

            hiddenWithPlayer.Clear();
            if (isShown)
            {
                return;
            }

            hiddenWithPlayer.Add(player.transform.Find("PlayerUI")?.gameObject);
            if (player.playerConstantAttacks != null && player.playerConstantAttacks.auras != null)
            {
                foreach (var aura in player.playerConstantAttacks.auras.Values)
                {
                    hiddenWithPlayer.Add(aura == null ? null : aura.gameObject);
                }
            }

            hiddenWithPlayer.RemoveAll(p => p == null || !p.activeSelf); // what was off stays off
            hiddenWithPlayer.ForEach(p => p.SetActive(false));
        }

        /// <summary>A crowd stands exactly where the player comes back.</summary>
        private const float ReviveProtectionSeconds = 5f;

        /// <summary>OB-20: no message needed; HP reaches others via PlayerUpdate.</summary>
        private void ReviveLocalPlayerIfDeadForNextLevel()
        {
            try
            {
                var player = GameManager.Instance?.player;
                if (player == null || player.inventory == null || player.inventory.playerHealth == null)
                {
                    return;
                }

                if (player.inventory.playerHealth.hp > 0)
                {
                    return;
                }

                ReviveLocalPlayer(null);
                logger.LogInfo("OB-20: local player was dead at the portal; revived for the next level.");
            }
            catch (System.Exception ex)
            {
                logger.LogWarning($"OB-20: could not revive the local player at the transition: {ex.Message}");
            }
        }

        public bool IsSharedExperienceEnabled()
        {
            var sharedExperienceEnabled = Plugin.Instance.Mode.EnabledSharedExperience;
            if (sharedExperienceEnabled.HasValue)
            {
                return sharedExperienceEnabled.Value;
            }

            return false;
        }

        public void PlayerXpAddXp(int xp, int amount, float leftOverXp)
        {
            IGameNetworkMessage message = new AddXp
            {
                Xp = xp,
                Amount = amount,
                LeftOverXp = leftOverXp,
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId,
            };

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);

            }
        }

        /// <summary>What concerns a teammate whose avatar is not here yet (stage load). Dropped, their items would be missing here for the rest of the run.</summary>
        private readonly List<(uint Owner, Action Apply)> forAvatars = [];

        private void ApplyForAvatars()
        {
            if (forAvatars.Count == 0)
            {
                return;
            }

            var due = forAvatars.ToArray();
            forAvatars.Clear(); // whatever is still too early puts itself back, in the same order
            foreach (var (owner, apply) in due)
            {
                if (playerManagerService.IsLocalConnectionId(owner) || playerManagerService.GetPlayer(owner) == null)
                {
                    continue; // left
                }

                try
                {
                    apply();
                }
                catch (Exception ex)
                {
                    logger.LogWarning($"Something held back for {owner} failed: {ex}");
                }
            }
        }

        /// <summary>Every frame: what came at a moment when it could not be applied.</summary>
        public void ApplyHeldBack()
        {
            ApplyForAvatars();
            if (pendingSharedXp > 0)
            {
                AddSharedXp();
            }

            AddSharedGold();
            if (Time.unscaledTime >= stackOrbsAt && IsServerMode() == true && PickupManager.Instance != null)
            {
                stackOrbsAt = Time.unscaledTime + 0.2f;
                StackOrbs(EPickup.Xp);
                StackOrbs(EPickup.Gold);
            }
        }

        /// <summary>Shared XP that has not been added yet; more than a moment only without a player (stage load).</summary>
        private int pendingSharedXp;
        private int pendingSharedGold;

        /// <summary>For how many frames in a row the game has taken none of it.</summary>
        private int refusedGoldFrames;

        /// <summary>While a teammate's gold arrives here, for the books in the log.</summary>
        internal static bool IsTeamGold { get; private set; }

        /// <summary>
        /// Adds the sender's GAIN: gains commute, totals lose in-flight pickups (PlayerXp.AddXp, VA 0x1803C5440).
        /// Wire semantics: <c>Amount</c> is a gain, not a total.
        /// </summary>
        private void OnReceivedAddXp(AddXp xp)
        {
            // SE-11 shape: never apply our own gain twice if it comes back.
            var localPlayer = playerManagerService.GetLocalPlayer();
            if (localPlayer != null && xp.OwnerId == localPlayer.ConnectionId)
            {
                return;
            }

            if (xp.Amount <= 0)
            {
                return;
            }

            Peaks.Note(xp.OwnerId, "XP", xp.Amount);
            pendingSharedXp = (int)Math.Min(MostXp, (long)pendingSharedXp + xp.Amount);
            AddSharedXp(Math.Min(MostXp, xp.Xp));
        }

        /// <summary>Far above any run. Without it a made-up number wraps around, and the whole team has less than nothing.</summary>
        private const int MostXp = 1_000_000_000;

        private void AddSharedXp(int sendersTotal = 0)
        {
            var playerXp = GameManager.Instance?.player?.inventory?.playerXp;
            if (playerXp == null)
            {
                return; // scene loading
            }

            var amount = pendingSharedXp;
            pendingSharedXp = 0;

            using (Plugin.SuppressOutbound())
            {
                playerXp.xp = (int)Math.Max(playerXp.xp, Math.Min(MostXp, (long)playerXp.xp + amount));

                // OB-31: raise to the sender's total; it never exceeds the shared total, so cannot over-count.
                if (sendersTotal > playerXp.xp)
                {
                    Plugin.Log.LogInfo($"[xp] behind the shared total by {sendersTotal - playerXp.xp}; raising {playerXp.xp} -> {sendersTotal} (level {playerXp.level}).");
                    playerXp.xp = sendersTotal;
                }

                // Amount 0 adds nothing; it is what runs the level-up check against the new total.
                playerXp.AddXp(0);
            }
        }

        public void RewardFinished()
        {
            // Failsafe clock starts on report; some callers never open an encounter window.
            encounterService.BeginWaiting();

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                // SE-5: earliest point any barrier message can exist.
                encounterService.EnsureSession();

                encounterService.AddClosedEncounterForPlayer(playerManagerService.GetLocalPlayer().ConnectionId);

                if (encounterService.IsClosable())
                {
                    ReleaseBarrier();
                }
                else
                {
                    encounterService.AnnounceWaiting();
                }
            }
            else
            {
                IGameNetworkMessage message = new EncounterClosedStamped
                {
                    OwnerId = playerManagerService.GetLocalPlayer().ConnectionId,
                    SessionId = encounterService.SessionId,
                    RoundId = encounterService.RoundId,
                };

                udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);
            }
        }

        /// <summary>Host only. The single place a round release is stamped, broadcast and applied locally.</summary>
        private void ReleaseBarrier()
        {
            encounterService.EnsureSession();

            var sessionId = encounterService.SessionId;
            var roundId = encounterService.RoundId;

            IGameNetworkMessage closeMessage = new CloseEncounterStamped
            {
                SessionId = sessionId,
                RoundId = roundId,
            };

            udpClientService.SendToAllClients(closeMessage, NetDelivery.ReliableOrdered);

            // Logged on success too, so a healthy barrier is verifiable in play. Not a hot path.
            logger.LogInfo($"[barrier] Released round {roundId} (session {sessionId}) to all clients.");

            // Same gate the clients use.
            if (encounterService.TryApplyRelease(sessionId, roundId))
            {
                OnCloseEncounter();
            }
        }

        /// <summary>SE-5 / OB-4. Drops a release for an already applied round, so it cannot close a fresh window.</summary>
        private void OnReceivedCloseEncounterStamped(CloseEncounterStamped close)
        {
            if (!encounterService.TryApplyRelease(close.SessionId, close.RoundId))
            {
                logger.LogInfo(
                    $"[barrier] Ignoring a stale release (session {close.SessionId}, round {close.RoundId}); " +
                    $"this peer is on session {encounterService.SessionId}, round {encounterService.RoundId}.");
                return;
            }

            logger.LogInfo($"[barrier] Applied release for round {close.RoundId} (session {close.SessionId}).");

            encounterService.Close();
            OnCloseEncounter();
        }

        private void OnCloseEncounter()
        {
            // Guarded: from a network callback the UI can be mid-teardown.
            var encounterWindows = UiManager.Instance == null ? null : UiManager.Instance.encounterWindows;

            // OB-21: clear FIRST; the branch below can create next-round state a later clear would wipe.
            encounterService.ClearClosedEncounters();
            if (encounterWindows != null)
            {
                EncounterWindowPatches.RoundOver();
            }

            // A window only this player has stays open: the round was not about it.
            if (encounterWindows != null && encounterWindows.encounterInProgress && encounterService.IsSharedRound)
            {
                // Forced so the re-entrant RewardFinished_Prefix closes the window instead of reporting again.
                encounterService.Close();

                EncounterWindowPatches.CloseWindow(encounterWindows); // what still waits in line opens when this player may choose it

                // OB-21: the force flag must not outlive this release.
                encounterService.Unclose();
            }
            else
            {
                MyTime.Unpause();
            }
            //EncounterWindows.A_WindowClosed.Invoke();
        }

        /// <summary>Failsafe. A client also re-reports: the likeliest cause is the host never counting it.</summary>
        public void ForceCloseEncounter(string reason)
        {
            var waited = encounterService.WaitedSeconds;
            var isHost = IsServerMode() ?? false;

            logger.LogWarning(
                $"Shared-experience failsafe fired after {waited:F1}s ({reason}). Releasing the " +
                "encounter barrier locally" + (isHost ? " and for every client." : " and re-reporting to the host."));

            try
            {
                if (isHost)
                {
                    // Stamped (OB-4), so peers past this round drop it.
                    ReleaseBarrier();
                    return;
                }

                var localPlayer = playerManagerService.GetLocalPlayer();
                if (localPlayer != null)
                {
                    IGameNetworkMessage message = new EncounterClosedStamped
                    {
                        OwnerId = localPlayer.ConnectionId,
                        SessionId = encounterService.SessionId,
                        RoundId = encounterService.RoundId,
                    };

                    udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);
                }
            }
            catch (Exception ex)
            {
                // Telling the others is best effort; unsticking this peer is not.
                logger.LogWarning($"Failsafe could not notify peers: {ex.Message}");
            }

            encounterService.Close();
            OnCloseEncounter();
        }

        public void OnChangeGold(int amount)
        {
            IGameNetworkMessage message = new GoldChanged
            {
                Amount = amount,
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);
            }
        }

        /// <summary>Lets the ChargeShrine.Complete prefix pass the host's completion through. Main thread only.</summary>
        public static bool IsApplyingHostShrineCompletion { get; private set; }

        public void OnChargeShrineCompleted(ChargeShrine shrine)
        {
            if (!(IsServerMode() ?? false) || shrine == null)
            {
                return;
            }

            var shrineNetplayId = MonoMod.Utils.DynamicData.For(shrine.gameObject).Get<uint?>("netplayId");
            if (!shrineNetplayId.HasValue)
            {
                logger.LogWarning("OB-6: a charge shrine completed with no netplay id; clients cannot be told.");
                return;
            }

            IGameNetworkMessage message = new ChargeShrineCompleted { ShrineNetplayId = shrineNetplayId.Value };
            udpClientService.SendToAllClients(message, NetDelivery.ReliableOrdered);
            var together = shrineChargingPlayers.TryGetValue(shrineNetplayId.Value, out var chargers) && chargers != null ? chargers.Count : 0;
            TeamStats.SharedShrines += together > 1 ? 1 : 0;
            shrineChargingPlayers.TryRemove(shrineNetplayId.Value, out _); // walking out of it is no news any more
            logger.LogInfo($"OB-6: shrine {shrineNetplayId.Value} completed on the host with {together} in it; told every client.");
        }

        /// <summary>Shrines this client has already asked about, so a request is sent once.</summary>
        private readonly HashSet<uint> requestedShrineCompletions = [];

        public void RequestChargeShrineCompletion(ChargeShrine shrine)
        {
            if ((IsServerMode() ?? true) || shrine == null)
            {
                return;
            }

            var shrineNetplayId = MonoMod.Utils.DynamicData.For(shrine.gameObject).Get<uint?>("netplayId");
            if (!shrineNetplayId.HasValue || !requestedShrineCompletions.Add(shrineNetplayId.Value))
            {
                return;
            }

            IGameNetworkMessage message = new ChargeShrineCompleted { ShrineNetplayId = shrineNetplayId.Value };
            udpClientService.SendToHost(message, NetDelivery.ReliableOrdered);
            logger.LogInfo($"OB-6: shrine {shrineNetplayId.Value} filled here first; asked the host to complete it.");
        }

        private void OnReceivedChargeShrineCompleted(ChargeShrineCompleted message)
        {
            var shrineObj = spawnedObjectManagerService.GetSpawnedObject(message.ShrineNetplayId);
            var shrine = shrineObj == null ? null : shrineObj.GetComponent<ChargeShrine>();
            if (shrine == null)
            {
                logger.LogWarning($"OB-6: completion for unknown shrine {message.ShrineNetplayId} ignored.");
                return;
            }

            if (shrine.completed)
            {
                return;
            }

            // Full bar, so ChargeShrine.Update stops charging.
            shrine.chargeProgress = 1f;

            if (IsServerMode() ?? false)
            {
                // A client filled first. Not suppressed: the Complete postfix broadcasts to everyone.
                shrine.Complete();
                logger.LogInfo($"OB-6: completed shrine {message.ShrineNetplayId} because a client's bar filled first.");
                return;
            }

            IsApplyingHostShrineCompletion = true;
            try
            {
                using (Plugin.SuppressOutbound())
                {
                    shrine.Complete();
                }
            }
            finally
            {
                IsApplyingHostShrineCompletion = false;
            }

            logger.LogInfo($"OB-6: completed shrine {message.ShrineNetplayId} on the host's word.");
        }

        private void OnReceivedChangeGold(GoldChanged changed)
        {
            // SE-11: ignore our own echo; the relay's exclude filter may be empty (UNVERIFIED).
            var localPlayer = playerManagerService.GetLocalPlayer();
            if (localPlayer != null && changed.OwnerId == localPlayer.ConnectionId)
            {
                return;
            }

            if (changed.Amount <= 0)
            {
                return;
            }

            Peaks.Note(changed.OwnerId, "gold", changed.Amount);

            // Capped far above any run: a sum that wrapped around would take gold away.
            pendingSharedGold = (int)Math.Min(1_000_000_000L, (long)pendingSharedGold + changed.Amount);
            AddSharedGold();
        }

        /// <summary>Every frame too: what came while there was no player yet (scene loading), or more than the game takes at once.</summary>
        private void AddSharedGold()
        {
            var inventory = pendingSharedGold <= 0 || GameManager.Instance == null || GameManager.Instance.player == null
                ? null
                : GameManager.Instance.player.inventory;
            if (inventory == null)
            {
                return;
            }

            var before = pendingSharedGold;
            using (Plugin.SuppressOutbound())
            {
                pendingSharedGold = AddExactGold(inventory, before);
            }

            refusedGoldFrames = pendingSharedGold == before ? refusedGoldFrames + 1 : 0;
            if (pendingSharedGold > 0 && refusedGoldFrames == 0)
            {
                logger.LogInfo($"[gold] {pendingSharedGold} of {before} from the team did not fit into this frame (the game's limit is {PlayerInventory.maxGoldPerFrame}); the rest follows.");
            }
            else if (refusedGoldFrames > 120)
            {
                logger.LogWarning($"[gold] The game takes no more gold: {pendingSharedGold} from the team dropped at {inventory.goldInt}, full {inventory.hasHitGoldCap}.");
                pendingSharedGold = refusedGoldFrames = 0;
            }
        }

        /// <summary>
        /// ChangeGold multiplies a gain by this player's own gold bonus, and a teammate's gain already has theirs: with both, two players
        /// drift apart. What it added too much goes back the same way; the game keeps the books itself. And it takes only so much gold in one
        /// frame, which this player's own gains may have used up: when time runs again after a stop everything pays at once.
        /// </summary>
        /// <returns>What it did not take, for later.</returns>
        private static int AddExactGold(PlayerInventory inventory, int amount)
        {
            var target = inventory.goldInt + amount;
            IsTeamGold = true;
            try
            {
                PlayerInventory.goldThisFrame = 0;
                inventory.ChangeGold(amount);
                if (inventory.goldInt > target)
                {
                    inventory.ChangeGold(target - inventory.goldInt); // spending has no bonus
                }
            }
            finally
            {
                IsTeamGold = false;
            }

            return Math.Max(0, target - inventory.goldInt);
        }
    }
}
