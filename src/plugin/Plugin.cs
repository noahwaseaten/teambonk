using Assets.Scripts.Managers;
using Assets.Scripts.Game.MapGeneration.MapEvents;
using Assets.Scripts.Inventory__Items__Pickups;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Inventory__Items__Pickups.Stats;
using Assets.Scripts.Inventory__Items__Pickups.Weapons;
using Assets.Scripts.Menu.Shop;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Injection;
using TeamBonk.Common;
using TeamBonk.Common.Models;
using TeamBonk.Configuration;
using TeamBonk.Helpers;
using TeamBonk.Scripts;
using TeamBonk.Scripts.Button;
using TeamBonk.Scripts.Enemies;
using TeamBonk.Scripts.Interactables;
using TeamBonk.Scripts.Modal;
using TeamBonk.Scripts.NetPlayer;
using TeamBonk.Scripts.Snapshot;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk
{
    public enum DistanceToPlayer
    {
        Close,
        Medium,
        Far
    }

    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    // Other co-op mods, which patch the same things. Soft, so that they are loaded first and OtherMods.CoopMod finds them.
    [BepInDependency("MegabonkTogether", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("OmniBonk", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.BWFTeam.BonkWithFriends", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("void.bonkcoop", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("BonkCoop", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("local.BonkSquad", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.multibonk.multiplayer", BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BasePlugin
    {
        public static Plugin Instance = null!;
        public NetworkHandler NetworkHandler = null;
        public NetPlayersDisplayer NetPlayersDisplayer = null;
        public CameraSwitcher CameraSwitcher = null;
        public PlayTogetherButton PlayTogetherButton = null;
        public AchievementPopup AchievementPopup = null;
        public NotificationQueueManager NotificationQueueManager = null;
        private MainMenu MainMenu = null;
        private MapEventsManager mapEventsManager = null;
        private MapEventsDesert mapEventsDesert = null;
        public NetworkMode Mode = new();

        public static IServiceProvider Services { get; private set; } = null!;

        internal static new ManualLogSource Log;
        public static float PLAYER_FEET_OFFSET_Y = 1.50f;

        public static bool CAN_SPAWN_PICKUPS = false;
        public static bool CAN_SPAWN_CHESTS = false;
        public static bool CAN_SEND_MESSAGES = true;
        public static bool CAN_ENEMY_EXPLODE = false;
        public static bool CAN_ENEMY_USE_SPECIAL_ATTACK = false;
        public bool CAN_SPAWN_TORNADOES = false;
        public bool CAN_START_STOP_STORMS = false;
        public bool CAN_DAMAGE_ENEMIES = false;
        public bool IS_NETPLAYER_ADDING_TOME = false;

        /// <summary>FIX P1-10: a skipped restore silences this peer for the run. Restores the previous value so scopes nest.</summary>
        public readonly struct OutboundSuppression : IDisposable
        {
            private readonly bool previous;

            internal OutboundSuppression(bool previous)
            {
                this.previous = previous;
            }

            public void Dispose()
            {
                CAN_SEND_MESSAGES = previous;
            }
        }

        /// <summary>Always use with <c>using</c>.</summary>
        public static OutboundSuppression SuppressOutbound()
        {
            var scope = new OutboundSuppression(CAN_SEND_MESSAGES);
            CAN_SEND_MESSAGES = false;
            return scope;
        }


        private Vector3 WorldSize = Vector3.zero;
        public Vector3 OriginalWorldSize = Vector3.zero;
        public bool HasDungeonTimerStarted = false;

        private readonly ConcurrentDictionary<string, GameObject> prefabs = new();

        private Il2CppSystem.Action originalDiedAction = null;
        private Il2CppSystem.Action<WeaponBase> originalWeaponAddedAction = null;
        private Il2CppSystem.Action<EStat> originalStatUpdateAction = null;

        // Separate flags: a saved original can legitimately be null.
        private bool hasPreventedDeath = false;
        private bool hasSavedInventoryActions = false;

        private static int distanceTargetFrame = -1;
        private static Vector3 distanceTarget;

        public override void Load()
        {
            Instance = this;

            Log = base.Log;
#if DEBUG
            // First of all: a test copy whose mod stops loading later would open the player's real saves.
            try
            {
                new HarmonyLib.Harmony(MyPluginInfo.PLUGIN_GUID + ".saves").PatchAll(typeof(TestSaves));
            }
            catch (Exception ex)
            {
                Environment.FailFast("Test saves", ex);
            }
#endif
            Log.LogInfo($"Plugin {MyPluginInfo.PLUGIN_GUID} is loaded!");
            if (Helpers.OtherMods.CoopMod() is { } other)
            {
                Scripts.Modal.CoopConflict.Start(other);
                return;
            }

            Helpers.SaveCopies.Make();
            ModConfig.Initialize(Config);

            Helpers.UnityDiagnostics.EnableStackTraces();

            // Caught at the call site: a MissingMethodException is thrown at JIT time. Fully qualified: "Services." binds to Plugin.Services.
            try
            {
                TeamBonk.Services.UnityExceptionDiagnostics.Hook();
            }
            catch (System.Exception ex)
            {
                Log.LogWarning($"[unity-exc] Diagnostic unavailable, continuing without it: {ex.GetType().Name}: {ex.Message}");
            }

            // Same call-site guard as above.
            try
            {
                TeamBonk.Services.LogCaptureDiagnostics.Report();
            }
            catch (System.Exception ex)
            {
                Log.LogWarning($"[log-capture] Diagnostic unavailable, continuing without it: {ex.GetType().Name}: {ex.Message}");
            }

            Helpers.Injected.Register<NetPlayer>();
            Helpers.Injected.Register<CoroutineRunner>();
            Helpers.Injected.Register<MainThreadDispatcher>();
            Helpers.Injected.Register<NetworkHandler>();
#if DEBUG
            Helpers.Injected.Register<Scripts.Bot.BotController>();
#endif
            Helpers.Injected.Register<PlayerInterpolator>();
            Helpers.Injected.Register<EnemyInterpolator>();
            Helpers.Injected.Register<BossOrbInterpolator>();
            Helpers.Injected.Register<ProjectileInterpolator>();
            Helpers.Injected.Register<TumbleWeedInterpolator>();
            Helpers.Injected.Register<NetPlayersDisplayer>();
            Helpers.Injected.Register<NetPlayerCard>();
            Helpers.Injected.Register<CustomInventoryHud>();
            Helpers.Injected.Register<CameraSwitcher>();
            Helpers.Injected.Register<PlayTogetherButton>();
            Helpers.Injected.Register<CustomButton>();
            Helpers.Injected.Register<Scripts.Modal.LobbyPanel>();
            Helpers.Injected.Register<TargetSwitcher>();
            Helpers.Injected.Register<TargetSwitcherManager>();
            Helpers.Injected.Register<EnemyInterpolatorManager>();
            Helpers.Injected.Register<InteractableReviver>();
            Helpers.Injected.Register<NotificationQueueManager>();

            var services = new ServiceCollection();

            services.AddSingleton(Log);
            services.AddSingleton<NetTransportService>();
            services.AddSingleton<INetTransport>(sp => sp.GetRequiredService<NetTransportService>());

            services.AddSingleton<INetMessageRouter, NetMessageRouter>();

            services.AddSingleton<IStateBroadcastService, StateBroadcastService>();
            services.AddSingleton<IPlayerManagerService, PlayerManagerService>();
            services.AddSingleton<IEnemyManagerService, EnemyManagerService>();
            services.AddSingleton<IPlayerStatsSyncService, PlayerStatsSyncService>();
            services.AddSingleton<IDesyncDetectorService, DesyncDetectorService>();
            services.AddSingleton<IProjectileManagerService, ProjectileManagerService>();
            services.AddSingleton<ISynchronizationService, SynchronizationService>();
            services.AddSingleton<IPickupManagerService, PickupManagerService>();
            services.AddSingleton<IChestManagerService, ChestManagerService>();
            services.AddSingleton<ISpawnedObjectManagerService, SpawnedObjectManagerService>();
            services.AddSingleton<IFinalBossOrbManagerService, FinalBossOrbManagerService>();
            services.AddSingleton<ILocalizationService, LocalizationService>();
            services.AddSingleton<IGameBalanceService, GameBalanceService>();
            services.AddSingleton<IEncounterService, EncounterService>();
            services.AddSingleton<IReadinessService, ReadinessService>();
            services.AddSingleton<ILobbyViewService, LobbyViewService>();
            services.AddSingleton<ITrackerService, TrackerService>();
            services.AddSingleton<ILobbySettingsService, LobbySettingsService>();
            services.AddSingleton<IItemProjectileVisualService, ItemProjectileVisualService>();
            services.AddSingleton<IEndlessRunService, EndlessRunService>();
            services.AddSingleton<INetplaySessionService, NetplaySessionService>();

            Services = services.BuildServiceProvider();

            // Not from the constructor: a DI cycle deadlocks startup.
            Services.GetRequiredService<ILobbyViewService>().SubscribeToLobbyMessages();


            _ = Services.GetRequiredService<ISynchronizationService>();
            _ = Services.GetRequiredService<IItemProjectileVisualService>(); // Eager: it subscribes in its constructor.
            try
            {
                var harmony = new HarmonyLib.Harmony(MyPluginInfo.PLUGIN_GUID);
                harmony.PatchAll();
                Patches.NativeGate.Install(harmony);
#if DEBUG
                Helpers.SharedCodeCheck.Run();
#endif
            }
            catch (Exception ex)
            {
                Log.LogError($"Harmony patching failed: {ex}");
            }

            // Outside the try on purpose.
            Helpers.EncounterInputGrace.MarkRuntimeReady();

            var go = new GameObject("MainThreadDispatcher");
            GameObject.DontDestroyOnLoad(go);
            go.AddComponent<MainThreadDispatcher>();

            var goNetworkHandler = new GameObject("NetworkHandler");
            GameObject.DontDestroyOnLoad(goNetworkHandler);
            NetworkHandler = goNetworkHandler.AddComponent<NetworkHandler>();
            TeamBonk.Services.SteamInvites.Start();
            Helpers.UpdateCheck.Start();
#if DEBUG
            // Read once at load; toggling BotMode needs a restart.
            if (Configuration.ModConfig.BotMode.Value)
            {
                goNetworkHandler.AddComponent<Scripts.Bot.BotController>();
            }
#endif

            var goNetPlayersDisplayer = new GameObject("NetPlayersDisplayer");
            GameObject.DontDestroyOnLoad(goNetPlayersDisplayer);
            NetPlayersDisplayer = goNetPlayersDisplayer.AddComponent<NetPlayersDisplayer>();

            var goCameraSwitcher = new GameObject("CameraSwitcher");
            GameObject.DontDestroyOnLoad(goCameraSwitcher);
            CameraSwitcher = goCameraSwitcher.AddComponent<CameraSwitcher>();

            var goNotificationQueueManager = new GameObject("NotificationQueueManager");
            GameObject.DontDestroyOnLoad(goNotificationQueueManager);
            NotificationQueueManager = goNotificationQueueManager.AddComponent<NotificationQueueManager>();

            // PERF 1A: one Update for all TargetSwitchers instead of ~600.
            var goTargetSwitcherManager = new GameObject("TargetSwitcherManager");
            GameObject.DontDestroyOnLoad(goTargetSwitcherManager);
            goTargetSwitcherManager.AddComponent<TargetSwitcherManager>();

            var goEnemyInterpolatorManager = new GameObject("EnemyInterpolatorManager");
            GameObject.DontDestroyOnLoad(goEnemyInterpolatorManager);
            goEnemyInterpolatorManager.AddComponent<EnemyInterpolatorManager>();
        }

        public void AddPrefab(GameObject prefab)
        {
            prefabs.TryAdd(prefab.name, prefab);
        }

        private readonly HashSet<string> missingPrefabs = [];

        public GameObject GetPrefab(string name)
        {
            if (prefabs.TryGetValue(name.Trim(), out var prefab))
            {
                return prefab;
            }

            if (missingPrefabs.Add(name)) // asked again until it is there
            {
                Plugin.Log.LogWarning($"Prefab not found: {name}");
            }

            return null;
        }

        public void ClearPrefabs()
        {
            prefabs.Clear();
            missingPrefabs.Clear();
        }

        public void PreventDeath()
        {
            if (hasPreventedDeath)
            {
                Log.LogWarning("Death already prevented");
                return;
            }

            originalDiedAction = PlayerHealth.A_Died;
            hasPreventedDeath = true;
            PlayerHealth.A_Died = new Action(OnPlayerDied);
        }

        private void OnPlayerDied()
        {
            if (CameraSwitcher == null || CameraSwitcher.IsFollowingTarget)
            {
                return;
            }

            CameraSwitcher.StartWatching();
        }

        public void RestoreDeath(bool invokeDeathEvent)
        {
            if (!hasPreventedDeath)
            {
                return;
            }

            if (CameraSwitcher != null)
            {
                CameraSwitcher.ResetToLocalPlayer();
            }

            // Restore first: everything below can throw, and a leaked handler reaches singleplayer.
            var restored = originalDiedAction;
            PlayerHealth.A_Died = restored;
            originalDiedAction = null;
            hasPreventedDeath = false;
            try
            {
                PlayerHealth.A_Died = restored = WithoutDestroyed(restored);
            }
            catch (Exception ex)
            {
                Log.LogWarning($"Could not look through the game's death handlers: {ex}");
            }

            if (!invokeDeathEvent)
            {
                return;
            }

            if (restored == null)
            {
                Log.LogWarning("Cannot invoke the game's death handler: there was none installed when the session started.");
                return;
            }

            try
            {
                GameManager.Instance.player.playerRenderer.gameObject.SetActive(true);
            }
            catch (Exception ex)
            {
                Log.LogWarning($"Could not re-enable the player renderer before the death handler: {ex}");
            }

            // Individually: a multicast Invoke stops at the thrower and could skip GameManager.OnDied (VA 0x180503950).
            // Try around the call: a MissingMethodException from GetInvocationList fires at JIT time.
            try
            {
                InvokeDeathSubscribersIsolated(restored);
            }
            catch (Exception ex)
            {
                Log.LogWarning(
                    $"Could not split the death subscriber list ({ex.GetType().Name}: {ex.Message}); " +
                    "falling back to a single invoke.");

                try
                {
                    restored.Invoke();
                }
                catch (Exception inner)
                {
                    Log.LogWarning($"The game's death handler threw while being restored (invokeDeathEvent): {inner}");
                }
            }
        }

        /// <summary>What was destroyed while the list was held (all of a stage, after leaving by the menu) could not take itself off it. The game stops at
        /// the first handler that throws, so the next run alone would have no death screen.</summary>
        private static Il2CppSystem.Action WithoutDestroyed(Il2CppSystem.Action subscribers)
        {
            Il2CppSystem.Delegate left = subscribers;
            var destroyed = 0;
            foreach (var one in subscribers?.GetInvocationList() ?? new Il2CppSystem.Delegate[0])
            {
                if (one != null && UnityNull.IsDestroyed(one.Target))
                {
                    left = Il2CppSystem.Delegate.Remove(left, one);
                    destroyed++;
                }
            }

            if (destroyed > 0)
            {
                Log.LogInfo($"[death] {destroyed} handler(s) of things that are gone.");
            }

            return left?.TryCast<Il2CppSystem.Action>();
        }

        /// <summary>No <c>GameManager.OnDied</c> fallback: it could run the death animation twice.</summary>
        private static void InvokeDeathSubscribersIsolated(Il2CppSystem.Action subscribers)
        {
            var invocationList = subscribers.GetInvocationList();

            if (invocationList == null || invocationList.Length == 0)
            {
                subscribers.Invoke();
                return;
            }

            for (var i = 0; i < invocationList.Length; i++)
            {
                // TryCast, never a C# cast, on Il2CppInterop proxies.
                var subscriber = invocationList[i]?.TryCast<Il2CppSystem.Action>();
                if (subscriber == null)
                {
                    continue;
                }

                try
                {
                    subscriber.Invoke();
                }
                catch (Exception ex)
                {
                    Log.LogWarning(
                        $"Death subscriber {i + 1} of {invocationList.Length} threw; continuing with the rest: {ex}");
                }
            }
        }

        public AchievementPopup GetAchievementPopup()
        {
            if (AchievementPopup == null)
            {
                AchievementPopup = UnityEngine.Object.FindObjectOfType<AchievementPopup>();
                if (AchievementPopup != null && NotificationQueueManager != null)
                {
                    NotificationQueueManager.Initialize();
                }
            }
            return AchievementPopup;
        }

        public MainMenu GetMainMenu()
        {
            return MainMenu;
        }

        public void SetMainMenu(MainMenu mainMenu)
        {
            MainMenu = mainMenu;
        }

        public static bool StartNotification(
            (string tableReference, string tableEntryReference) localizedName,
            (string tableReference, string tableEntryReference) localizedDescription,
            IEnumerable<string> descriptionArgs,
            RandomSfx sfx = null,
            EItem item = EItem.Key
        )
        {
            if (Instance?.NotificationQueueManager == null)
            {
                Log.LogWarning("NotificationQueueManager is not initialized");
                return false;
            }

            Instance.NotificationQueueManager.EnqueueNotification(
                localizedName,
                localizedDescription,
                descriptionArgs,
                sfx,
                item
            );

            return true;
        }

        public static void GoToMainMenu()
        {
            if (GameManager.Instance == null || GameManager.Instance.player == null)
            {
                var menu = Helpers.WindowCast.AsCharacterMenu(WindowManager.activeWindow);
                if (menu != null)
                {
                    menu.b_back.button.onClick.Invoke();
                }

                if (WindowManager.activeWindow?.name.Contains("Maps And Stats") == true)
                {
                    WindowManager.activeWindow.allButtons.ToArray().FirstOrDefault(b => b.name == "B_Back")?.button.onClick.Invoke();
                    Helpers.WindowCast.AsCharacterMenu(WindowManager.activeWindow)?.b_back.button.onClick.Invoke();
                }
            }
            else
            {
                TransitionUI.Instance.LoadMenu();
            }
        }

        /// <summary>Always pair with <see cref="RestorePlayerInventoryActions"/> in a <c>finally</c>, or singleplayer breaks too.</summary>
        public void SavePlayerInventoryActions()
        {
            if (hasSavedInventoryActions)
            {
                Log.LogWarning("Player inventory actions already saved; not overwriting them with the silenced values.");
                return;
            }

            originalWeaponAddedAction = WeaponInventory.A_WeaponAdded;
            originalStatUpdateAction = PlayerStatsNew.A_StatUpdate;
            hasSavedInventoryActions = true;
            WeaponInventory.A_WeaponAdded = null;
            PlayerStatsNew.A_StatUpdate = null;
        }

        public void RestorePlayerInventoryActions()
        {
            if (!hasSavedInventoryActions)
            {
                Log.LogWarning("Player inventory actions not saved");
                return;
            }

            WeaponInventory.A_WeaponAdded = originalWeaponAddedAction;
            PlayerStatsNew.A_StatUpdate = originalStatUpdateAction;
            originalWeaponAddedAction = null;
            originalStatUpdateAction = null;
            hasSavedInventoryActions = false;
        }

        /// <summary>Null off the Desert or before they exist (storm messages can arrive late).</summary>
        public MapEventsDesert GetMapEventsDesert()
        {
            if (MapController.currentMap == null || MapController.currentMap.eMap != Assets.Scripts._Data.MapsAndStages.EMap.Desert)
            {
                return null;
            }

            if (mapEventsDesert == null)
            {
                mapEventsDesert = GetMapEventsManager()?.mapEvents?.TryCast<MapEventsDesert>();
            }

            return mapEventsDesert;
        }

        private MapEventsManager GetMapEventsManager()
        {
            if (mapEventsManager == null)
            {
                mapEventsManager = UnityEngine.Object.FindObjectOfType<MapEventsManager>();
            }
            return mapEventsManager;
        }

        public void ClearMapEventsManager()
        {
            mapEventsManager = null;
            mapEventsDesert = null;
        }

        public void SetWorldSize(Vector3 size)
        {
            WorldSize = size;
        }

        public Vector3 GetWorldSize()
        {
            return WorldSize;
        }

        public void ResetWorldSize()
        {
            WorldSize = Vector3.zero;
            OriginalWorldSize = Vector3.zero;
        }

        public static DistanceToPlayer GetDistanceToPlayer(Vector3 position)
        {
            if (Time.frameCount != distanceTargetFrame)
            {
                var player = GameManager.Instance.player;
                if (player == null)
                {
                    return DistanceToPlayer.Far;
                }

                var target = player.transform.position;
                if (player.IsDead())
                {
                    // FIX P2-1: the spectate target may be a destroyed NetPlayer; fall back to the local player.
                    var cameraSwitcher = Instance?.CameraSwitcher;
                    if (cameraSwitcher != null) // Unity's overloaded == also catches a destroyed object.
                    {
                        var spectateTarget = cameraSwitcher.GetCurrentTarget();
                        if (spectateTarget != null)
                        {
                            target = spectateTarget.position;
                        }
                    }
                }

                distanceTarget = target;
                distanceTargetFrame = Time.frameCount;
            }

            var distance = MathF.Sqrt(Helpers.PlainMaths.SqrDistance(position, distanceTarget));
            if (distance < Tunables.DISTANCE_CLOSE)
            {
                return DistanceToPlayer.Close;
            }
            else if (distance < Tunables.DISTANCE_MEDIUM)
            {
                return DistanceToPlayer.Medium;
            }
            else
            {
                return DistanceToPlayer.Far;
            }
        }

    }
}
