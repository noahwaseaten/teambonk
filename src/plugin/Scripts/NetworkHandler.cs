using Assets.Scripts._Data.MapsAndStages;
using Assets.Scripts.Managers;
using TeamBonk.Configuration;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using System.Linq;
using UnityEngine;

namespace TeamBonk.Scripts
{
    public class NetworkHandler : MonoBehaviour
    {
        // Rates live in Configuration/Tunables.cs; the intervals stay derived here.
        private const float lobbyUpdatetickInterval = 1f / Tunables.LOBBY_UPDATE_TICK_RATE;
        private float lobbyUpdateAccumulator = 0f;

        private const float enemyUpdatetickInterval = 1f / Tunables.ENEMY_UPDATE_TICK_RATE;
        private float enemyUpdateAccumulator = 0f;

        private const float projectileUpdatetickInterval = 1f / Tunables.PROJECTILE_UPDATE_TICK_RATE;
        private float projectileUpdateAccumulator = 0f;

        private const float tumbleWeedUpdatetickInterval = 1f / Tunables.TUMBLEWEED_UPDATE_TICK_RATE;
        private float tumbleWeedUpdateAccumulator = 0f;

        /// <summary>OB-13. Latched so a failing diagnostic warns once rather than every frame.</summary>
        private bool encounterPauseDiagnosticsFailed = false;

        private bool hasSession = false;
        private bool wasInRun;
        private float gameMaximumDeltaTime;
        private bool isHost = false;
        private bool isGameStarted = false;

        private NetTransportService transport;
        private IStateBroadcastService stateBroadcastService;
        private ISynchronizationService synchronizationService;
        private IPlayerManagerService playerManagerService;
        private IPlayerStatsSyncService playerStatsSyncService;
        private IEnemyManagerService enemyManagerService;
        private IProjectileManagerService projectileManagerService;
        private IDesyncDetectorService desyncDetectorService;

        /// <summary>OB-1. Polled at 2 Hz rather than hooked: stat changes come through too many paths.</summary>
        private const float statsCheckInterval = 0.5f;
        private float statsCheckAccumulator = 0f;

        /// <summary>From hosting, or being let in, until the session is torn down.</summary>
        public bool HasSession => hasSession;

        public bool IsHost => isHost;

        public void Awake()
        {
            transport = Plugin.Services.GetRequiredService<NetTransportService>();
            playerManagerService = Plugin.Services.GetRequiredService<IPlayerManagerService>();

            // OB-1. Subscribed here: DI is lazy, so an unresolved service would never receive anything.
            playerStatsSyncService = Plugin.Services.GetRequiredService<IPlayerStatsSyncService>();
            EventManager.SubscribePlayerStatsChangedEvents(playerStatsSyncService.ApplyRemote);

            desyncDetectorService = Plugin.Services.GetRequiredService<IDesyncDetectorService>();
            EventManager.SubscribeStateDigestEvents(desyncDetectorService.OnDigestReceived);

            EventManager.SubscribeGameStartedEvents(OnGameStarted);
            EventManager.SubscribePortalOpenedEvents(OnPortalOpened);
        }

        private void OnPortalOpened()
        {
            isGameStarted = false;
        }

        public void BeginSession(bool isHost)
        {
            hasSession = true;
            this.isHost = isHost;
            stateBroadcastService = Plugin.Services.GetRequiredService<IStateBroadcastService>();
            synchronizationService = Plugin.Services.GetRequiredService<ISynchronizationService>();
            Plugin.Log.LogInfo($"[session] Started as {(isHost ? "host" : "client")}.");
        }

        private void OnGameStarted()
        {
            isGameStarted = true;
        }

