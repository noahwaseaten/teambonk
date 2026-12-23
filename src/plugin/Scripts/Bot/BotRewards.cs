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
        internal static void OnWindowOpened() => nextActionTime = Time.unscaledTime + (BotController.ReviveUpgradeTour ? 4f : OPEN_DELAY_SECONDS);

        /// <summary>Takes at most one action on <paramref name="window"/>; true when it acted.</summary>
        internal static bool TryPick(BaseEncounterWindow window)
        {
            if (window == null || Time.unscaledTime < nextActionTime)
            {
                return false;
            }

            nextActionTime = Time.unscaledTime + ACTION_INTERVAL_SECONDS;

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
