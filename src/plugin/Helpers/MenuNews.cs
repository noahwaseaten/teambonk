using Assets.Scripts._Data.Progression;
using Assets.Scripts.Saves___Serialization.Progression.Unlocks;
using System;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// Whether the player would find anything new behind a menu button. Asked of the pages themselves: the main menu's own "!" can be on
    /// while the page has nothing to show.
    /// </summary>
    internal static class MenuNews
    {
        internal static bool Quests(GameObject menusMark) => Ask("quests", menusMark, () =>
        {
            if (QuestBook.HasUnclaimed)
            {
                return true;
            }

            foreach (var type in Enum.GetValues<EAchievementType>())
            {
                MyAchievements.GetAchievementTypeProgress(type, out _, out _, out var unclaimed);
                if (unclaimed > 0)
                {
                    return true;
                }
            }

            return false;
        });

        internal static bool Unlocks(GameObject menusMark, GameObject page) => Ask("unlocks", menusMark, () =>
        {
            var ui = page.GetComponentInChildren<UnlocksUi>(true);
            ui.UpdateExclamationMarks();
            foreach (var tab in new[] { ui.exclChar, ui.exclWeapon, ui.exclTome, ui.exclItem, ui.exclHats })
            {
                if (tab != null && tab.activeSelf)
                {
                    return true;
                }
            }

            return false;
        });

        internal static bool Shop(GameObject menusMark) => Ask("shop", menusMark, () =>
            menusMark.activeSelf && SaveManager.Instance.progression.newShopItems.Count > 0);

        private static bool Ask(string name, GameObject menusMark, Func<bool> page)
        {
            try
            {
                var hasNews = page();
                if (hasNews != menusMark.activeSelf)
                {
                    Plugin.Log.LogInfo($"[lobby] {name}: the page has {(hasNews ? "something" : "nothing")} new, the menu's mark says otherwise.");
                }

                return hasNews;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[lobby] {name}: the page could not be asked, using the menu's mark: {ex.Message}");
                return menusMark.activeSelf;
            }
        }
    }
}