        public void Update()
        {
            try
            {
                Helpers.WindowFocus.Tick();

                // Applied after the level has loaded; LiteNetLib keeps the link itself alive on its own thread.
                if (hasSession && synchronizationService.IsLoadingNextLevel()) return;

                var inRun = hasSession && synchronizationService.HasNetplaySessionStarted();
                Patches.NativeGate.InSession = inRun;
                Patches.NativeGate.IsGuest = inRun && synchronizationService.IsServerMode() != true;
                if (inRun != wasInRun)
                {
                    wasInRun = inRun;
                    Patches.Enemies.EnemyMovementRbPatch.Forget();

                    // The game makes up for a slow frame with up to 10 physics steps. With a team's worth of attacks those make the next
                    // frame slower still, until everyone waits for the host. With 5 an overloaded host slows down a little instead.
                    if (inRun)
                    {
                        gameMaximumDeltaTime = Time.maximumDeltaTime;
                        Helpers.PlayerColours.StartRun();
                    }
                    else
                    {
                        Helpers.BigBonk.Hide();
                    }

                    Time.maximumDeltaTime = inRun ? 0.1f : gameMaximumDeltaTime;
#if DEBUG
                    if (inRun && float.TryParse(System.Environment.GetEnvironmentVariable("TB_STEPS"), out var steps))
                    {
                        Time.maximumDeltaTime = 0.02f * steps;
                    }
#endif
                }

                // Also without a session: joining and the LAN search run through here.
                transport.Session.Poll();

                if (GameManager.Instance == null || GameManager.Instance.player == null || GameManager.Instance.player.inventory == null) return;

                if (!hasSession)
                {
                    Helpers.AimLock.Tick();
                    return;
                }

                Services.AllocationDiagnostics.Sample(ModConfig.LogAllocationRate.Value);

                // OB-8. Bosses only, every 10 s.
                enemyManagerService ??= Plugin.Services.GetService<IEnemyManagerService>();
                if (enemyManagerService != null)
                {
                    Services.BossDiagnostics.Sample(enemyManagerService.GetAllRegisteredEnemies(), IsHost);
                    Helpers.EndlessPace.Tick(enemyManagerService.GetAllRegisteredEnemies());
                }

                if (Services.FrameTimeDiagnostics.Sample(ModConfig.LogFrameTiming.Value))
                {
                    enemyManagerService ??= Plugin.Services.GetService<IEnemyManagerService>();
                    Services.FrameTimeDiagnostics.Report(
                        enemyManagerService?.TrackedEnemyCount ?? 0,
                        projectileManagerService?.Count ?? 0,
                        playerManagerService.GetAllPlayers().Count(),
                        IsHost);
                }

                statsCheckAccumulator += Time.deltaTime;
                if (statsCheckAccumulator >= statsCheckInterval)
                {
                    statsCheckAccumulator = 0f;
                    playerStatsSyncService?.SendIfChanged();
                }

                Helpers.TeamStats.Tick();
                Helpers.Watchdog.Tick(inRun);
                if (inRun)
                {
                    Helpers.Ping.Tick();
                    Helpers.TeamBreak.Tick();
                    Helpers.PylonMarks.Tick();
                    Helpers.StoppedSounds.Tick();
                    Helpers.AimLock.Tick();
                    Helpers.CampfireHeal.Tick();
                    Helpers.ShieldBubble.Tick();
                    Helpers.BigBonk.Tick();
                    Helpers.TornadoSync.Tick();
                    Helpers.RunReturn.Tick();
                    projectileManagerService ??= Plugin.Services.GetService<IProjectileManagerService>();
                    farAwayAccumulator += Time.unscaledDeltaTime;
                    if (Due(ref farAwayAccumulator, FarAwaySeconds))
                    {
                        projectileManagerService.HideFarAway();
                    }
                }

                desyncDetectorService?.Tick(Time.deltaTime);

                // OB-13. Try one level up: an unresolved Physics.simulationMode throws MissingMethodException at JIT time.
                if (!encounterPauseDiagnosticsFailed)
                {
                    try
                    {
                        Services.EncounterPauseDiagnostics.Sample(ModConfig.LogEncounterPause.Value);
                    }
                    catch (System.Exception ex)
                    {
                        encounterPauseDiagnosticsFailed = true;
                        Plugin.Log.LogWarning(
                            $"[pause] OB-13 diagnostic disabled for this session: {ex.Message}");
                    }
                }
                Services.BandwidthDiagnostics.Sample(
                    ModConfig.LogBandwidth.Value, transport, playerManagerService);

                Helpers.ItemVisualSync.Flush();

                lobbyUpdateAccumulator += Time.deltaTime;

                if (isHost && isGameStarted)
                {
                    enemyUpdateAccumulator += Time.deltaTime;
                    projectileUpdateAccumulator += Time.deltaTime;

                    if (MapController.runConfig.mapData.eMap == EMap.Desert)
                    {
                        tumbleWeedUpdateAccumulator += Time.deltaTime;
                    }
                }


                // Once per frame at most: within one frame nothing has moved, so catching up would only make a slow frame slower.
                if (Due(ref lobbyUpdateAccumulator, lobbyUpdatetickInterval))
                {
                    stateBroadcastService.Update();
                }

                if (isHost && Due(ref enemyUpdateAccumulator, enemyUpdatetickInterval))
                {
                    // Hits before the enemy delta, so clients replay damage before the HP that includes it.
                    synchronizationService.FlushEnemyDamage();
                    Helpers.WeaponHitSparks.Flush();
                    stateBroadcastService.UpdateEnemies();
                }

                if (isHost && Due(ref projectileUpdateAccumulator, projectileUpdatetickInterval))
                {
                    stateBroadcastService.UpdateProjectiles();
                }

                if (isHost && Due(ref tumbleWeedUpdateAccumulator, tumbleWeedUpdatetickInterval))
                {
                    stateBroadcastService.UpdateTumbleWeeds();
                }
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogError($"NetworkHandler Update error: {ex}");
            }
        }

