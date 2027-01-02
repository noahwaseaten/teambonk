using Assets.Scripts.Utility;
using HarmonyLib;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(PauseUi))]
    internal static class PauseUiPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();

        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();

        private static readonly IEncounterService encounterService = Plugin.Services.GetService<IEncounterService>();

        private const float SettleSeconds = 0.3f;

        private static bool wasOpen, wasOnMap;
        private static bool isForWaiting;
        private static float toggledAt = -1f;
        private static bool wantsMap;

        /// <summary>The button brought up the map while waiting, and not the pause menu.</summary>
        private static bool isOnlyMap;

        /// <summary>Others are choosing and this player is not: together with the team, or somebody what they missed.</summary>
        private static bool IsStandingStill => encounterService.IsWaiting || (Helpers.TeamBreak.IsSomebodyChoosing && !EncounterWindowPatches.IsCatchingUp);

        /// <summary>
        /// The map while the others are still choosing. The game keeps it shut as long as a reward is open, which for it is until everyone is
        /// done. Every frame, after the game's own look at the button: it may have closed the map with the same press.
        /// </summary>
        internal static void TickMap()
        {
            var pause = UiManager.Instance.pause;
            if (pause == null)
            {
                return;
            }

            // While waiting, the game's own window is still "in progress" but hidden; a shop is really there.
            var hasWindow = UiManager.Instance.encounterWindows.encounterInProgress && (encounterService.IsPersonal || !encounterService.IsWaiting);

            // Tab also by itself: under a window the game may not listen to its own map button.
            var isPressed = MyInputManager.GetButtonDown(MyInputManager.MapOverlay) || UnityEngine.Input.GetKeyDown(UnityEngine.KeyCode.Tab);
#if DEBUG
            isPressed |= Scripts.Bot.BotInput.IsHeld("Tab", down: true);
#endif
            var now = UnityEngine.Time.unscaledTime;
            var canToggle = IsStandingStill && !hasWindow;
            if (canToggle && isPressed && now > toggledAt + 0.15f)
            {
                toggledAt = now; // the two may come a frame apart
                wantsMap = !wasOnMap; // from the menu it leads to the map
            }
            else if (canToggle && wantsMap && wasOpen && (MyInputManager.GetButtonUp(MyInputManager.MapOverlay) || UnityEngine.Input.GetKeyUp(UnityEngine.KeyCode.Tab)))
            {
                toggledAt = now; // after a long press the game closes its map with the release; a short one leaves it open, so this does too
            }

            // The game may do something of its own with the same press, such as going from the map to the menu's first page.
            if (canToggle && now < toggledAt + SettleSeconds && (pause.IsPaused() != wantsMap || (wantsMap && pause.current != pause.map)))
            {
                if (now > toggledAt)
                {
                    Plugin.Log.LogInfo($"[map] {now - toggledAt:F2} s after the button: open {pause.IsPaused()}, page {pause.current?.name}, wanted {wantsMap}.");
                }

                if (wantsMap)
                {
                    OpenMap(pause);
                }
                else
                {
                    Close(pause);
                }
            }

            // Whatever leads from that map to the menu's first page: whoever only wanted a look at the map is done.
            isOnlyMap = canToggle && pause.IsPaused() && (isOnlyMap || (wantsMap && now < toggledAt + SettleSeconds));

            // Not right after the button: the page can take a moment to change, and closing it then made the map flash and disappear.
            if (isOnlyMap && pause.current != pause.map && !(wantsMap && now < toggledAt + SettleSeconds))
            {
                Plugin.Log.LogInfo($"[map] Left for {pause.current?.name}: closed.");
                Close(pause);
                isOnlyMap = false;
            }

            isForWaiting |= IsStandingStill && pause.IsPaused() && !wasOpen;
            wasOpen = pause.IsPaused();
            wasOnMap = wasOpen && pause.current == pause.map;

            LookAround.Tick(IsStandingStill && !wasOpen && !hasWindow && !EncounterWindowPatches.IsAway); // the caught cursor would look like a return
        }

        internal static void OpenMap(PauseUi pause)
        {
            if (!pause.IsPaused())
            {
                pause.Pause();
            }

            if (!pause.IsPaused())
            {
                // The game refuses after some windows. Going to the map all the same gave the focus to a page nobody saw, and the next
                // reward could not be clicked.
                pause.gameObject.SetActive(true);
            }

            if (pause.IsPaused())
            {
                pause.GoToMap();
            }
            else
            {
                pause.gameObject.SetActive(false);
                Plugin.Log.LogWarning("[map] The map did not open while waiting.");
            }
        }

        /// <summary>From any of its pages: the menu opens again on the one it was closed on.</summary>
        internal static void Close(PauseUi pause)
        {
            if (pause.current != pause.main)
            {
                pause.GoToMain();
            }

            pause.Resume();
        }

        /// <summary>The fight goes on, so the map must not be in the way.</summary>
        internal static void WaitingOver()
        {
            var pause = UiManager.Instance.pause;
            if (isForWaiting && pause != null && pause.IsPaused())
            {
                Close(pause);
            }

            isForWaiting = false;
        }

        /// <summary>The team is leaving: no menu may hang over the way to the next stage.</summary>
        internal static void Leave()
        {
            isForWaiting = true;
            WaitingOver();
        }

        /// <summary>Closed while the others are still choosing: the game stands still as before.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(PauseUi.OnDisable))]
        public static void OnDisable_Postfix()
        {
            if (synchronizationService.HasNetplaySessionStarted() && IsStandingStill)
            {
                MyTime.Pause();
            }
        }

        /// <summary>The pause screen does not pause the game in netplay, unless nobody else is left.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(PauseUi.OnEnable))]
        public static void OnEnable_Postfix(PauseUi __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted() || playerManagerService.IsAlone)
            {
                return;
            }

            if (!IsStandingStill)
            {
                MyTime.Unpause();
            }

            try
            {
                Scripts.Modal.TeamBuilds.Show(__instance);
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning($"[pause-menu] no team builds: {ex}"); // the menu itself must always work
            }
        }

    }
}
