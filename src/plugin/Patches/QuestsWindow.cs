using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TeamBonk.Common;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Button;
using TeamBonk.Scripts.Modal;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Components;
using UnityEngine.UI;

namespace TeamBonk.Patches
{
    /// <summary>A last tab "Team" in the game's own Quests screen, made of the game's own tab and rows.</summary>
    [HarmonyPatch(typeof(QuestsWindowNew))]
    internal static class QuestsWindowPatches
    {
        private static MyButtonTabsQuest tab;
        private static bool isOpen;
        private static readonly List<GameObject> rows = [];

        [HarmonyPostfix]
        [HarmonyPatch(nameof(QuestsWindowNew.CreateTabs))]
        public static void CreateTabs_Postfix(QuestsWindowNew __instance)
        {
            try
            {
                isOpen = false;
                rows.Clear();
                // The navigation looks for its buttons only later, so it finds this one by itself.
                var last = __instance.tabNavigation.gameObject.RuntimeGetComponentsInChildren<MyButtonTabsQuest>(true).Last();
                tab = UnityEngine.Object.Instantiate(last.gameObject, last.transform.parent, false).GetComponent<MyButtonTabsQuest>();
                tab.name = "TeamBonkTab";
                var name = tab.transform.Find("Text (TMP)").GetComponent<TextMeshProUGUI>();
                UnityEngine.Object.DestroyImmediate(name.GetComponent<LocalizeStringEvent>());
                name.text = "Team";
                // Nine tabs are a little too wide for the window, and each has 30 empty pixels at both ends.
                __instance.tabNavigation.GetComponent<HorizontalLayoutGroup>().spacing = -6f;
                ShowTab();
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[quests] No team tab: {ex}");
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(QuestsWindowNew.OnTabSelected))]
        public static bool OnTabSelected_Prefix(QuestsWindowNew __instance, int index)
        {
            isOpen = tab != null && __instance.tabNavigation.buttons[index] == tab;
            foreach (var row in rows.Where(r => r != null))
            {
                UnityEngine.Object.Destroy(row);
            }

            rows.Clear();
            if (isOpen)
            {
                __instance.Refresh();
            }

            return !isOpen;
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(QuestsWindowNew.Refresh))]
        public static bool Refresh_Prefix(QuestsWindowNew __instance)
        {
            if (!isOpen)
            {
                return true;
            }

            try
            {
                ShowRows(__instance);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[quests] No team quests: {ex}");
            }

            return false;
        }

        private static void ShowTab()
        {
            var done = TeamQuests.All.Count(QuestBook.IsDone);
            var toClaim = TeamQuests.All.Count(QuestBook.CanClaim);
            tab.t_progress.text = $"{done}/{TeamQuests.All.Count}";
            tab.t_unlcaimed.text = $"{toClaim}";
            tab.unclaimedUi.SetActive(toClaim > 0);
            tab.i_progressBar.transform.localScale = new Vector3((float)done / TeamQuests.All.Count, 1f, 1f);
        }

        private static void ShowRows(QuestsWindowNew window)
        {
            var content = window.tabVertNavigation.buttonsParent.transform;
            for (var i = 0; i < content.childCount; i++)
            {
                content.GetChild(i).gameObject.SetActive(false);
            }

            foreach (var row in rows.Where(r => r != null))
            {
                UnityEngine.Object.Destroy(row);
            }

            rows.Clear();
            foreach (var quest in TeamQuests.All.OrderBy(q => QuestBook.CanClaim(q) ? 0 : QuestBook.IsDone(q) && window.toggleHideCompleted.IsOn() ? 2 : 1))
            {
                rows.Add(Row(window.questPrefab, content, quest));
            }

            window.tabVertNavigation.Set(tab.GetButton());
        }

