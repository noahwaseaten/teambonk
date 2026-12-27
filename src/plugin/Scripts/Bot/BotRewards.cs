// Debug-only test tooling. See docs/netplay/05-local-testing.md.
#if DEBUG
using TeamBonk.Helpers;
using Assets.Scripts.UI.InGame.Rewards;
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>Decompiled: <c>LevelupScreen</c>/<c>ChestWindowUi.ChooseOffer</c> are empty stubs, so those use button clicks;
    /// <c>EncounterUi.ChooseOffer(int)</c> (VA 0x18054D6F0) is real.</summary>
    internal static class BotRewards
    {
        /// <summary>The game's input grace after a window opens, plus a margin.</summary>
        private const float OPEN_DELAY_SECONDS = 1f;

        private const float ACTION_INTERVAL_SECONDS = 0.5f;

        private static float nextActionTime;

        internal static BaseEncounterWindow ActiveWindow()
        {
            var window = UiManager.Instance?.encounterWindows?.activeEncounterWindow;
            return window != null && window.gameObject.activeInHierarchy ? window : null;
        }

        /// <summary>Call when a window has just opened, so the first action waits for the input grace.</summary>
        internal static void OnWindowOpened()
        {
            nextActionTime = Time.unscaledTime + (BotController.ReviveUpgradeTour || (BotController.PickFall > 0f && Configuration.ModConfig.AutoHost.Value) ? 4f : IsMapTour && !Configuration.ModConfig.AutoHost.Value ? 5f : OPEN_DELAY_SECONDS + 0.3f);
            isNew = true;
        }

        private static bool isNew;

        /// <summary>TB_MAP=1: the client takes its time, and the host opens the map meanwhile, as with Tab.</summary>
        internal static readonly bool IsMapTour = System.Environment.GetEnvironmentVariable("TB_MAP") == "1";

        private static float waitingSince = -1f;
        private static string mapLook = "";
        private static int mapPresses, mapWaits;
        private static float fightMapAt;

        internal static void TickMapTour()
        {
            var isWaiting = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Services.IEncounterService>(Plugin.Services).IsWaiting;
            var now = Time.unscaledTime;
            waitingSince = !isWaiting ? -1f : waitingSince < 0f ? now : waitingSince;
            var pause = UiManager.Instance.pause;
            var look = $"open {pause.IsPaused()}, page {pause.current?.name}, main {pause.main.activeInHierarchy}, map {pause.map.activeInHierarchy}, focus {WindowManager.activeWindow?.name}";
            if (look != mapLook)
            {
                mapLook = look;
                Plugin.Log.LogInfo($"[maptour] {(isWaiting ? $"{now - waitingSince:F2} s into the wait" : "not waiting")}: {look}.");
            }

            // The real button: on, off, on again. The game may hear of a key a frame before or after Unity does. Every third wait ends with the map open.
            if (!isWaiting)
            {
                mapWaits += mapPresses > 0 ? 1 : 0;
                mapPresses = 0;

                // From the third wait on, the map or the menu is also open in the fight, and a reward comes over it.
                if (mapWaits >= 2 && !pause.IsPaused() && !UiManager.Instance.encounterWindows.encounterInProgress && now > fightMapAt)
                {
                    fightMapAt = now + 12f;
                    Plugin.Log.LogInfo($"[maptour] in the fight: {(mapWaits % 2 == 0 ? "map" : "menu")}.");
                    if (mapWaits % 2 == 0)
                    {
                        BotInput.Hold(MyInputManager.MapOverlay, 0.1f);
                        BotInput.Hold("Tab", 0.1f);
                    }
                    else
                    {
                        pause.Pause();
                    }
                }
            }
            else if (mapPresses < (mapWaits % 3 == 2 ? 1 : 3) && now > waitingSince + 1f + (mapPresses * 1.2f))
            {
                mapPresses++;
                Plugin.Log.LogInfo($"[maptour] wait {mapWaits}, press {mapPresses}.");
                BotInput.Hold(MyInputManager.MapOverlay, 0.1f, mapWaits % 3 == 1 ? 2 : 1);
                BotInput.Hold("Tab", 0.1f, mapWaits % 3 == 1 ? 1 : 2);
                if (mapWaits % 3 == 0 && mapPresses == 1)
                {
                    Helpers.CoroutineRunner.Instance.Run(ToMenu()); // as a player saw it: the pause menu instead of the map
                }

                static System.Collections.IEnumerator ToMenu()
                {
                    yield return new UnityEngine.WaitForSecondsRealtime(0.5f);
                    Plugin.Log.LogInfo("[maptour] now to the menu's first page.");
                    UiManager.Instance.pause.GoToMain();
                }

                Helpers.CoroutineRunner.Instance.Run(Picture($"map-{mapWaits}-{mapPresses}"));

                static System.Collections.IEnumerator Picture(string name)
                {
                    yield return new WaitForSecondsRealtime(0.5f);
                    OwnShot.Take(name);
                }
            }
        }

        /// <summary>Could a player answer it?</summary>
        private static void Describe(BaseEncounterWindow window)
        {
            var buttons = 0;
            var pressable = 0;
            foreach (var button in Il2CppFindHelper.RuntimeGetComponentsInChildren<UnityEngine.UI.Button>(window))
            {
                buttons++;
                pressable += button.IsInteractable() ? 1 : 0;
            }

            var sizes = "";
            for (var part = window.GetComponent<EncounterUi>()?.t_name?.transform; part != null && part != window.transform.parent; part = part.parent)
            {
                sizes += $" {part.name} {part.GetComponent<RectTransform>().rect.height:F0}";
            }

            Plugin.Log.LogInfo($"[window] {window.name}: {pressable} of {buttons} buttons can be pressed, focus {WindowManager.activeWindow?.name}, cursor {Cursor.lockState}.{sizes}");
        }

        /// <summary>Takes at most one action on <paramref name="window"/>; true when it acted.</summary>
        internal static bool TryPick(BaseEncounterWindow window)
        {
            if (window == null || Time.unscaledTime < nextActionTime)
            {
                return false;
            }

            nextActionTime = Time.unscaledTime + ACTION_INTERVAL_SECONDS;
            if (isNew)
            {
                isNew = false;
                Describe(window);
            }

            var levelup = window.GetComponent<LevelupScreen>();
            if (levelup != null)
            {
                return ClickRandomUpgrade(levelup.upgradePicker);
            }

            var chest = window.GetComponent<ChestWindowUi>();
            if (chest != null)
            {
                return AutoPick.Click(chest.b_open) || AutoPick.Click(chest.b_take);
            }

            var encounter = window.GetComponent<EncounterUi>();
            if (encounter != null)
            {
                var offers = encounter.offers;
                if (offers == null || offers.Length == 0)
                {
                    return false;
                }

                encounter.ChooseOffer(BotController.ReviveUpgradeTour ? offers.Length - 1 : Random.Range(0, offers.Length));
                return true;
            }

            var microwave = window.GetComponent<MicrowaveUi>();
            if (microwave != null)
            {
                var items = microwave.itemPrefabs;
                if (items != null && items.Count > 0)
                {
                    var item = items[Random.Range(0, items.Count)];
                    if (item != null)
                    {
                        item.SelectUpgrade();
                        return true;
                    }
                }

                microwave.CloseScreen();
                return true;
            }

            return false;
        }

        private static bool ClickRandomUpgrade(UpgradePicker picker)
        {
            var buttons = picker != null ? picker.buttons : null;
            if (buttons == null || buttons.Length == 0)
            {
                return false;
            }

            var active = new System.Collections.Generic.List<UpgradeButton>();
            foreach (var button in buttons)
            {
                if (button != null && button.gameObject.activeInHierarchy)
                {
                    active.Add(button);
                }
            }

            return active.Count > 0 && AutoPick.Click(active[Random.Range(0, active.Count)]);
        }
    }
}
#endif
