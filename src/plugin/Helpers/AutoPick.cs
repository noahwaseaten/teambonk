using Assets.Scripts.UI.InGame.Rewards;

namespace TeamBonk.Helpers
{
    /// <summary>Takes the first thing a reward window offers, through the game's own buttons.</summary>
    internal static class AutoPick
    {
        internal static void Take(BaseEncounterWindow window)
        {
            if (window == null || !window.gameObject.activeInHierarchy)
            {
                return;
            }

            var chest = window.GetComponent<ChestWindowUi>();
            if (chest != null)
            {
                _ = Click(chest.b_open) || Click(chest.b_take);
                return;
            }

            var levelup = window.GetComponent<LevelupScreen>();
            if (levelup != null)
            {
                foreach (var button in levelup.upgradePicker.buttons)
                {
                    if (Click(button))
                    {
                        return;
                    }
                }

                _ = Click(levelup.b_skip) || Click(levelup.b_leave);
                return;
            }

            var encounter = window.GetComponent<EncounterUi>();
            if (encounter != null && encounter.offers != null && encounter.offers.Length > 0)
            {
                encounter.ChooseOffer(0);
                return;
            }

            window.GetComponent<MicrowaveUi>()?.CloseScreen();
        }

        /// <summary>Early, so that the animation is over and the item there to take when the time is up.</summary>
        internal static void OpenChest(BaseEncounterWindow window)
        {
            var chest = window == null ? null : window.GetComponent<ChestWindowUi>();
            if (chest != null)
            {
                Click(chest.b_open);
            }
        }

        /// <summary>Presses a game button the way a click does; false when it is not showing.</summary>
        internal static bool Click(MyButton button)
        {
            if (button == null || button.button == null || !button.gameObject.activeInHierarchy)
            {
                return false;
            }

            button.button.onClick.Invoke();
            return true;
        }
    }
}