        private static GameObject Row(GameObject prefab, Transform content, TeamQuest quest)
        {
            // Changed while asleep: the game's button would announce a quest that the game does not know.
            var holder = new GameObject("TeamBonkHolder");
            holder.SetActive(false);
            var row = UnityEngine.Object.Instantiate(prefab, holder.transform, false);
            var parts = row.GetComponent<MyButtonQuest>();
            var progress = QuestBook.ProgressOf(quest);
            parts.t_description.text = quest.Text;
            parts.t_progress.text = $"{progress:N0} / {quest.Target:N0}";
            parts.t_reward.text = $"<size=110%><sprite name=silver></size> {quest.Silver}";
            parts.t_claimAmount.text = $"<size=115%><sprite name=silver></size> {quest.Silver}";
            parts.i_icon.texture = QuestBook.IconOf(quest);
            parts.i_icon.color = Color.white;
            var bar = parts.i_progressBar;
            bar.transform.localScale = new Vector3((float)progress / quest.Target, 1f, 1f);
            bar.color = Color.HSVToRGB((float)progress / quest.Target / 3f, 1f, 1f); // red to green, as the game does it
            var border = quest.Silver switch
            {
                1 => new Color(0.8f, 1f, 0.816f),
                2 => new Color(0f, 0.616f, 1f),
                4 => new Color(1f, 0.063f, 0.153f),
                _ => new Color(1f, 0.878f, 0f),
            };
            parts.i_colorOutline.color = border;
            parts.i_completeCheck.color = Color.Lerp(border, Color.white, 0.4f);
            var isDone = QuestBook.IsDone(quest);
            parts.i_completeCheck.gameObject.SetActive(isDone);
            parts.rewardContainer.SetActive(!isDone);
            var claim = parts.claimOverlay;
            claim.SetActive(QuestBook.CanClaim(quest));

            parts.i_colorBg.color = isDone ? parts.bgColorCompleted : parts.bgColorDefault;

            var hover = parts.hoveringOverlay;
            var unityButton = parts.button;
            var background = parts.i_colorBg;
            UnityEngine.Object.DestroyImmediate(parts);
            var button = row.AddComponent<CustomButton>();
            button.button = unityButton;
            button.background = background;
            button.Hovered = isOn =>
            {
                hover.SetActive(isOn);
                if (isOn && UnityEngine.Object.FindObjectOfType<QuestsFooter>() is { } footer && footer != null)
                {
                    Describe(footer, quest, bar);
                }
            };
            button.SetOnClickAction(() =>
            {
                if (!QuestBook.CanClaim(quest))
                {
                    return;
                }

                QuestBook.Claim(quest);
                AudioManager.Instance.silver.Play();
                claim.SetActive(false);
                ShowTab();
            });
            row.transform.SetParent(content, false);
            row.SetActive(true);
            UnityEngine.Object.Destroy(holder);
            return row;
        }

        private static void Describe(QuestsFooter footer, TeamQuest quest, RawImage bar)
        {
            footer.t_reward.text = "";
            footer.t_description.text = quest.Text;
            footer.t_unlock.text = $"<sprite name=silver> <color=#E0E0E0>{quest.Silver} Silver{(QuestBook.PaysSilver ? "" : ", once Save progress is on in the lobby's options")}</color>";
            footer.t_progress.text = $"{QuestBook.ProgressOf(quest):N0} / {quest.Target:N0}";
            footer.checkMark.SetActive(QuestBook.IsDone(quest));
            footer.i_progressBar.color = bar.color;
            footer.i_progressBar.transform.localScale = bar.transform.localScale;
            var icon = footer.achievementContainer.icon;
            icon.gameObject.SetActive(true);
            icon.enabled = true;
            icon.color = Color.white;
            icon.texture = QuestBook.IconOf(quest);
        }
    }

    /// <summary>The main menu's "!" at Quests.</summary>
    [HarmonyPatch(typeof(MenuAlerts), nameof(MenuAlerts.Refresh))]
    internal static class MenuAlertsPatches
    {
        [HarmonyPostfix]
        public static void Refresh_Postfix(MenuAlerts __instance)
        {
            if (QuestBook.HasUnclaimed)
            {
                __instance.alertQuests.SetActive(true);
            }
        }
    }
}