        /// <summary>An eighth of the projectiles each time, so each one twice a second whatever the frame rate.</summary>
        private const float FarAwaySeconds = 1f / 16f;
        private float farAwayAccumulator;

        [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
        private static bool Due(ref float accumulator, float interval)
        {
            if (accumulator < interval)
            {
                return false;
            }

            accumulator %= interval;
            return true;
        }

        /// <summary>Without a word the others would keep this place free for two minutes, and guests would wait that long for their host.
        /// A game that starts again cannot come back to it.</summary>
        public void OnApplicationQuit()
        {
            try
            {
                transport?.Session.Stop("closed the game");
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning($"[session] No goodbye: {ex.Message}");
            }
        }

        /// <param name="keepLobby">The run is over but the players stay connected, for another one.</param>
        public void ResetNetworking(bool keepLobby = false)
        {
            isGameStarted = false;
            Plugin.Services.GetService<IItemProjectileVisualService>()?.Reset();
            Patches.Projectiles.RocketPatches.Reset();
            Patches.Projectiles.ProjectileBasePatches.ResetReceived();
            Helpers.ExplosionDiagnostics.Reset();
            Helpers.WeaponHitSparks.Reset();
            Helpers.ProjectileSizeDiagnostics.Reset();
            Helpers.ItemVisualSync.Reset();
            Helpers.TeamStats.Reset();
            Helpers.RunReturn.Reset();
            Helpers.BigBonk.Reset();
            Helpers.TornadoSync.Reset();
            Patches.RunEvents.Reset();
            Helpers.ItemGifts.Reset();
            Helpers.Peaks.Reset();
            Interactables.InteractableReviver.ResetRun();
            Helpers.TeamBreak.Reset();
            Helpers.AimLock.Reset();
            NetPlayer.CustomInventoryHud.ResetRun();
            Helpers.PlayerColours.EndRun();
            Helpers.ReplayedHitDiagnostics.Reset();
            Patches.Items.EventListenerOwnership.ResetKillers();

            // FIX P0-5: ~40 patches (SaveManager included) gate on this; left set, singleplayer takes netplay paths.
            hasSession = false;

            Patches.Unity.TransformFallbackDiagnostics.Reset();
            Services.TrackerAttributionDiagnostics.Reset();
            Services.HostGuardDiagnostics.Reset();
            Services.FrameTimeDiagnostics.Reset();
            Services.BossDiagnostics.Reset();
            Patches.RunStatsPatches.ResetDiagnostics();
            Patches.Items.HitItemOwnership.ResetDiagnostics();
            Patches.Items.TeammateCombatStats.ResetDiagnostics();
            Patches.Enemies.DebuffAttribution.Clear();
            Services.PickupLifetimeDiagnostics.Reset();
            playerStatsSyncService?.Reset();
            desyncDetectorService?.Reset();
            Patches.WeaponInventoryPatches.ResetForeignInventoryReport();

            // PERF 1A: OnDisable may never fire for the finished session's enemies.
            Enemies.TargetSwitcherManager.Clear();
            Snapshot.EnemyInterpolatorManager.Clear();

            // Encounter-UI statics hold destroyed components from the finished session.
            Patches.ChestWindowUiPatches.Reset();
            Helpers.Protection.Stop();
            Helpers.ShieldBubble.Reset();
            Patches.Projectiles.ProjectileBasePatches.ClearOpacityCache();
            Helpers.EncounterInputGrace.Reset();
            Services.AllocationDiagnostics.Reset();
            Services.BandwidthDiagnostics.Reset();
            Services.EncounterPauseDiagnostics.Reset();

            playerManagerService?.RememberLooks(keepLobby);
            if (!keepLobby)
            {
                Plugin.Instance.Mode = new();
                isHost = false;
                transport.Reset();
            }

            try
            {
                stateBroadcastService?.Reset();
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning($"Error resetting state broadcast: {ex}");
            }
            finally
            {
                stateBroadcastService = null;
            }

            try
            {
                synchronizationService?.Reset();
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning($"Error resetting Synchronization service: {ex}");
            }
            finally
            {
                synchronizationService = null;
            }

            playerManagerService?.Reset();

            if (keepLobby)
            {
                transport.ReopenLobby();
                BeginSession(isHost);
            }
        }
    }
}
