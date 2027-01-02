using Assets.Scripts.Inventory__Items__Pickups.Interactables;
using Assets.Scripts.UI.InGame.Levelup;
using Assets.Scripts.UI.InGame.Rewards;
using Assets.Scripts.Utility;
using Coffee.UIExtensions;
using HarmonyLib;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Modal;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using UnityEngine;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(EncounterWindows))]
    internal static class EncounterWindowPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly ILobbySettingsService lobbySettingsService = Plugin.Services.GetService<ILobbySettingsService>();
        private static readonly IEncounterService encounterService = Plugin.Services.GetService<IEncounterService>();

        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();

        /// <summary>When everyone started choosing, and when this window opened. Unscaled: the game is paused.</summary>
        private static float roundStartedAt = -1f;
        private static float windowOpenedAt;
        private static float windowClosedAt = -999f;
        private static float nextAutoPickTime;

        private static float heardAt = -999f;
        private static int heardSecond;

        /// <summary>Rewards at the head of the queue whose round went on without this player: they were down, in a shop, or still
        /// catching up. Chosen alone, while the game goes on.</summary>
        private static int owed;

        /// <summary>The open window is a shop: leaving it buys nothing.</summary>
        private static bool isShop;

        /// <summary>Choosing alone what came while this player was down: the game stands still for everyone until it is done, see TeamBreak.</summary>
        internal static bool IsCatchingUp { get; private set; }

        private static float catchUpStartedAt;

        private static void UpdateCatchingUp(EncounterWindows windows)
        {
            var hasWindow = windows.encounterInProgress && encounterService.IsPersonal && !isShop;
            var isNext = IsCatchingUp && !windows.encounterInProgress && owed > 0 && windows.rewardQueue.Count > 0;
            var now = Time.unscaledTime;
            var isOn = (hasWindow || isNext) && !isOnOwnTime && !lobbySettingsService.NeverPause && !GameManager.Instance.player.IsDead();
            if (isOn && !IsCatchingUp)
            {
                catchUpStartedAt = now;
            }

            // Whatever goes wrong with a window, and however much there is to choose, it must not hold everybody forever.
            isOnOwnTime |= isOn && now >= catchUpStartedAt + lobbySettingsService.ChoiceSeconds + 15f;
            IsCatchingUp = isOn && !isOnOwnTime;
        }

        /// <summary>
        /// The team no longer stops for what this player still has to choose: they were /afk or took too long.
        /// They open it themselves, like whoever is down.
        /// </summary>
        private static bool isOnOwnTime;

        /// <summary>Leaves the window that is open, to go /afk. Its reward waits.</summary>
        internal static void PutAway()
        {
            var windows = UiManager.Instance == null ? null : UiManager.Instance.encounterWindows;
            if (windows == null || !windows.encounterInProgress)
            {
                return;
            }

            if (encounterService.IsPersonal)
            {
                LeavePersonalWindow();
            }
            else if (encounterService.IsSharedRound && !encounterService.IsWaiting)
            {
                CloseWindow(windows);
                PutFirst(windows, open);
                owed = windows.rewardQueue.Count;
            }
        }

        /// <summary>They also reach whoever is down or busy, as something to choose.</summary>
        private static void TakeInstantChests(EncounterWindows windows)
        {
            if (!lobbySettingsService.SkipsChestAnimation() || windows.rewardQueue.Count == 0)
            {
                return;
            }

            var queue = windows.rewardQueue;
            var stillOwed = owed;
            for (int i = 0, count = queue.Count; i < count; i++)
            {
                var reward = queue.Dequeue();
                if (!IsChest(reward))
                {
                    queue.Enqueue(reward);
                    continue;
                }

                stillOwed -= i < owed ? 1 : 0;
                ChestUtility.OpenChestNoAnimation(ChestUtility.EncounterToChestType(reward));
            }

            owed = stillOwed;
        }

        /// <summary>Later windows of a round that has used up its time.</summary>
        private const float LastChanceSeconds = 6f;

        private const float GiveUpSeconds = 5f;
        private const float WarnSeconds = 10f;

        /// <summary>
        /// Late in a run a team levels up every few seconds, and every level stops everyone. So between two stops there is always some
        /// time to play, more of it the higher the level; what comes in meanwhile is chosen in one go. Only level-ups wait: a chest
        /// or a shrine answers a button at once, and takes the waiting level-ups along.
        /// </summary>
        private static float breatheUntil;

        private const float BreatherSeconds = 5f;
        private const float BreatherSecondsPerLevel = 0.15f;
        private const float LongestBreatherSeconds = 20f;
        private const float SwarmBreatherSeconds = 30f;

        /// <summary>
        /// Nobody at the keyboard: one round ran out of time without them. Until they touch something the team waits only a moment for
        /// them, or every level-up would cost everyone the whole time.
        /// </summary>
        internal static bool IsAway { get; private set; }

        private static Vector3 mouseWas;

        private static void NoticeReturn()
        {
            // The game itself moves the cursor when a window opens or closes, which must not count.
            var mouse = Input.mousePosition;
            var hasMoved = mouse != mouseWas && UiManager.Instance.encounterWindows.encounterInProgress && Time.unscaledTime > windowOpenedAt + 1f;
            if (IsAway && (Afk.IsAnyKeyHeld() || hasMoved || MyInputManager.GetPlayer().GetAnyButton()
                || Mathf.Abs(MyInputManager.GetAxis(MyInputManager.MoveHorizontal)) > 0.5f))
            {
                IsAway = false;
                Banner.Clear(); // the countdown
            }

            mouseWas = mouse;
        }

        /// <summary>Everyone chose. On every machine at the same moment, dead or alive, so that all of them wait equally long for the next.</summary>
        internal static void RoundOver()
        {
            PauseUiPatches.WaitingOver();
            ShowParticles();
            TeamBreak.RoundOver();
            isHeld = false;
            roundStartedAt = -1f;
            owed = UiManager.Instance.encounterWindows.rewardQueue.Count;
            Breathe();
        }

        /// <summary>Switched off while this player waits. They have to come back, or chests have no sparkles after the first round.</summary>
        private static readonly System.Collections.Generic.List<UIParticleRenderer> hiddenParticles = [];

        private static void ShowParticles()
        {
            foreach (var particles in hiddenParticles)
            {
                if (particles != null)
                {
                    particles.enabled = true;
                }
            }

            hiddenParticles.Clear();
        }

        private static void Breathe() => breatheUntil = GameManager.Instance == null || GameManager.Instance.player == null ? 0f : Time.time
            + (FinalSwarm.IsOn && !playerManagerService.IsAlone ? SwarmBreatherSeconds : Mathf.Min(BreatherSeconds + (BreatherSecondsPerLevel * GameManager.Instance.player.inventory.playerXp.level), LongestBreatherSeconds));

        private static bool IsTeamBreathing() => Time.time < breatheUntil && !playerManagerService.IsAlone && !lobbySettingsService.NeverPause;

        private static bool IsBreathing() => IsTeamBreathing() && roundStartedAt < 0f && owed == 0
            && UiManager.Instance.encounterWindows.rewardQueue is { Count: > 0 } queue
            && (queue.Peek() == EEncounter.Levelup || (hasJustArrived && queue.Peek() is not (EEncounter.ShadyGuy or EEncounter.Microwave)));

        /// <summary>
        /// Rewards that stop nobody are opened when their player wants them: if the lobby never pauses, and <see cref="isOnOwnTime"/>.
        /// </summary>
        private static bool IsOnDemand => (isOnOwnTime || lobbySettingsService.NeverPause) && !playerManagerService.IsAlone;

        /// <summary>
        /// Whoever is down chooses like everyone else, while the game stands still for all of them. What they missed waits for the next
        /// time, or until they are up: in a window of their own they would choose while their teammate is being chased.
        /// </summary>
        private static bool MayChooseDown => !IsOver() && (owed == 0 || lobbySettingsService.NeverPause || playerManagerService.IsAlone);

        /// <summary>Asked for: the next one opens, and with <see cref="takesAll"/> the ones behind it too.</summary>
        private static bool isWanted, takesAll;

        /// <summary>
        /// How long this player still cannot be hurt over a choice that stops nobody. It comes back while they fight: a window must not cost
        /// a life, and must not be a place to hide.
        /// </summary>
        private static float shield = ShieldSeconds;

        private const float ShieldSeconds = 10f;
        private const float ShieldPerSecond = 1f / 3f;

        private static float shieldAt;
        private static bool isShielded;

        private static void SettleShield()
        {
            var passed = Time.time - shieldAt;
            shield = Mathf.Clamp(shield + (isShielded ? -passed : passed * ShieldPerSecond), 0f, ShieldSeconds);
            shieldAt = Time.time;
        }

        private static bool MayOpen(EncounterWindows windows)
        {
            var player = GameManager.Instance.player;
            var isDown = player.IsDead();
            if (windows.rewardQueue.Count == 0 || RunReturn.IsReturning || Afk.IsOn || (TeamBreak.IsOn && !IsCatchingUp)
                || (isDown ? !MayChooseDown : !player.playerInput.CanInput()) || IsBreathing())
            {
                return false;
            }

            return !IsOnDemand || isWanted || windows.rewardQueue.Peek() is EEncounter.ShadyGuy or EEncounter.Microwave;
        }

        /// <summary>A last stand, or the end: no time to choose.</summary>
        private static bool IsOver() => Scripts.Interactables.InteractableReviver.LastStandLeft > 0f || GameManager.Instance.isGameOver;

        /// <summary>On a new stage everyone first sees where they are. Then all choose at once what they brought along.</summary>
        private const float ArrivalSeconds = 4f;

        private static bool isOnTheWay;
        private static bool hasJustArrived;

        internal static void Reset()
        {
            breatheUntil = 0f;
            roundStartedAt = -1f;
            IsAway = isWanted = takesAll = isShielded = isOnOwnTime = isHeld = false;
            shield = ShieldSeconds;
            shieldAt = Time.time;
            owed = 0;
            IsCatchingUp = false;
            carried.Clear();
            isOnTheWay = hasJustArrived = false;
            announcement = null;
            hiddenParticles.Clear();
        }

        /// <summary>
        /// The run is lost. Everything here stops with it, so a window that is still open would stay, and whatever is picked in it would
        /// hold up the end screen. Once the state says that the run has ended, no window opens any more.
        /// </summary>
        internal static void RunOver()
        {
#if DEBUG
            if (System.Environment.GetEnvironmentVariable("TB_NOGUARD") == "1")
            {
                return;
            }
#endif
            try
            {
                var windows = UiManager.Instance == null ? null : UiManager.Instance.encounterWindows;
                if (windows != null)
                {
                    Plugin.Log.LogInfo($"[rewards] The run is over: window open {windows.encounterInProgress}, {windows.rewardQueue.Count} waiting, game paused {MyTime.paused}.");
                    PauseUiPatches.Leave();
                    windows.rewardQueue = new Il2CppSystem.Collections.Generic.Queue<EEncounter>();
                    if (windows.encounterInProgress)
                    {
                        CloseWindow(windows);
                    }
                }

                ShowParticles();
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning($"[rewards] a window stayed open at the end of the run: {ex}"); // the end screen has to come anyway
            }

            encounterService.ClearClosedEncounters();
            EncounterInputGrace.Reset();
            Reset();
            Banner.Clear();
        }

        private static bool IsChest(EEncounter encounter) =>
            encounter is EEncounter.ChestNormal or EEncounter.ChestFree or EEncounter.ChestEvil or EEncounter.ChestFreeCrypt or EEncounter.ChestGhost;

        /// <summary>Why everyone is about to stop; shown over the window it opens here, clear of its buttons.</summary>
        private static Banner.Message announcement;

        /// <param name="what">"opened a chest"</param>
        internal static void Announce(uint player, string what)
        {
            var name = playerManagerService.GetPlayer(player)?.Name;
            // Without a window (instant chests) nothing stops, and nothing would take the text away again.
            var hasWindow = what != "opened a chest" || !lobbySettingsService.SkipsChestAnimation();
            announcement = hasWindow && !string.IsNullOrEmpty(name) ? new Banner.Message { Title = $"{name} {what}", Colour = MenuKit.Yellow, Players = [player] } : null;
        }

        private static EEncounter open;

        /// <summary>The open window is a reward and not a shop.</summary>
        internal static bool IsPicking => !isShop;

        /// <summary>Rewards somebody still has to choose when the team leaves; the windows, and the queue in them, belong to the stage.</summary>
        private static readonly System.Collections.Generic.List<EEncounter> carried = [];

        internal static void BeforeNextLevel()
        {
            var windows = UiManager.Instance == null ? null : UiManager.Instance.encounterWindows;
            if (windows == null)
            {
                return;
            }

            isOnTheWay = true;
            Banner.Clear(); // who is choosing
            if (windows.encounterInProgress && !isShop && (!encounterService.IsWaiting || encounterService.IsPersonal)) // else it is chosen already
            {
                carried.Add(open);
            }

            while (windows.rewardQueue.Count > 0)
            {
                var reward = windows.rewardQueue.Dequeue();
                if (reward is not (EEncounter.ShadyGuy or EEncounter.Microwave))
                {
                    carried.Add(reward);
                }
            }

            try
            {
                PauseUiPatches.Leave();
                if (windows.encounterInProgress)
                {
                    CloseWindow(windows);
                }

                if (MyTime.paused)
                {
                    MyTime.Unpause();
                }
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning($"[rewards] a window stayed open on the way out: {ex}"); // the team has to get to the next stage anyway
            }

            roundStartedAt = -1f;
            owed = 0;
            IsCatchingUp = false;
            announcement = null;
            isWanted = takesAll = isShielded = isHeld = false;
            if (carried.Count > 0)
            {
                Plugin.Log.LogInfo($"[rewards] {carried.Count} taken along to the next stage.");
            }
        }

        /// <summary>The game goes on around it, so its player can die in it. Left open it would block every later reward; one that was not chosen waits again.</summary>
        internal static void LeavePersonalWindow()
        {
            var windows = UiManager.Instance == null ? null : UiManager.Instance.encounterWindows;
            if (windows == null || !windows.encounterInProgress || !encounterService.IsPersonal)
            {
                return;
            }

            CloseWindow(windows);
            isWanted = takesAll = false;
            if (!isShop)
            {
                PutFirst(windows, open);
                owed++;
            }
        }

        private static void PutFirst(EncounterWindows windows, EEncounter reward)
        {
            var queue = new Il2CppSystem.Collections.Generic.Queue<EEncounter>();
            queue.Enqueue(reward);
            while (windows.rewardQueue.Count > 0)
            {
                queue.Enqueue(windows.rewardQueue.Dequeue());
            }

            windows.rewardQueue = queue;
        }

        internal static void CloseWindow(EncounterWindows windows)
        {
            // With rewards waiting the game would open the next one.
            var waiting = windows.rewardQueue;
            windows.rewardQueue = new Il2CppSystem.Collections.Generic.Queue<EEncounter>();
            try
            {
                windows.RewardFinished();
            }
            finally
            {
                windows.rewardQueue = waiting;
            }
        }

        /// <summary>Only once the player can move: popping mid level change modifies the queue while iterating.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(EncounterWindows.PopReward))]
        public static bool PopReward_Prefix(EncounterWindows __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return !synchronizationService.IsLoadingNextLevel() && !synchronizationService.HasRunEnded();
            }

            if (!MayOpen(__instance))
            {
                return false;
            }

            open = __instance.rewardQueue.Peek();
            isShop = open is EEncounter.ShadyGuy or EEncounter.Microwave;
            encounterService.IsPersonal = owed > 0 || isShop || lobbySettingsService.NeverPause;
            owed = isShop ? owed : Mathf.Max(0, owed - 1);

            ClosePauseMenu();

            // The game opens nothing for the dead, and a player who is down is dead to it. Alive for this one call.
            var health = GameManager.Instance.player.inventory.playerHealth;
            if (health.hp <= 0)
            {
                health.hp = 1;
                isHealthLent = true;
            }

            return true;
        }

        private static bool isHealthLent;

        /// <summary>OB-64: a reward under the pause menu softlocks (<c>WindowOpened</c> 0x18039EAB0, <c>PauseUi.CanPause</c>
        /// 0x180556830), so close the menu first. Its unpause is harmless: the reward pauses after.</summary>
        private static void ClosePauseMenu()
        {
            var pause = UiManager.Instance == null ? null : UiManager.Instance.pause;
            if (pause == null || !pause.IsPaused())
            {
                return;
            }

            if (pause.current != pause.main)
            {
                pause.GoToMain(); // or it opens on that page the next time
            }

            pause.gameObject.SetActive(false);
            Plugin.Log.LogInfo("[pause-menu] Closed the pause menu: a reward window is opening (OB-64).");
        }

        /// <summary>Queues an encounter while one is in progress; popped later in LateUpdate.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(EncounterWindows.AddEncounter))]
        public static bool AddEncounter_Prefix(EncounterWindows __instance, EEncounter rewardWindowType)
        {
            var isForMe = rewardWindowType is EEncounter.ShadyGuy or EEncounter.Microwave;
            if (synchronizationService.IsLoadingNextLevel())
            {
                // A last level-up on the way out. The game would open it in the middle of the journey.
                if (!isForMe)
                {
                    carried.Add(rewardWindowType);
                }

                return false;
            }

            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return !synchronizationService.HasRunEnded();
            }

            if (rewardWindowType != EEncounter.Levelup && !isForMe)
            {
                breatheUntil = 0f; // it reaches everybody, so everybody stops now
            }

            // Their own chest or shrine answers at once. What a teammate opened comes in the middle of something.
            var isDown = GameManager.Instance.player.IsDead();
            var isMine = rewardWindowType != EEncounter.Levelup && !isDown && IsOnDemand && Plugin.CAN_SEND_MESSAGES;
            isWanted |= isMine && !isForMe;
            if ((isForMe || isMine) && __instance.rewardQueue.Count > 0 && !__instance.encounterInProgress)
            {
                PutFirst(__instance, rewardWindowType); // ahead of what waits
                return false;
            }

            if (__instance.encounterInProgress || encounterService.IsWaiting || isDown)
            {
                __instance.rewardQueue.Enqueue(rewardWindowType);
                return false;
            }

            return true;
        }

        /// <summary>A finalizer: also when opening the window failed, or the time limit would never start.</summary>
        [HarmonyFinalizer]
        [HarmonyPatch(nameof(EncounterWindows.PopReward))]
        public static void PopReward_Finalizer(bool __runOriginal)
        {
            if (isHealthLent)
            {
                isHealthLent = false;
                GameManager.Instance.player.inventory.playerHealth.hp = 0;
            }

            if (!__runOriginal || !synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            windowOpenedAt = Time.unscaledTime;
            Plugin.Log.LogDebug($"[round] {System.DateTime.Now:HH:mm:ss} opened {open}, {UiManager.Instance.encounterWindows.rewardQueue.Count} more; a level-up would wait {Mathf.Max(0f, breatheUntil - Time.time):F0} s.");

            // The last round's wait may have hidden this window (RewardFinished_Prefix). A personal one too: left hidden, it
            // counts as open forever and no reward ever comes again.
            UiManager.Instance.encounterWindows?.activeEncounterWindow?.gameObject.SetActive(true);

            // Opening a chest commits to nothing; it is guarded once its item is out. The second window of a round surprises nobody.
            if (!IsChest(open))
            {
                EncounterInputGrace.Arm(windowOpenedAt - windowClosedAt > 1.5f ? 1f : 0.4f, isNewWindow: true);
            }

            if (encounterService.IsSharedRound)
            {
                if (roundStartedAt < 0f)
                {
                    roundStartedAt = windowOpenedAt;
                }

                // A level-up can come first in the queue; it needs no explanation.
                if (announcement != null && open != EEncounter.Levelup)
                {
                    Banner.Show("why", announcement);
                    announcement = null;
                }

                return;
            }

            announcement = null;

            // Nobody else is left: windows pause again, as in the game itself.
            if (playerManagerService.IsAlone)
            {
                return;
            }

            UpdateCatchingUp(UiManager.Instance.encounterWindows);
            if (IsCatchingUp)
            {
                // It does not run out while the game stands still, so this is for the moment after.
                Protection.Start(AfterPersonalWindowSeconds);
                return;
            }

            // Paused only while the others are choosing.
            if (roundStartedAt < 0f && !encounterService.IsWaiting)
            {
                MyTime.Unpause();
            }

            if (GameManager.Instance.player.IsDead())
            {
                return;
            }

            // The fight goes on around a window only this player has, so it must not cost them their life. Not without end:
            // an open shop is no place to sit out a boss.
            if (isShop && !FinalSwarm.IsOn)
            {
                Protection.Start(lobbySettingsService.ChoiceSeconds, windowOpen: true);
                return;
            }

            SettleShield();
            isShielded = true;
            Protection.Start(shield, windowOpen: true, ShieldSeconds);
        }

        /// <summary>To see what is going on and get out of the crowd.</summary>
        private const float AfterPersonalWindowSeconds = 2.5f;

        /// <summary>Everyone's game starts again at once, which some were not looking at. Too short to be announced.</summary>
        private const float AfterRoundSeconds = 1f;

        /// <summary>Pops a reward deferred by PopReward_Prefix once the player can move, and keeps a round from dragging on.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(EncounterWindows.LateUpdate))]
        public static void LateUpdate_Prefix(EncounterWindows __instance)
        {
            EncounterInputGrace.Tick();
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            NoticeReturn();
            Afk.Tick();
            PauseUiPatches.TickMap();
            synchronizationService.ApplyHeldBack();

            // First: a stuck peer is paused or dead, so the early returns below would skip it.
            if (encounterService.HasWaitedTooLong())
            {
                synchronizationService.ForceCloseEncounter(
                    $"no release after {encounterService.WaitFailsafeSeconds:F0}s");
                return;
            }

            UpdateCatchingUp(__instance);
            if (TeamBreak.IsOn)
            {
                // Time.time runs on while the game stands still. Used up in here, a level-up would close the menu and end the break.
                breatheUntil += Time.deltaTime;
                encounterService.SkipWaiting(Time.unscaledDeltaTime);
                if (!IsCatchingUp)
                {
                    roundStartedAt += roundStartedAt < 0f ? 0f : Time.unscaledDeltaTime;
                    return;
                }
            }

            AnnounceLevelUp();
            if (encounterService.IsWaiting && MyTime.paused)
            {
                ShowWaiting();
            }

            hasJustArrived &= Time.time < breatheUntil;
            if (isOnTheWay && !__instance.encounterInProgress && !encounterService.IsWaiting && GameManager.Instance.player.playerInput.CanInput())
            {
                isOnTheWay = false;
                hasJustArrived = true;
                breatheUntil = Time.time + ArrivalSeconds;

                // For the whole team at once: most of the time everybody brings the same level-up along, and one after the other the
                // game stood still twice.
                foreach (var reward in carried)
                {
                    __instance.rewardQueue.Enqueue(reward);
                }

                carried.Clear();
            }

            TakeInstantChests(__instance); // first: nobody has to choose them
            var isDead = GameManager.Instance.player.IsDead();
            KeepUpWithTeam(__instance, isDead);
            if (isDead && IsOver())
            {
                LeavePersonalWindow();
            }

            if (ChoicePrompt.Tick(IsOnDemand && (!isDead || MayChooseDown) ? __instance.rewardQueue : null, isDead))
            {
                isWanted = takesAll = true;
            }

            if (__instance.encounterInProgress)
            {
                if (IsCatchingUp)
                {
                    LimitChoiceTime(__instance, catchUpStartedAt);
                }
                else if (!encounterService.IsWaiting && roundStartedAt >= 0f)
                {
                    LimitChoiceTime(__instance, roundStartedAt);
                }

                return;
            }

            if (MayOpen(__instance))
            {
                __instance.PopReward();
            }
        }

        private const string LevelUp = "level up";

        /// <summary>Without it a level-up that waits for the breather looks like one that came late. Any other text goes first.</summary>
        private static void AnnounceLevelUp()
        {
            if (!IsBreathing() || MyTime.paused || GameManager.Instance.player.IsDead())
            {
                Banner.Clear(LevelUp);
            }
            else if (Banner.Shown is null or LevelUp)
            {
                Banner.Show(LevelUp, new Banner.Message
                {
                    Title = hasJustArrived ? "Rewards!" : "Level up!",
                    Colour = MenuKit.Yellow,
                    Detail = $"You choose in {Mathf.CeilToInt(breatheUntil - Time.time)}",
                    At = Banner.Place.Low,
                });
            }
        }

        /// <summary>The game stands still because of a round.</summary>
        private static bool isHeld;

        /// <summary>Long enough for a reward that is still on its way.</summary>
        private const float AnswerSeconds = 1.5f;

        /// <summary>
        /// A shrine gives its reward a moment after it is full, and that moment passes in game time. Word that a teammate is choosing can
        /// be here first. Stopping at once would also stop this player's own reward: they would stand there with nothing to choose.
        /// </summary>
        private const float HeadStartSeconds = 0.5f;

        /// <summary>
        /// Nobody waits for a player who is in a shop or catching up, nor for one whose game knows of nothing to choose: the team
        /// chooses, and this player's share waits for them. And the game stands still exactly as long as somebody is choosing, here as
        /// on their machine: the host's enemies would go on hunting a guest who cannot move.
        /// </summary>
        private static void KeepUpWithTeam(EncounterWindows windows, bool isDead)
        {
            var waiting = windows.rewardQueue.Count;
            owed = Mathf.Min(owed, waiting);
            if (lobbySettingsService.NeverPause)
            {
                owed = 0;
                isOnOwnTime = false;
                return;
            }

            // The breathers are not equally long everywhere, so the first window of a round counts for all.
            var chosenFor = encounterService.IsWaiting ? -1f : Mathf.Max(encounterService.AwaitedSeconds, TeamBreak.RoundSeconds);
            var isAwaited = chosenFor >= 0f;
            if (isAwaited)
            {
                breatheUntil = 0f;
            }

            var isLost = isDead && IsOver(); // a last stand
            if ((FinalSwarm.IsOn || isDead) && !isLost && !Afk.IsOn && !windows.encounterInProgress && (waiting > owed || isAwaited) && !IsTeamBreathing())
            {
                owed = 0; // the team stops anyway, so this player chooses the old ones along with the new one
            }

            isOnOwnTime = Afk.IsOn
                || (isOnOwnTime && (owed > 0 || (windows.encounterInProgress && encounterService.IsPersonal)));

            if (encounterService.IsWaiting)
            {
                owed = waiting; // this round is over for this player
            }
            else
            {
                var isBusy = isLost || Afk.IsOn || owed > 0 || (windows.encounterInProgress && encounterService.IsPersonal);
                if (isBusy)
                {
                    if ((isAwaited || waiting > owed || roundStartedAt >= 0f) && !IsTeamBreathing())
                    {
                        LeaveForLater();
                    }
                }
                else if (chosenFor > AnswerSeconds && !windows.encounterInProgress && waiting == 0 && carried.Count == 0)
                {
                    Plugin.Log.LogWarning("[rewards] The team waits for a choice that never came here; answered without one.");
                    LeaveForLater();
                }
            }

            // Closing the pause menu, or the end of a team break, also ends the pause of a round.
            var isOnItsWay =
#if DEBUG
                System.Environment.GetEnvironmentVariable("TB_NOGUARD") != "1" &&
#endif
                isAwaited && !encounterService.IsWaiting && chosenFor < HeadStartSeconds && !windows.encounterInProgress && waiting == 0 && !isLost && !Afk.IsOn;
            if (encounterService.IsWaiting || (isAwaited && !isOnItsWay) || (windows.encounterInProgress && encounterService.IsSharedRound))
            {
                isHeld = true;
                if (!MyTime.paused)
                {
                    MyTime.Pause();
                }
            }
            else if (isHeld && !isOnItsWay)
            {
                isHeld = false;
                if (MyTime.paused && !TeamBreak.IsOn && !windows.encounterInProgress && !UiManager.Instance.pause.IsPaused())
                {
                    MyTime.Unpause(); // whoever was choosing has left, and there is no round to end
                }
            }
        }

        /// <summary>The others are choosing now; this player chooses alone, as soon as they can.</summary>
        private static void LeaveForLater()
        {
            owed = UiManager.Instance.encounterWindows.rewardQueue.Count;
            roundStartedAt = -1f;
            MyTime.Pause();
            synchronizationService.RewardFinished();
            if (encounterService.IsWaiting) // it may have ended the round
            {
                ShowWaiting();
            }
        }

        /// <summary>Everything that is there to pick, on this player's own time.</summary>
        internal static void OweEverything()
        {
            owed = UiManager.Instance.encounterWindows.rewardQueue.Count;
            isOnOwnTime = true;
        }

        /// <summary>The whole team is choosing.</summary>
        internal static bool IsInRound => encounterService.IsUnderWay || (UiManager.Instance.encounterWindows.encounterInProgress && encounterService.IsSharedRound);

        /// <summary>What this player has yet to choose, with the window that is open. Not the shops, those stay where they are.</summary>
        internal static System.Collections.Generic.List<int> Pending()
        {
            var windows = UiManager.Instance.encounterWindows;
            var pending = new System.Collections.Generic.List<int>();
            if (windows.encounterInProgress && !isShop && !(encounterService.IsSharedRound && encounterService.IsWaiting))
            {
                pending.Add((int)open);
            }

            var queue = windows.rewardQueue;
            for (int i = 0, count = queue.Count; i < count; i++)
            {
                var reward = queue.Dequeue();
                queue.Enqueue(reward);
                if (reward is not (EEncounter.ShadyGuy or EEncounter.Microwave))
                {
                    pending.Add((int)reward);
                }
            }

            return pending;
        }

        /// <summary>A reward that holds up nobody.</summary>
        internal static void Owe(EEncounter reward)
        {
            UiManager.Instance.encounterWindows.rewardQueue.Enqueue(reward);
            owed++;
        }

        /// <summary>One slow player must not stop everyone: when the time is up, the first option is taken, so no reward is lost.</summary>
        private static void LimitChoiceTime(EncounterWindows windows, float startedAt)
        {
            if (playerManagerService.IsAlone)
            {
                return;
            }

            var now = Time.unscaledTime;
            var deadline = Mathf.Max(IsAway ? 0f : startedAt + lobbySettingsService.ChoiceSeconds, windowOpenedAt + LastChanceSeconds);
            var left = deadline - now;
            if (left > WarnSeconds)
            {
                return;
            }

            if (left > 0f)
            {
                // Heard also by someone who looks away: once when the countdown starts, and through the last seconds.
                var second = Mathf.CeilToInt(left);
                if (second != heardSecond && (now - heardAt > WarnSeconds || second <= 5))
                {
                    heardAt = now;
                    MenuKit.PlaySelectSfx();
                }

                heardSecond = second;
                Banner.Show("hurry", new Banner.Message
                {
                    Title = "Your team is waiting!",
                    Colour = second <= 5 ? MenuKit.Red : MenuKit.Orange,
                    Detail = $"The first option gets picked in {second}",
                    TimeLeft = left / WarnSeconds,
                });
                if (now >= nextAutoPickTime)
                {
                    nextAutoPickTime = now + 0.5f;
                    AutoPick.OpenChest(windows.activeEncounterWindow);
                }

                return;
            }

            if (now >= nextAutoPickTime)
            {
                nextAutoPickTime = now + 0.5f;
                var window = windows.activeEncounterWindow;
                Plugin.Log.LogInfo($"[round] {open} ran out of time, open for {now - windowOpenedAt:F0} s: the first option. Shown {window != null && window.gameObject.activeInHierarchy}, "
                    + $"answers {window?.GetComponent<CanvasGroup>()?.interactable}, focus {WindowManager.activeWindow?.name}, cursor {Cursor.lockState}, player there {!IsAway}.");
                IsAway = true;
                // A window that broke has nothing to pick, and must not hold everybody forever.
                if (left < -GiveUpSeconds)
                {
                    windows.RewardFinished();
                }
                else
                {
                    AutoPick.Take(windows.activeEncounterWindow);
                }
            }
        }

        /// <summary>With a bar that moves, for as long as they can take: to somebody who watches a teammate, a game that stands still looks broken.</summary>
        private static void ShowWaiting()
        {
            var windows = UiManager.Instance.encounterWindows;
            if (windows.encounterInProgress && encounterService.IsPersonal)
            {
                return; // they have something better to do
            }

            Banner.Show("waiting", Banner.Choosing(encounterService.WaitingFor, encounterService.WaitedSeconds, onlyWhilePaused: true));
        }

        /// <summary>Reports the end of a reward to the shared-experience barrier.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(EncounterWindows.RewardFinished))]
        public static bool RewardFinished_Prefix(EncounterWindows __instance, out Il2CppSystem.Collections.Generic.Queue<EEncounter> __state)
        {
            __state = null;
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            Banner.Clear();
            Protection.WindowClosed(FinalSwarm.IsOn ? 0.5f : AfterPersonalWindowSeconds);
            windowClosedAt = Time.unscaledTime;
            TakeInstantChests(__instance); // before the game looks whether there is another window to open

            if (!encounterService.IsSharedRound)
            {
                SettleShield();
                isShielded = false;
                isWanted = takesAll = takesAll && __instance.rewardQueue.Count > 0 && (shield > 0f || GameManager.Instance.player.IsDead());

                // The next one comes later. Seeing it, the game would try to open it now and stay stuck.
                if (__instance.rewardQueue.Count > 0 && !MayOpen(__instance))
                {
                    __state = __instance.rewardQueue;
                    __instance.rewardQueue = new Il2CppSystem.Collections.Generic.Queue<EEncounter>();
                }

                return true;
            }

            if (__instance.rewardQueue.Count > 0) //Keep popping reward until queue is empty
            {
                return true;
            }

            if (encounterService.IsClosable())
            {
                encounterService.ClearClosedEncounters();
                if (!GameManager.Instance.player.IsDead())
                {
                    Protection.Start(AfterRoundSeconds);
                }

                return true;
            }

            synchronizationService.RewardFinished();

            // Reporting can release the round synchronously (re-entrant); then skip the "waiting" UI.
            if (!encounterService.IsWaiting)
            {
                return false;
            }

            var ui = UiManager.Instance;
            ui.encounterWindows?.activeEncounterWindow?.gameObject.SetActive(false);

            foreach (var particles in Il2CppFindHelper.RuntimeGetComponentsInChildren<UIParticleRenderer>(ui))
            {
                if (particles.enabled)
                {
                    particles.enabled = false;
                    hiddenParticles.Add(particles);
                }
            }

            return false;
        }

        [HarmonyFinalizer]
        [HarmonyPatch(nameof(EncounterWindows.RewardFinished))]
        public static void RewardFinished_Finalizer(EncounterWindows __instance, Il2CppSystem.Collections.Generic.Queue<EEncounter> __state)
        {
            if (__state != null)
            {
                __instance.rewardQueue = __state;
            }

            // Done, but the others are still choosing.
            if (synchronizationService.HasNetplaySessionStarted() && encounterService.IsWaiting)
            {
                MyTime.Pause();
                ShowWaiting();
            }
        }
    }
}
