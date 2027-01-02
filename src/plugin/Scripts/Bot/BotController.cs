// Debug-only test tooling. See docs/netplay/05-local-testing.md.
#if DEBUG
using System.Linq;
using TeamBonk.Helpers;
using Assets.Scripts.Managers;
using Assets.Scripts.Utility;
using Assets.Scripts.Inventory__Items__Pickups.Interactables;
using Assets.Scripts.Actors.Player;
using TeamBonk.Configuration;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>Writes only to <see cref="BotInput"/>, never to sync services, so its actions replicate like a player's.</summary>
    public partial class BotController : MonoBehaviour
    {
        internal enum BotState { Idle, Joining, InLobby, Following, Detouring, Reviving, Rewarding }

        internal static BotController Instance;

        internal BotState State = BotState.Idle;
        internal int RewardsPicked;
        internal int InteractablesUsed;
        internal int Revives;
        internal int Teleports;

        private ISynchronizationService synchronizationService;
        private IPlayerManagerService playerManagerService;
        private INetplaySessionService netplaySessionService;
        private ILobbyViewService lobbyViewService;
        private float nextJoinCheckTime;
        private float menuSince = -1f;
        private float joinStartTime;

        /// <summary>How long the main menu must have been up before the bot joins.</summary>
        private const float MENU_SETTLE_SECONDS = 3f;

        /// <summary>A join that has not reached the lobby by then is cancelled and retried.</summary>
        private const float JOIN_TIMEOUT_SECONDS = 30f;
        private float nextLobbyActionTime;
        private bool characterChosen;
        private int confirmPresses;

        private float nextOwnerLookupTime;
        private Transform ownerTransform;
        private bool loggedNoOwner;
        private Vector3? steerTarget;
        private float bestTargetDistance = float.MaxValue;
        private float lastProgressTime;

        private BotState stateBeforeReward = BotState.Following;
        private bool actedOnWindow;
        private float rewardStartTime;
        private bool loggedRewardStall;

        /// <summary>Seconds in one reward window before the bot falls back to taking or skipping.</summary>
        private const float REWARD_STALL_SECONDS = 15f;

        private ISpawnedObjectManagerService spawnedObjectManagerService;
        private DetectInteractables detect;
        private BaseInteractable detourTarget;
        private float detourStartTime;
        private Interactables.InteractableReviver coffin;
        private Vector3 coffinPosition;
        private uint revivingId;
        private float nextCoffinLookupTime;
        private bool detoursDisabled;

        private bool announced;
        private float lastStatusTime = -999f;

        /// <summary>The host's avatar position, or null when there is no host avatar.</summary>
        internal Vector3? OwnerPosition { get; private set; }

        public void Awake()
        {
            Instance = this;
            synchronizationService = Plugin.Services.GetRequiredService<ISynchronizationService>();
            playerManagerService = Plugin.Services.GetRequiredService<IPlayerManagerService>();
            netplaySessionService = Plugin.Services.GetRequiredService<INetplaySessionService>();
            lobbyViewService = Plugin.Services.GetRequiredService<ILobbyViewService>();
            spawnedObjectManagerService = Plugin.Services.GetRequiredService<ISpawnedObjectManagerService>();
        }

        /// <summary>TB_GUESTFPS, the same for a guest.</summary>
        private static readonly int guestFramesPerSecond = int.TryParse(System.Environment.GetEnvironmentVariable("TB_GUESTFPS"), out var guests) ? guests : 30;

        /// <summary>TB_FPS=-1 measures how fast it can go.</summary>
        private static readonly int framesPerSecond = int.TryParse(System.Environment.GetEnvironmentVariable("TB_FPS"), out var asked) ? asked : 30;

        private float nextVolumeCheck;
        private float listenerVolume;

        private float ListenerForRecording()
        {
            if (Time.unscaledTime >= nextVolumeCheck && float.TryParse(System.Environment.GetEnvironmentVariable("TB_SOUND"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var wanted))
            {
                nextVolumeCheck = Time.unscaledTime + 1f; // the headphones may change
                var windows = OwnVolume.Set(0.004f);
                if (listenerVolume == 0f)
                {
                    Plugin.Log.LogInfo($"[bot] Windows plays this at {windows}.");
                }

                // record60.py checks from outside that nobody hears it, then leaves this file.
                listenerVolume = windows < 0.005f ? (System.IO.File.Exists(System.Environment.GetEnvironmentVariable("TB_SOUND_OK")) ? wanted : 0.002f) : 0f;
            }

            return listenerVolume;
        }

        public void Update()
        {
            QuestCounts.Tick();
            ChallengeScene.Tick();
            TickSwarmLog();
            TickLeave();
            ReportPickups();
            TickTornadoes();
            if (!ModConfig.BotMode.Value)
            {
                return;
            }

            if (!announced)
            {
                announced = true;
                Helpers.MethodTable.Write();
                // An unfocused player may pause.
                Application.runInBackground = true;
                Plugin.Log.LogInfo($"[bot] BotMode on{(IsAutoHost ? " as auto-host" : "")}: runInBackground, muted, 30 FPS cap.");
            }

            // Every frame: the game applies its own settings again on every scene.
            // TB_SOUND: to record. Windows plays this program so quietly that nobody hears it, and the recording makes it loud again.
            AudioListener.volume = IsAutoHost ? ListenerForRecording() : 0f;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = IsAutoHost ? framesPerSecond : guestFramesPerSecond;
            try
            {
                TickLab();
                Helpers.MethodTable.NoteSlowFrame();
                LogShrine();
            }
            catch (System.Exception ex) when (!shrineFailed)
            {
                shrineFailed = true;
                Plugin.Log.LogWarning($"[look] {ex.Message}");
            }
            catch (System.Exception)
            {
                // said once
            }


            BotFirstLaunch.Confirm();
            if (TickGallery())
            {
                return;
            }

            TickProblem();
            UpdateSessionState();
            TickRunEnd();
            TickPickShots();
            if (TickEndPick())
            {
                return;
            }

            switch (State)
            {
                case BotState.Idle:
                    if (IsAutoHost)
                    {
                        TryHost();
                    }
                    else
                    {
                        TryJoin();
                    }

                    break;
                case BotState.Joining:
                case BotState.InLobby:
                    TickLobby();
                    break;
                case BotState.Following:
                case BotState.Detouring:
                case BotState.Reviving:
                    TickFrail();
                    HelpAgainstBoss();
                    if (!TryEnterRewarding())
                    {
                        TickInRun();
                    }

                    break;
                case BotState.Rewarding:
                    TickRewarding();
                    break;
            }

            LogStatus();
        }

        private float problemSince = -1f;
        private int problemStep;

        /// <summary>TB_PROBLEM=buttons: takes a picture of the window that says why joining failed, then presses the first of them, and so on.</summary>
        private void TickProblem()
        {
            var presses = System.Environment.GetEnvironmentVariable("TB_PROBLEM");
            if (presses == null || netplaySessionService.Problem is not { } problem || Modal.LobbyPanel.Current == null)
            {
                problemSince = -1f;
                return;
            }

            if (problemSince < 0f)
            {
                problemSince = Time.unscaledTime;
                Plugin.Log.LogInfo($"[bot] problem: {problem.Title} | {problem.Text} | {string.Join("; ", problem.Mods.Select(m => $"{m.Name}: {m.Mine ?? "-"} / {m.Theirs ?? "-"}"))}");
                return;
            }

            var buttons = presses.Split(',');
            var seconds = Time.unscaledTime - problemSince;
            if (problemStep % 2 == 0 && seconds > 3f)
            {
                OwnShot.Take($"problem{problemStep / 2}-{System.IO.Path.GetFileName(BepInEx.Paths.GameRootPath)}");
                problemStep++;
            }
            else if (problemStep % 2 == 1 && seconds > 6f && problemStep / 2 < buttons.Length)
            {
                Modal.LobbyPanel.Current.TestPress(buttons[problemStep / 2]);
                problemStep++;
                problemSince = -1f;
            }
        }

        /// <summary>TB_LEAVE=60: the guest leaves by the menu after so many seconds of the run, and comes back in the same game.</summary>
        private static bool left;

        private void TickLeave()
        {
            if (!left && !IsAutoHost && synchronizationService.HasNetplaySessionStarted()
                && float.TryParse(System.Environment.GetEnvironmentVariable("TB_LEAVE"), out var at) && Assets.Scripts.Utility.MyTime.runTimer > at)
            {
                left = true;
                Plugin.Log.LogInfo("[return] Leaving by the menu.");
                Plugin.GoToMainMenu();
            }
        }

        private static bool shrineFailed;

        private float nextEndPress;

        /// <summary>Clicks through the game's own end screens, back to the menu.</summary>
        private bool rematchSeen, rematchPressed;

        private void TickRunEnd()
        {
            if (BotRewards.IsMapTour && IsAutoHost && synchronizationService.HasNetplaySessionStarted())
            {
                BotRewards.TickMapTour();
            }

            if (!synchronizationService.HasRunEnded() || Time.unscaledTime < nextEndPress || crowdSceneRuns
                || (endPick != null && Modal.TeamDetails.TestRows > 0 && mouseStep <= 2 * Modal.TeamDetails.TestRows && FindObjectOfType<DeathStatsUi>() != null))
            {
                return;
            }

            // TB_REMATCH=1: the guest wants to play again at once, the host a little later.
            if (System.Environment.GetEnvironmentVariable("TB_REMATCH") == "1" && Helpers.Rematch.TestPress != null)
            {
                nextEndPress = Time.unscaledTime + (IsAutoHost ? 12f : 5f);
                if (!rematchPressed && rematchSeen)
                {
                    rematchPressed = true;
                    Helpers.Rematch.TestPress();
                    nextEndPress = Time.unscaledTime + 60f;
                }
                else if (!rematchSeen)
                {
                    rematchSeen = true;
                }

                CoroutineRunner.Instance.Run(ShootSoon());
                System.Collections.IEnumerator ShootSoon()
                {
                    yield return new WaitForSecondsRealtime(2f);
                    OwnShot.Take($"again-{(IsAutoHost ? "host" : "guest")}-{(rematchPressed ? "pressed" : "before")}");
                }

                return;
            }

            if (lastStandScene && !IsAutoHost && nextEndPress == 0f)
            {
                nextEndPress = Time.unscaledTime + 45f; // the host waits in the lobby meanwhile
                return;
            }

            nextEndPress = Time.unscaledTime + 4f;
            var selected = ButtonManager.selectedButton2;
            MyButton press = selected != null && selected.gameObject.activeInHierarchy ? selected : null;
            var window = WindowManager.activeWindow;
            if (window != null)
            {
                foreach (var button in window.allButtons)
                {
                    if (button != null && button.gameObject.activeInHierarchy
                        && (press == null || button.gameObject.name.Contains("Menu") || button.gameObject.name.Contains("Confirm")))
                    {
                        press = button;
                    }
                }
            }

            Plugin.Log.LogInfo($"[bot] end screen {window?.name ?? "(no window)"}: pressing {press?.gameObject.name ?? "nothing"}.");
            if (press != null && press.button != null)
            {
                press.button.onClick.Invoke();
            }
        }

        private float nextFrailTime = -1f;

        /// <summary>Test setting: the next hit of an enemy goes through the game's own death.</summary>
        private void TickFrail()
        {
            var health = GameManager.Instance?.player?.inventory?.playerHealth;
            if (ModConfig.TestFrailSeconds.Value <= 0f || health == null || health.hp <= 0 || nextFrailTime < 0f
                || !synchronizationService.HasNetplaySessionStarted())
            {
                nextFrailTime = Time.time + (ModConfig.TestFrailSeconds.Value * (IsAutoHost ? 2.4f : 1f));
                return;
            }

            if (Time.time >= nextFrailTime)
            {
                nextFrailTime = Time.time + (ModConfig.TestFrailSeconds.Value * (IsAutoHost ? 2.4f : 1f));
                if (System.Environment.GetEnvironmentVariable("TB_FALL") == "1")
                {
                    health.KillPlayer(); // to see the end of a run without waiting for it
                    return;
                }

                health.shield = 0f;
                health.hp = 1;
                Plugin.Log.LogInfo("[bot] down to 1 health.");
            }
        }

        /// <summary>On the main menu, joins the room the host's copy wrote to the room-code file.</summary>
        private void TryJoin()
        {
            if (Time.unscaledTime < nextJoinCheckTime)
            {
                return;
            }

            nextJoinCheckTime = Time.unscaledTime + 1f;

            // Only from a settled main menu: opening "Menu" runs ResetNetworking and kills an early join.
            if (WindowManager.activeWindow == null || WindowManager.activeWindow.name != "Menu")
            {
                menuSince = -1f;
                return;
            }

            if (menuSince < 0f)
            {
                menuSince = Time.unscaledTime;
            }

            if (Time.unscaledTime - menuSince < MENU_SETTLE_SECONDS
                || netplaySessionService.IsBusy
                || synchronizationService.HasNetplaySessionInitialized())
            {
                return;
            }

            var playTogether = Plugin.Instance.PlayTogetherButton;
            if (playTogether == null || Modal.LobbyPanel.Current != null)
            {
                return;
            }

            // Started again after a "crash".
            var code = left || System.Environment.GetEnvironmentVariable("TB_REJOIN") == "1" ? Helpers.OwnRunFile.Read()?.Invite
                : Helpers.BotRoomCodeFile.ReadFresh(System.TimeSpan.FromMinutes(10));
            if (code == null)
            {
                return;
            }

            // The file is kept until the bot reaches the lobby, so a failed join can retry.
            State = BotState.Joining;
            joinStartTime = Time.unscaledTime;
            Plugin.Log.LogInfo($"[bot] joining {code}.");
            playTogether.OnClick();
            netplaySessionService.JoinAgain(code);
        }

        /// <summary>Gives up on a join that has not reached the lobby, so the bot can try again.</summary>
        private void CheckJoinTimeout()
        {
            if (Time.unscaledTime - joinStartTime < JOIN_TIMEOUT_SECONDS)
            {
                return;
            }

            Plugin.Log.LogWarning($"[bot] join did not reach the lobby in {JOIN_TIMEOUT_SECONDS:F0}s; cancelling and retrying.");
            netplaySessionService.Cancel();

            // A retry waits for no panel, so remove the one the join opened.
            var panel = Modal.LobbyPanel.Current;
            if (panel != null)
            {
                GameObject.Destroy(panel.gameObject);
            }

            ResetRun();
            State = BotState.Idle;
            nextJoinCheckTime = Time.unscaledTime + 2f;
        }

        /// <summary>Derives the bot state from the session flags, so a dropped session returns to <see cref="BotState.Idle"/>.</summary>
        private void UpdateSessionState()
        {
            var initialized = synchronizationService.HasNetplaySessionInitialized();
            var started = synchronizationService.HasNetplaySessionStarted();

            if (!initialized && !netplaySessionService.IsBusy && State != BotState.Idle)
            {
                if (State != BotState.Joining)
                {
                    Plugin.Log.LogInfo("[bot] session ended, back to idle.");
                }

                ResetRun();
                State = BotState.Idle;
                return;
            }

            // Room-code file not deleted here (other bots need it); the host deletes it at StartGame.
            if (State == BotState.Joining && initialized)
            {
                State = BotState.InLobby;
                Plugin.Log.LogInfo("[bot] in the lobby.");
            }
            else if (State == BotState.Idle && initialized)
            {
                // A session joined by hand or invite.
                State = BotState.InLobby;
                Plugin.Log.LogInfo("[bot] adopting a session it did not start; in the lobby.");
            }
            else if (State == BotState.Joining)
            {
                CheckJoinTimeout();
            }

            if (State > BotState.InLobby && Modal.LobbyPanel.Current != null)
            {
                Plugin.Log.LogInfo("[bot] back in the lobby after the run.");
                ResetRun();
                State = BotState.InLobby;
            }

            if (State == BotState.InLobby && started)
            {
                State = BotState.Following;
                Plugin.Log.LogInfo(IsAutoHost ? "[bot] run started, hosting." : "[bot] run started, following the host.");
            }
        }

        private void ResetRun()
        {
            characterChosen = false;
            confirmPresses = 0;
            detoursDisabled = false;
            BotInput.Clear();
            OwnerPosition = null;
            ownerTransform = null;
            loggedNoOwner = false;
            detect = null;
            EndDetour();
            EndRevive();
            BotTargets.ResetStage();
            DropTarget();
            ResetAutoHost();
        }

        /// <summary>The bot's own player, or null between stages and on loading screens.</summary>
        private static MyPlayer LocalPlayer()
        {
            var player = GameManager.Instance?.player;
            return player != null && player.playerMovement != null && player.playerMovement.feet != null ? player : null;
        }

        /// <summary>Finds the host's avatar once a second; null when there is none.</summary>
        private void RefreshOwner()
        {
            if (Time.unscaledTime >= nextOwnerLookupTime || ownerTransform == null)
            {
                nextOwnerLookupTime = Time.unscaledTime + 1f;
                var host = playerManagerService.GetHost();
                var netPlayer = host != null ? playerManagerService.GetNetPlayerByNetplayId(host.ConnectionId) : null;
                ownerTransform = netPlayer != null && netPlayer.Model != null ? netPlayer.Model.transform : null;
            }

            OwnerPosition = ownerTransform != null ? ownerTransform.position : null;
        }

        /// <summary>Following, Detouring and Reviving share the stage-transition handling.</summary>
        private void TickInRun()
        {
            var me = LocalPlayer();
            if (me == null)
            {
                // Stage transition or loading screen: hold still, forget targets; new map next.
                BotInput.Move = Vector2.zero;
                BotInput.CancelInteract();
                detect = null;
                EndDetour();
                EndRevive();
                BotTargets.ResetStage();
                OnStageGone();
                return;
            }

            if (synchronizationService.HasNetplaySessionStarted())
            {
                TickPauseMenuTest();
                TickCrowdScene();
                TickBannerTour(); // before the check below: alone, this menu is what pauses the game
            }

            if (synchronizationService.HasNetplaySessionStarted() && !MyTime.paused && (TickAimTour(me) || TickVoteTour(me) || TickPingTour(me) || TickQuestScene(me) || TickLookScene(me) || TickReviveScene(me)))
            {
                return;
            }

            // Paused (MyTime.Pause does not freeze Time.time) or not started: hold and restart the stuck clocks.
            if (!synchronizationService.HasNetplaySessionStarted() || MyTime.paused)
            {
                BotInput.Move = Vector2.zero;
                BotInput.CancelInteract();
                DropTarget();
                detourStartTime += Time.deltaTime;
                return;
            }

            if (detect == null) // Unity's ==: a destroyed component reads as null and is fetched again
            {
                detect = me.GetComponentInChildren<DetectInteractables>();
            }

            switch (State)
            {
                case BotState.Detouring:
                    TickDetour(me);
                    break;
                case BotState.Reviving:
                    TickRevive(me);
                    break;
                default:
                    TickFollow(me);
                    break;
            }
        }

        private int burgerLogs;
        private float nextBurgerLogTime;

        /// <summary>TB_REMOVE=1: the host removes the first teammate from its pause menu.</summary>
        private static readonly bool removeTour = System.Environment.GetEnvironmentVariable("TB_REMOVE") == "1";
        private int removeStep;

        private void TickRemoveTour(PauseUi pause, float seconds)
        {
            if (!IsAutoHost || removeStep >= 2 || seconds < 3f + (removeStep * 2f))
            {
                return;
            }

            removeStep++;
            pause.main.RuntimeGetComponentsInChildren<Button.CustomButton>(true).First(b => b.name == "RemovePlayer").OnClick();
            if (removeStep == 1 && System.Environment.GetEnvironmentVariable("TB_OWNSHOTS") == "1")
            {
                CoroutineRunner.Instance.Run(OwnShot.TakeOwn(System.IO.Path.Combine(System.Environment.GetEnvironmentVariable("TB_PICTURES"), "remove.want")));
            }

            Plugin.Log.LogInfo($"[bot] remove {removeStep}: {playerManagerService.GetAllPlayers().Count()} player(s) left.");
        }

        /// <summary>TB_GIVE=1: whoever sits in the pause menu gives an item away, one press at a time.</summary>
        private static readonly bool giveTour = System.Environment.GetEnvironmentVariable("TB_GIVE") == "1";
        private int giveStep;

        private void TickGiveTour(PauseUi pause, float seconds)
        {
            if (pauseMenusOpened > 1 || seconds < 3f + (giveStep * 2f))
            {
                return;
            }

            giveStep++;
            var inventory = GameManager.Instance.player.inventory.itemInventory;
            var them = playerManagerService.GetAllPlayersExceptLocal().First().ConnectionId;
            switch (giveStep)
            {
                case 1: pause.main.RuntimeGetComponentsInChildren<Button.CustomButton>(true).First(b => b.name == "GiveItem").OnClick(); break;
                case 2: Scripts.Modal.GivePage.TestPress("Item0"); break;
                case 3: Scripts.Modal.GivePage.TestPress("GiveButton"); break;
            }

            Plugin.Log.LogInfo($"[bot] give {giveStep}: {inventory.items.Count} kinds of items, page {pause.current?.name}, may give again: {ItemGifts.CanGiveTo(them)}");
        }

        private float nextPauseMenuTime, nextTooltipLook;
        private float pauseMenuOpenedAt = -1f;
        private int pauseMenusOpened;
        private int pauseMenusClosedByBot;

        /// <summary>Test only (OB-64): sits in the pause menu so a reward arrives under it; closes it after 10 s.</summary>
        private void TickPauseMenuTest()
        {
            if (!ModConfig.TestOpenPauseMenu.Value || (aimTour && IsAutoHost && aimPhase < AimPhases))
            {
                return;
            }

            var pause = UiManager.Instance == null ? null : UiManager.Instance.pause;
            if (pause == null)
            {
                return;
            }

            var now = Time.unscaledTime;
            if (pause.IsPaused())
            {
                if (removeTour)
                {
                    TickRemoveTour(pause, now - pauseMenuOpenedAt);
                }

                if (giveTour)
                {
                    TickGiveTour(pause, now - pauseMenuOpenedAt);
                }
                else if (pauseMenuOpenedAt >= 0f && now - pauseMenuOpenedAt > 5f && pause.current == pause.main && now > nextTooltipLook)
                {
                    nextTooltipLook = now + 15f;
                    foreach (var shown in UiManager.Instance.pause.inventory.itemContainers) // what hovering over an item says
                    {
                        Plugin.Log.LogInfo($"[bot] tooltip: {shown.toolTipObject.text.Replace("\n", " / ")}, after {shown.toolTipObject.hoverTimeForShow} s");
                    }

                    var theirs = pause.main.transform.Find("TeamBonkBuilds")?.gameObject.RuntimeGetComponentsInChildren<ToolTipObject>(true);
                    foreach (var tip in theirs ?? [])
                    {
                        Plugin.Log.LogInfo($"[bot] a teammate's tooltip: {tip.text.Replace("\n", " / ")}, after {tip.hoverTimeForShow} s");
                    }

                    if (theirs is { Length: > 0 })
                    {
                        var last = theirs[theirs.Length - 1];
                        ToolTip.Instance?.SetTip(last.text, last.GetComponent<RectTransform>());
                        CoroutineRunner.Instance.Run(OnceOpen());
                        static System.Collections.IEnumerator OnceOpen()
                        {
                            yield return new WaitForSecondsRealtime(0.8f); // it grows in
                            OwnShot.Take("tooltip");
                        }
                    }

                }
                else if (pauseMenuOpenedAt >= 0f && now - pauseMenuOpenedAt > 7f && pause.current == pause.main)
                {
                    pause.GoToOptions();
                }

                if (pauseMenuOpenedAt >= 0f && now - pauseMenuOpenedAt > 10f)
                {
                    Patches.PauseUiPatches.Close(pause);
                    pauseMenuOpenedAt = -1f;
                    pauseMenusClosedByBot++;
                }

                return;
            }

            pauseMenuOpenedAt = -1f;
            if (now < nextPauseMenuTime || !pause.CanPause() || Assets.Scripts.Utility.MyTime.time < 3f)
            {
                return;
            }

            nextPauseMenuTime = now + 15f;
            pause.Pause();
            if (pause.IsPaused())
            {
                pauseMenuOpenedAt = now;
                pauseMenusOpened++;
                Plugin.Log.LogInfo($"[bot] opened the pause menu ({pauseMenusOpened} so far, {pauseMenusClosedByBot} closed by the bot after 10 s).");
            }
        }

        private void TickFollow(MyPlayer me)
        {
            if (IsAutoHost)
            {
                TickHostRun(me);
                return;
            }

            RefreshOwner();
            if (!OwnerPosition.HasValue)
            {
                BotInput.Move = Vector2.zero;
                DropTarget();
                if (!loggedNoOwner)
                {
                    loggedNoOwner = true;
                    Plugin.Log.LogInfo("[bot] no owner to follow.");
                }

                return;
            }

            loggedNoOwner = false;
            var owner = OwnerPosition.Value;

            // Reviving the host outranks everything but a reward window.
            if (TryStartRevive())
            {
                return;
            }

            if (TickPylons(me))
            {
                return;
            }

            // Test only: walk into a burger copy (it heals on contact, so steer through, not to, it).
            if (ModConfig.TestSeekBurgers.Value)
            {
                var burger = Helpers.ItemVisualSync.NearestBorgor(me.transform.position, 3f * ModConfig.BotFollowDistance.Value);
                if (burger.HasValue)
                {
                    if (burgerLogs < 5 && Time.unscaledTime >= nextBurgerLogTime)
                    {
                        burgerLogs++;
                        nextBurgerLogTime = Time.unscaledTime + 5f;
                        Plugin.Log.LogInfo($"[bot] seeking a burger {Vector3.Distance(burger.Value, me.transform.position):F1} away.");
                    }

                    var toBurger = burger.Value - me.transform.position;
                    toBurger.y = 0f;
                    BotInput.Move = BotSteering.ToInputAxes(toBurger, me.playerMovement.feet);
                    CheckStuck(me, burger.Value, toBurger.magnitude, owner);
                    return;
                }
            }

            if (TickShareShrine(me, owner))
            {
                return;
            }

            var detour = FindDetourSafely(me.transform.position, owner);
            if (detour != null)
            {
                TeleportToShadyGuy(me, detour);
                detourTarget = detour;
                detourStartTime = Time.time;
                State = BotState.Detouring;
                DropTarget();
                return;
            }

            var target = BotSteering.PickFollowPoint(owner, me.transform.position, ModConfig.BotFollowDistance.Value, Time.time);
            SteerTo(me, target, owner);
        }

        /// <summary>Test only (OB-67): the Shady Guy can be across the map, past the detour time limit.</summary>
        private void TeleportToShadyGuy(MyPlayer me, BaseInteractable detour)
        {
            if (!ModConfig.TestSeekEverything.Value
                && (!ModConfig.TestSeekShadyGuy.Value || detour.GetComponentInChildren<InteractableShadyGuy>() == null))
            {
                return;
            }

            if (ModConfig.TestSeekEverything.Value && me.inventory.goldInt < 1000)
            {
                me.inventory.ChangeGold(1000);
            }

            var spot = GroundUnder(detour.transform.position + new Vector3(2f, 0f, 0f), detour.transform.position, 3f);
            me.transform.position = spot;
            var body = me.playerMovement.rb;
            if (body != null)
            {
                body.position = spot;
                body.velocity = Vector3.zero;
            }

            Teleports++;
            Plugin.Log.LogInfo($"[bot] teleported to {detour.name}.");
        }

        /// <summary>Detours are optional; a throw disables them for the session rather than stopping movement.</summary>
        private BaseInteractable FindDetourSafely(Vector3 bot, Vector3 owner)
        {
            // TestShareShrines: a client on a chest detour never reaches the shrine its host stands in.
            if (detoursDisabled || (ModConfig.TestShareShrines.Value && !IsAutoHost))
            {
                return null;
            }

            try
            {
                if (ModConfig.TestSeekEverything.Value)
                {
                    return BotTargets.FindUntried(spawnedObjectManagerService);
                }

                if (ModConfig.TestSeekShadyGuy.Value)
                {
                    var shadyGuy = BotTargets.FindShadyGuy(spawnedObjectManagerService);
                    if (shadyGuy != null)
                    {
                        return shadyGuy;
                    }
                }

                return BotTargets.FindDetour(bot, owner, 3f * ModConfig.BotFollowDistance.Value, detect);
            }
            catch (System.Exception ex)
            {
                detoursDisabled = true;
                Plugin.Log.LogWarning($"[bot] detour search failed, detours off for this session: {ex.GetType().Name}: {ex.Message}");
                return null;
            }
        }

        /// <summary>The game's current interactable for the bot's player, by instance id; null when none.</summary>
        internal int? CurrentInteractableId()
        {
            var current = detect != null ? detect.currentInteractable : null;
            return current != null ? current.GetInstanceID() : null;
        }

        private bool IsCurrentInteractable(BaseInteractable target)
        {
            var current = detect != null ? detect.currentInteractable : null;
            return current != null && target != null && current.GetInstanceID() == target.GetInstanceID();
        }

        private void TickDetour(MyPlayer me)
        {
            RefreshOwner();
            if (IsAutoHost)
            {
                // The host follows no one: its own position is the anchor.
                OwnerPosition = me.transform.position;
            }

            if (!OwnerPosition.HasValue || detourTarget == null || !detourTarget.CanInteract())
            {
                EndDetour();
                return;
            }

            if (TryStartRevive())
            {
                return;
            }

            if (IsCurrentInteractable(detourTarget))
            {
                BotInput.PressInteract(detourTarget.GetInstanceID());
                BotInput.Move = Vector2.zero;
                InteractablesUsed++;
                Plugin.Log.LogInfo($"[bot] used {detourTarget.gameObject.name}.");
                BotTargets.Blacklist(detourTarget);
                EndDetour();
                return;
            }

            if (Time.time - detourStartTime > 2f * ModConfig.BotStuckSeconds.Value)
            {
                Plugin.Log.LogInfo($"[bot] gave up on {detourTarget.gameObject.name}.");
                BotTargets.Blacklist(detourTarget);
                EndDetour();
                return;
            }

            SteerTo(me, detourTarget.transform.position, OwnerPosition.Value);
        }

        private void EndDetour()
        {
            detourTarget = null;
            if (State == BotState.Detouring)
            {
                State = BotState.Following;
            }

            DropTarget();
        }

        /// <summary>Switches to Reviving when a teammate is dead and their grave is there.</summary>
        private bool TryStartRevive()
        {
            if (Time.unscaledTime < nextCoffinLookupTime)
            {
                return false;
            }

            nextCoffinLookupTime = Time.unscaledTime + 1f;
            var downed = playerManagerService.GetAllPlayersExceptLocal().FirstOrDefault(p => p.Hp <= 0);
            var found = downed == null ? null : BotTargets.FindOwnerCoffin(downed.ConnectionId, spawnedObjectManagerService);
            if (found == null)
            {
                return false;
            }

            detourTarget = null;
            revivingId = downed.ConnectionId;
            coffin = found;
            coffinPosition = found.transform.position;
            State = BotState.Reviving;
            Plugin.Log.LogInfo($"[bot] {downed.Name} is down, heading to their grave.");
            DropTarget();
            return true;
        }

        /// <summary>Stands at the grave until they are alive.</summary>
        private void TickRevive(MyPlayer me)
        {
            RefreshOwner();
            var host = playerManagerService.GetPlayer(revivingId);
            if (host == null)
            {
                EndRevive();
                return;
            }

            if (host.Hp > 0)
            {
                Revives++;
                Plugin.Log.LogInfo("[bot] revived a teammate.");
                EndRevive();
                return;
            }

            if (coffin == null)
            {
                EndRevive();
                return;
            }

            SteerTo(me, coffinPosition, coffinPosition);
        }

        /// <summary>Ground under <paramref name="point"/> if near <paramref name="reference"/>'s height, else the reference.</summary>
        private static Vector3 GroundUnder(Vector3 point, Vector3 reference, float heightBand = 25f)
        {
            const float rayHeight = 80f;

            var origin = new Vector3(point.x, Mathf.Max(point.y, reference.y) + rayHeight, point.z);
            if (Physics.Raycast(origin, Vector3.down, out var hit, rayHeight * 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && Mathf.Abs(hit.point.y - reference.y) <= heightBand)
            {
                return hit.point + Vector3.up;
            }

            return reference;
        }

        private void EndRevive()
        {
            coffin = null;
            if (State == BotState.Reviving)
            {
                State = BotState.Following;
            }

            DropTarget();
        }

        private void SteerTo(MyPlayer me, Vector3 target, Vector3 owner)
        {
            var toTarget = target - me.transform.position;
            toTarget.y = 0f;
            var distance = toTarget.magnitude;

            BotInput.Move = distance < 1.5f
                ? Vector2.zero
                : BotSteering.ToInputAxes(toTarget, me.playerMovement.feet);

            CheckStuck(me, target, distance, owner);
        }

        /// <summary>Teleports to the host after <c>BotStuckSeconds</c> without beating the best distance by 1 unit.</summary>
        private void CheckStuck(MyPlayer me, Vector3 target, float distance, Vector3 owner)
        {
            var now = Time.time;
            if (!steerTarget.HasValue || distance < 1.5f)
            {
                steerTarget = target;
                bestTargetDistance = distance;
                lastProgressTime = now;
                return;
            }

            steerTarget = target;
            if (distance < bestTargetDistance - 1f)
            {
                bestTargetDistance = distance;
                lastProgressTime = now;
                return;
            }

            var stuckFor = now - lastProgressTime;
            if (stuckFor < ModConfig.BotStuckSeconds.Value)
            {
                return;
            }

            // OB-53: beside the owner only if there is ground there, else on the owner (never in a wall).
            var destination = GroundUnder(owner + new Vector3(2f, 0f, 0f), owner, 3f);
            if (destination == owner)
            {
                destination = owner + new Vector3(0f, 0.5f, 0f);
            }
            me.transform.position = destination;
            var rb = me.playerMovement.rb;
            if (rb != null)
            {
                rb.position = destination;
                rb.velocity = Vector3.zero;
            }

            Teleports++;
            Plugin.Log.LogInfo($"[bot] stuck {stuckFor:F0}s, teleported to {(owner == target ? "the target" : "owner")}.");
            DropTarget();
        }

        /// <summary>Switches to <see cref="BotState.Rewarding"/> when one of this copy's reward windows opens.</summary>
        private bool TryEnterRewarding()
        {
            if (BotRewards.ActiveWindow() == null)
            {
                return false;
            }

            stateBeforeReward = State;
            BotInput.CancelInteract();
            State = BotState.Rewarding;
            actedOnWindow = false;
            rewardStartTime = Time.unscaledTime;
            loggedRewardStall = false;
            BotInput.Move = Vector2.zero;
            BotRewards.OnWindowOpened();
            return true;
        }

        private void TickRewarding()
        {
            if (Configuration.ModConfig.PlayerName.Value == ChoicePrompt.SlowBot)
            {
                return;
            }

            var window = BotRewards.ActiveWindow();
            if (window == null)
            {
                if (actedOnWindow)
                {
                    RewardsPicked++;
                }

                State = stateBeforeReward;
                DropTarget();
                return;
            }

            if (Time.unscaledTime - rewardStartTime > REWARD_STALL_SECONDS)
            {
                if (!loggedRewardStall)
                {
                    loggedRewardStall = true;
                    Plugin.Log.LogWarning($"[bot] reward window {window.gameObject.name} still open after {REWARD_STALL_SECONDS:F0}s; taking or skipping.");
                }

                AutoPick.Take(window);
                actedOnWindow = true;
                return;
            }

            if (BotRewards.TryPick(window))
            {
                actedOnWindow = true;
            }
        }

        private void DropTarget()
        {
            steerTarget = null;
            bestTargetDistance = float.MaxValue;
            lastProgressTime = Time.time;
        }

        /// <summary>Readies up in the lobby panel and picks a random usable character, once a second.</summary>
        private void TickLobby()
        {
            if (Time.unscaledTime < nextLobbyActionTime)
            {
                return;
            }

            nextLobbyActionTime = Time.unscaledTime + 1f;

            if (TickLobbyExits() || TickSuggest() || (IsAutoHost && TickHostLobby()))
            {
                return;
            }

            var lobby = Modal.LobbyPanel.Current;
            if (lobby != null && !lobby.IsAway && lobbyViewService.IsInLobby && playerManagerService.GetLocalPlayer() != null)
            {
                if (!characterChosen)
                {
                    lobby.ChooseCharacter();
                }
                else if (!IsAutoHost && TickShowLobbyOptions(Time.unscaledTime))
                {
                    return;
                }
                else if (!IsAutoHost && !lobbyViewService.IsLocalPlayerReady)
                {
                    lobbyViewService.ToggleLocalReady();
                    Plugin.Log.LogInfo("[bot] ready.");
                    nextLobbyActionTime = Time.unscaledTime + 2f; // let the toggle round-trip before re-reading it
                }

                return;
            }

            var menu = Helpers.WindowCast.AsCharacterMenu(WindowManager.activeWindow);
            if (menu == null)
            {
                return;
            }

            if (!characterChosen)
            {
                characterChosen = PickRandomCharacter(menu);
                return;
            }

            // The confirm click may land before the menu accepts input; press it again a few times.
            if (confirmPresses < 5 && menu.b_confirm != null && menu.b_confirm.button != null)
            {
                confirmPresses++;
                menu.b_confirm.button.onClick.Invoke();
            }
        }

        /// <summary>Via the menu's handlers (VA <c>0x18054A290</c> / <c>0x180549C90</c>); an unusable character only shows a popup.</summary>
        private static int charactersPicked;

        private static bool PickRandomCharacter(CharacterMenu menu)
        {
            var buttons = menu.characterButtons;
            if (buttons == null || buttons.Count == 0)
            {
                return false;
            }

            var usable = new System.Collections.Generic.List<MyButtonCharacter>();
            var passives = new System.Collections.Generic.List<string>();
            foreach (var button in buttons)
            {
                if (button != null && button.canUseCharacter)
                {
                    usable.Add(button);
                }

                var data = button != null ? button.characterData : null;
                if (data != null)
                {
                    passives.Add($"{data.eCharacter}={(data.passive != null ? data.passive.ePassive.ToString() : "?")}{(button.canUseCharacter ? "" : " (locked)")}");
                }
            }

            // So a test can pick a character for its passive (TestCharacter).
            Plugin.Log.LogInfo($"[bot] characters: {string.Join(", ", passives)}.");

            if (usable.Count == 0)
            {
                return false;
            }

            var pick = usable[Random.Range(0, usable.Count)];
            var list = (Configuration.ModConfig.TestCharacter?.Value ?? "").Split(',');
            var wanted = list[charactersPicked++ % list.Length];
            if (!string.IsNullOrWhiteSpace(wanted))
            {
                foreach (var button in buttons)
                {
                    if (button.characterData != null
                        && string.Equals(button.characterData.eCharacter.ToString(), wanted.Trim(), System.StringComparison.OrdinalIgnoreCase))
                    {
                        button.canUseCharacter = true; // the test copy may not have it yet; nothing is saved
                        pick = button;
                        break;
                    }
                }
            }
            menu.OnSelectCharacter(pick);
            // The menu keeps the old choice when the new one is locked in this copy's save.
            CharacterMenu.selectedCharacter = pick.characterData.eCharacter;
            menu.OnConfirmCharacter(pick);
            Plugin.Log.LogInfo($"[bot] picked {CharacterMenu.selectedCharacter}, wanted {wanted.Trim()}.");
            return true;
        }

        private void LogStatus()
        {
            var now = Time.unscaledTime;
            if (now - lastStatusTime < Tunables.DIAGNOSTIC_REPORT_INTERVAL_SECONDS)
            {
                return;
            }

            lastStatusTime = now;
            var distance = "-";
            var me = GameManager.Instance?.player;
            if (OwnerPosition.HasValue && me != null)
            {
                distance = Vector3.Distance(OwnerPosition.Value, me.transform.position).ToString("F0");
            }

            Plugin.Log.LogInfo(
                $"[bot] {State}; owner {distance}u; rewards {RewardsPicked}, used {InteractablesUsed}, " +
                $"revives {Revives}, teleports {Teleports}; bar {Object.FindObjectOfType<HealthUI>()?.t_hp?.text}, hp {me?.inventory?.playerHealth?.hp}/{me?.inventory?.playerHealth?.maxHp}.");
        }
    }
}
#endif
