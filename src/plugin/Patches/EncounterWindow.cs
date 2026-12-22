using Assets.Scripts.UI.InGame.Levelup;
using Assets.Scripts.UI.InGame.Rewards;
using Assets.Scripts.Utility;
using Coffee.UIExtensions;
using HarmonyLib;
using TeamBonk.Helpers;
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
        private static float nextAutoPickTime;

        /// <summary>Rewards at the head of the queue that were earned while dead; their round is long over for the others.</summary>
        private static int owed;

        /// <summary>The open window is a shop: leaving it buys nothing.</summary>
        private static bool isShop;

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
            if (IsAway && (Input.anyKey || hasMoved || MyInputManager.GetPlayer().GetAnyButton()
                || Mathf.Abs(MyInputManager.GetAxis(MyInputManager.MoveHorizontal)) > 0.5f))
            {
                IsAway = false;
                ScreenTextHelper.Clear(); // the countdown
            }

            mouseWas = mouse;
        }

        private static void Breathe() => breatheUntil = Time.time
            + Mathf.Min(BreatherSeconds + (BreatherSecondsPerLevel * GameManager.Instance.player.inventory.playerXp.level), LongestBreatherSeconds);

        private static bool IsBreathing() => Time.time < breatheUntil && roundStartedAt < 0f && owed == 0 && !playerManagerService.IsAlone
            && synchronizationService.IsSharedExperienceEnabled();

        internal static void Reset()
        {
            breatheUntil = 0f;
            roundStartedAt = -1f;
            IsAway = false;
            owed = 0;
            carried.Clear();
            announcement = null;
        }

        private static bool IsChest(EEncounter encounter) =>
            encounter is EEncounter.ChestNormal or EEncounter.ChestFree or EEncounter.ChestEvil or EEncounter.ChestFreeCrypt or EEncounter.ChestGhost;

        /// <summary>Why everyone is about to stop; shown over the window it opens here, clear of its buttons.</summary>
        private static string announcement;

        /// <param name="what">"opened a chest"</param>
        internal static void Announce(uint player, string what)
        {
            var name = playerManagerService.GetPlayer(player)?.Name;
            // Without a window (instant chests) nothing stops, and nothing would take the text away again.
            var hasWindow = what != "opened a chest" || !lobbySettingsService.SkipsChestAnimation();
            announcement = hasWindow && !string.IsNullOrEmpty(name) ? $"{name} {what}" : null;
        }

        private static EEncounter open;

        /// <summary>Rewards somebody still has to choose when the team leaves; the windows, and the queue in them, belong to the stage.</summary>
        private static readonly System.Collections.Generic.List<EEncounter> carried = [];

        internal static void BeforeNextLevel()
        {
            var windows = UiManager.Instance == null ? null : UiManager.Instance.encounterWindows;
            if (windows == null)
            {
                return;
            }

            if (windows.encounterInProgress && !isShop)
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

            LeavePersonalWindow();
            roundStartedAt = -1f;
            owed = 0;
            announcement = null;
            if (carried.Count > 0)
            {
                Plugin.Log.LogInfo($"[rewards] {carried.Count} taken along to the next stage.");
            }
        }

        /// <summary>A shop does not pause, so its customer can die in it. Left open it would block every later reward.</summary>
        internal static void LeavePersonalWindow()
        {
            var windows = UiManager.Instance == null ? null : UiManager.Instance.encounterWindows;
            if (windows == null || !windows.encounterInProgress || !encounterService.IsPersonal)
            {
                return;
            }

            // With rewards waiting the game would open the next one, which the dead cannot; they get them once revived.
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
                return true;
            }

            var player = GameManager.Instance.player;
            if (!player.playerInput.CanInput() || player.IsDead() || __instance.rewardQueue.Count == 0 || IsBreathing())
            {
                return false;
            }

            open = __instance.rewardQueue.Peek();
            isShop = open is EEncounter.ShadyGuy or EEncounter.Microwave;
            encounterService.IsPersonal = owed > 0 || isShop;
            owed = Mathf.Max(0, owed - 1);

            ClosePauseMenu();

            return true;
        }

        /// <summary>OB-64: a reward under the pause menu softlocks (<c>WindowOpened</c> 0x18039EAB0, <c>PauseUi.CanPause</c>
        /// 0x180556830), so close the menu first. Its unpause is harmless: the reward pauses after.</summary>
        private static void ClosePauseMenu()
        {
            var pause = UiManager.Instance == null ? null : UiManager.Instance.pause;
            if (pause == null || !pause.IsPaused())
            {
                return;
            }

            pause.gameObject.SetActive(false);
            Plugin.Log.LogInfo("[pause-menu] Closed the pause menu: a reward window is opening (OB-64).");
        }

        /// <summary>Queues an encounter while one is in progress; popped later in LateUpdate.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(EncounterWindows.AddEncounter))]
        public static bool AddEncounter_Prefix(EncounterWindows __instance, EEncounter rewardWindowType)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            if (rewardWindowType != EEncounter.Levelup)
            {
                breatheUntil = 0f;
            }

            var isDead = GameManager.Instance.player.IsDead();
            if (__instance.encounterInProgress || isDead)
            {
                __instance.rewardQueue.Enqueue(rewardWindowType);
                if (isDead)
                {
                    LeaveForLater();
                }

                return false;
            }

            return true;
        }

        /// <summary>A finalizer: also when opening the window failed, or the time limit would never start.</summary>
        [HarmonyFinalizer]
        [HarmonyPatch(nameof(EncounterWindows.PopReward))]
        public static void PopReward_Finalizer(bool __runOriginal)
        {
            if (!__runOriginal || !synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            windowOpenedAt = Time.unscaledTime;
            Plugin.Log.LogDebug($"[round] opened {open}, {UiManager.Instance.encounterWindows.rewardQueue.Count} more; a level-up would wait {breatheUntil - Time.time:F0} s.");

            // The last round's wait may have hidden this window (RewardFinished_Prefix). A personal one too: left hidden, it
            // counts as open forever and no reward ever comes again.
            UiManager.Instance.encounterWindows?.activeEncounterWindow?.gameObject.SetActive(true);

            // Opening a chest commits to nothing; it is guarded once its item is out. The second window of a round surprises nobody.
            if (!IsChest(open))
            {
                EncounterInputGrace.Arm(roundStartedAt < 0f ? 1f : 0.4f, isNewWindow: true);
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
                    ScreenTextHelper.Show(announcement, EncounterInputGrace.TextPosition, fade: false);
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

            // Paused only if the team is already waiting for this player.
            if (roundStartedAt < 0f)
            {
                MyTime.Unpause();
            }

            // The fight goes on around a window only this player has, so it must not cost them their life. Not without end:
            // an open shop is no place to sit out a boss.
            Protection.Start(lobbySettingsService.ChoiceSeconds, windowOpen: true);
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

            // First: a stuck peer is paused or dead, so the early returns below would skip it.
            if (synchronizationService.IsSharedExperienceEnabled() && encounterService.HasWaitedTooLong())
            {
                synchronizationService.ForceCloseEncounter(
                    $"no release after {encounterService.WaitFailsafeSeconds:F0}s");
                return;
            }

            if (encounterService.IsWaiting && encounterService.WaitingFor != shownWaitingFor)
            {
                ShowWaiting();
            }

            if (carried.Count > 0 && __instance.rewardQueue.Count == 0 && !__instance.encounterInProgress && !synchronizationService.IsLoadingNextLevel()
                && GameManager.Instance.player.playerInput.CanInput())
            {
                // As personal ones: the others are not choosing now.
                foreach (var reward in carried)
                {
                    __instance.rewardQueue.Enqueue(reward);
                }

                owed = __instance.rewardQueue.Count;
                carried.Clear();
            }

            var isDead = GameManager.Instance.player.IsDead();
            if (isDead && !__instance.encounterInProgress)
            {
                // Died between a team level-up and its window: the others are still waiting for this player.
                var isTeamWaiting = __instance.rewardQueue.Count > owed && !encounterService.IsWaiting;
                owed = __instance.rewardQueue.Count;
                if (isTeamWaiting)
                {
                    LeaveForLater();
                }
            }

            owed = Mathf.Min(owed, __instance.rewardQueue.Count);

            if (__instance.encounterInProgress)
            {
                // The team levelled up while this player was in a shop: from now on the others wait for them.
                if (encounterService.IsPersonal && roundStartedAt < 0f && __instance.rewardQueue.Count > owed
                    && synchronizationService.IsSharedExperienceEnabled())
                {
                    roundStartedAt = Time.unscaledTime;
                    MyTime.Pause();
                }

                if (!encounterService.IsWaiting && roundStartedAt >= 0f)
                {
                    LimitChoiceTime(__instance);
                }

                return;
            }

            if (!isDead && __instance.rewardQueue.Count > 0 && !IsBreathing() && GameManager.Instance.player.playerInput.CanInput())
            {
                __instance.PopReward();
            }
        }

        /// <summary>The others are choosing now; this player chooses once revived.</summary>
        private static void LeaveForLater()
        {
            owed = UiManager.Instance.encounterWindows.rewardQueue.Count;
            if (synchronizationService.IsSharedExperienceEnabled())
            {
                MyTime.Pause();
                synchronizationService.RewardFinished();
                ShowWaiting();
            }
        }

        /// <summary>One slow player must not stop everyone: when the time is up, the first option is taken, so no reward is lost.</summary>
        private static void LimitChoiceTime(EncounterWindows windows)
        {
            if (playerManagerService.IsAlone)
            {
                return;
            }

            var now = Time.unscaledTime;
            var deadline = Mathf.Max(IsAway ? 0f : roundStartedAt + lobbySettingsService.ChoiceSeconds, windowOpenedAt + LastChanceSeconds);
            var left = deadline - now;
            if (left > WarnSeconds)
            {
                return;
            }

            if (left > 0f)
            {
                var what = isShop ? "Your team is waiting. The shop closes in" : "Choosing for you in";
                ScreenTextHelper.Show($"{what} {Mathf.CeilToInt(left)}", EncounterInputGrace.TextPosition, fade: false);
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
                IsAway = true;
                // A window that broke has nothing to pick, and must not hold everybody forever.
                if (isShop || left < -GiveUpSeconds)
                {
                    windows.RewardFinished();
                }
                else
                {
                    AutoPick.Take(windows.activeEncounterWindow);
                }
            }
        }

        /// <summary>While down, "Watching ..." has the lower place.</summary>
        private static Vector2 MessagePosition => new(0, PlayerHealthPatches.IsLocalPlayerDown ? -260 : -350);

        private static string shownWaitingFor = "";

        private static void ShowWaiting()
        {
            shownWaitingFor = encounterService.WaitingFor;
            var who = shownWaitingFor.Length > 0 ? shownWaitingFor : "the others";
            ScreenTextHelper.Show($"Waiting for {who} to choose...", MessagePosition);
        }

        /// <summary>Reports the end of a reward to the shared-experience barrier.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(EncounterWindows.RewardFinished))]
        public static bool RewardFinished_Prefix(EncounterWindows __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            ScreenTextHelper.Clear();
            Protection.WindowClosed(AfterPersonalWindowSeconds);

            // A shop can come last in a round, and the team is still waiting for the report.
            if (!encounterService.IsSharedRound && roundStartedAt < 0f)
            {
                return true;
            }

            if (__instance.rewardQueue.Count > 0) //Keep popping reward until queue is empty
            {
                return true;
            }

            if (encounterService.IsClosable())
            {
                encounterService.ClearClosedEncounters();
                roundStartedAt = -1f;
                Breathe();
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
                particles.enabled = false;
            }

            ShowWaiting();

            return false;
        }
    }
}
