using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Saves___Serialization.Progression.Achievements;
using Assets.Scripts.Saves___Serialization.SaveFiles;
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
        private static float normalSpacing;
        private static readonly List<GameObject> rows = [];
        private static readonly Dictionary<int, TeamQuest> quests = [];
        private const string StandIn = "TeamBonk ";

        /// <summary>Null for the game's own.</summary>
        internal static TeamQuest QuestOf(MyButtonQuest button) => button == null ? null : quests.GetValueOrDefault(button.GetInstanceID());

        [HarmonyPostfix]
        [HarmonyPatch(nameof(QuestsWindowNew.CreateTabs))]
        public static void CreateTabs_Postfix(QuestsWindowNew __instance)
        {
            try
            {
                isOpen = false;
                rows.Clear();
                quests.Clear();
                // The navigation looks for its buttons only later, so it finds this one by itself.
                var last = __instance.tabNavigation.gameObject.RuntimeGetComponentsInChildren<MyButtonTabsQuest>(true).Last();
                tab = UnityEngine.Object.Instantiate(last.gameObject, last.transform.parent, false).GetComponent<MyButtonTabsQuest>();
                tab.name = "TeamBonkTab";
                var name = tab.transform.Find("Text (TMP)").GetComponent<TextMeshProUGUI>();
                UnityEngine.Object.DestroyImmediate(name.GetComponent<LocalizeStringEvent>());
                name.text = "Team";
                normalSpacing = __instance.tabNavigation.GetComponent<HorizontalLayoutGroup>().spacing;
                ShowTab();
                CoroutineRunner.Instance.Run(SettleNextFrame(__instance));
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[quests] No team tab: {ex}");
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(QuestsWindowNew.OnEnable))]
        public static void OnEnable_Postfix(QuestsWindowNew __instance) => Settle(__instance);

        /// <summary>The navigation has to know the tab first, also when it is off: it can be switched on later.</summary>
        private static IEnumerator SettleNextFrame(QuestsWindowNew window)
        {
            tab.transform.localScale = Vector3.zero;
            yield return null;
            Settle(window);
        }

        private static void Settle(QuestsWindowNew window)
        {
            var navigation = window == null ? null : window.tabNavigation;
            if (tab == null || navigation == null || navigation.buttons == null)
            {
                return;
            }

            try
            {
                var isOn = QuestBook.IsOn;
                var buttons = navigation.buttons.Where(b => b != tab).ToList();
                if (isOn)
                {
                    buttons.Add(tab); // always the last, so the others keep their numbers
                }

                navigation.buttons = buttons.ToArray();
                ShowTab(); // the window lives as long as the menu, and there was a run since
                tab.transform.localScale = Vector3.one;
                tab.gameObject.SetActive(isOn);
                // Nine tabs are a little too wide for the window, and each has 30 empty pixels at both ends.
                navigation.GetComponent<HorizontalLayoutGroup>().spacing = isOn ? -6f : normalSpacing;
                if (!isOn && isOpen)
                {
                    navigation.ButtonPressed(0, true);
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[quests] The team tab stays as it is: {ex}");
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
            quests.Clear();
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

        /// <summary>The team quest that this one stands for, null for the game's own.</summary>
        internal static TeamQuest QuestOf(MyAchievement achievement) =>
            achievement != null && achievement.name.StartsWith(StandIn) ? TeamQuests.All.FirstOrDefault(q => StandIn + q.Id == achievement.name) : null;

        internal static void Claim(MyButtonQuest button, TeamQuest quest)
        {
            if (!QuestBook.CanClaim(quest))
            {
                return;
            }

            QuestBook.Claim(quest);
            MenuParticles.Instance.CoinEffect(button.t_claimAmount.transform.position);
            button.claimOverlay.SetActive(false);
            ShowTab();
        }

        private static void ShowTab()
        {
            var done = TeamQuests.All.Count(QuestBook.IsDone);
            var toClaim = TeamQuests.All.Count(QuestBook.CanClaim);
            tab.t_progress.text = $"{done}/{TeamQuests.All.Count}";
            tab.t_unlcaimed.text = $"{toClaim}";
            tab.unclaimedUi.SetActive(toClaim > 0);
            var share = (float)done / TeamQuests.All.Count;
            tab.i_progressBar.transform.localScale = new Vector3(share, 1f, 1f);
            tab.i_progressBar.color = Color.HSVToRGB(share / 3f, 1f, 1f); // red to green, as on the game's own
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
            quests.Clear();
            foreach (var quest in TeamQuests.All.OrderBy(q => QuestBook.CanClaim(q) ? 0 : QuestBook.IsDone(q) && window.toggleHideCompleted.IsOn() ? 2 : 1))
            {
                rows.Add(Row(window.questPrefab, content, quest));
            }

            window.tabVertNavigation.Set(tab.GetButton());
        }

        private static GameObject Row(GameObject prefab, Transform content, TeamQuest quest)
        {
            // The game's own button, down to its Claim, only without a quest that the game knows: see TeamQuestButtonPatches.
            var holder = new GameObject("TeamBonkHolder");
            holder.SetActive(false);
            var row = UnityEngine.Object.Instantiate(prefab, holder.transform, false);
            var parts = row.GetComponent<MyButtonQuest>();
            var progress = QuestBook.ProgressOf(quest);
            parts.t_description.text = quest.Text;
            parts.t_progress.text = ProgressText(quest);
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
            parts.claimOverlay.SetActive(QuestBook.CanClaim(quest));

            parts.i_colorBg.color = isDone ? parts.bgColorCompleted : parts.bgColorDefault;

            // A stand-in that no save ever sees: the button asks it whether there is something to claim.
            var standIn = UnityEngine.Object.Instantiate(DataManager.Instance.unsortedAchievements[0]);
            standIn.name = StandIn + quest.Id;
            UnityEngine.Object.Destroy(standIn, 3600f);
            parts._achievement_k__BackingField = standIn;
            quests[parts.GetInstanceID()] = quest;
            row.transform.SetParent(content, false);
            row.SetActive(true);
            UnityEngine.Object.Destroy(holder);
            return row;
        }

        /// <summary>The game spaces out what is done in one go, and nothing else.</summary>
        private static string ProgressText(TeamQuest quest) => quest.Target == 1 ? $"{QuestBook.ProgressOf(quest)} / 1" : $"{QuestBook.ProgressOf(quest):N0}/{quest.Target:N0}";

        internal static void Describe(QuestsFooter footer, TeamQuest quest, RawImage bar)
        {
            footer.t_reward.text = "";
            footer.t_description.text = quest.Text;
            footer.t_unlock.text = $"<sprite name=silver> <color=#E0E0E0>{quest.Silver} Silver{(QuestBook.PaysSilver ? "" : ", once Save progress is on in the lobby's options")}</color>";
            footer.t_progress.text = ProgressText(quest);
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

    /// <summary>What the game's quest button does with its quest, for a team quest.</summary>
    [HarmonyPatch]
    internal static class TeamQuestButtonPatches
    {
        [HarmonyPrefix]
        [HarmonyPatch(typeof(MyButtonQuest), nameof(MyButtonQuest.TryClaimButton))]
        public static bool TryClaimButton_Prefix(MyButtonQuest __instance) => Claim_Prefix(__instance);

        [HarmonyPrefix]
        [HarmonyPatch(typeof(MyButtonQuest), nameof(MyButtonQuest.Claim))]
        public static bool Claim_Prefix(MyButtonQuest __instance)
        {
            var quest = QuestsWindowPatches.QuestOf(__instance);
            if (quest != null)
            {
                QuestsWindowPatches.Claim(__instance, quest);
            }

            return quest == null;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(QuestsFooter), nameof(QuestsFooter.OnAchievementHover))]
        public static bool OnAchievementHover_Prefix(QuestsFooter __instance, MyButtonQuest questButton)
        {
            var quest = QuestsWindowPatches.QuestOf(questButton);
            if (quest != null)
            {
                QuestsWindowPatches.Describe(__instance, quest, questButton.i_progressBar);
            }

            return quest == null;
        }
    }

    /// <summary>The button asks its quest before it claims.</summary>
    [HarmonyPatch(typeof(MyAchievement))]
    internal static class StandInQuestPatches
    {
        [HarmonyPostfix]
        [HarmonyPatch(nameof(MyAchievement.IsClaimed))]
        public static void IsClaimed_Postfix(MyAchievement __instance, ref bool __result) => __result = QuestsWindowPatches.QuestOf(__instance) is { } quest ? !QuestBook.CanClaim(quest) : __result;

        [HarmonyPostfix]
        [HarmonyPatch(nameof(MyAchievement.IsCompleted))]
        public static void IsCompleted_Postfix(MyAchievement __instance, ref bool __result) => __result = QuestsWindowPatches.QuestOf(__instance) is { } quest ? QuestBook.IsDone(quest) : __result;
    }

    /// <summary>Whatever happens in the menu: the player's save only takes the game's own quests.</summary>
    [HarmonyPatch(typeof(ProgressionSaveFile), nameof(ProgressionSaveFile.ClaimAchievement))]
    internal static class StandInSavePatches
    {
        [HarmonyPrefix]
        public static bool ClaimAchievement_Prefix(MyAchievement achievement) => QuestsWindowPatches.QuestOf(achievement) == null;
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
