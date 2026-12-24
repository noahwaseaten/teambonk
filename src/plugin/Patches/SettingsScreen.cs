using System;
using HarmonyLib;
using TeamBonk.Configuration;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Button;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Patches
{
    /// <summary>What is worth changing in the middle of a run, as rows like the others in the game's own settings.</summary>
    [HarmonyPatch(typeof(Settings))]
    internal static class SettingsScreenPatches
    {
        private const string FadeRow = "TeamBonkFade", VoteRow = "TeamBonkVote", SteamRow = "TeamBonkSteam", HeaderName = "TeamBonkHeader";

        private static TextMeshProUGUI fade, vote, steam;

        [HarmonyPostfix]
        [HarmonyPatch(nameof(Settings.Start))] // not Rebuild: its code is shared with two other classes (SharedCodeCheck)
        [HarmonyPatch(nameof(Settings.OnEnable))]
        public static void Shown_Postfix(Settings __instance)
        {
            try
            {
                if (__instance.gameContent == null || __instance.gameContent.childCount == 0)
                {
                    return; // the game makes its own rows first
                }

                if (__instance.gameContent.Find(FadeRow) == null)
                {
                    AddRows(__instance);
                }

                ShowValues(); // the lobby has a switch for the first too
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[settings] no TeamBonk rows, the config file still has them: {ex}");
            }
        }

        private static void ShowValues()
        {
            fade.text = ModConfig.FadeTeammateAttacks.Value ? "On" : "Off";
            vote.text = ModConfig.VoteWithMouse.Value ? "Mouse" : $"{ModConfig.VoteYesKey.Value} / {ModConfig.VoteNoKey.Value}";
            steam.text = ModConfig.SteamOnly.Value ? "On" : "Off";
        }

        private static void AddRows(Settings settings)
        {
            var content = settings.gameContent;

            // Made under an inactive parent, where the copies' own scripts stay asleep until they are off: those look for an entry in the
            // game's settings. From there straight into the window, because a button that wakes up outside of one throws.
            var holder = new GameObject("TeamBonkHolder");
            holder.SetActive(false);
            var header = UnityEngine.Object.Instantiate(settings.headerPrefab, holder.transform, false);
            UnityEngine.Object.DestroyImmediate(header.GetComponent<SettingsHeaderMonoObject>());
            header.name = HeaderName;
            header.GetComponentInChildren<TextMeshProUGUI>(true).text = "TeamBonk";
            var fadeRow = MakeRow(settings, holder.transform, FadeRow, "Fade teammates' attacks", ModConfig.FadeTeammateAttacks, TeammateLook.Switched, out fade);
            var voteRow = MakeRow(settings, holder.transform, VoteRow, "Vote with", ModConfig.VoteWithMouse, null, out vote);
            // A session that is already open goes on as it was made.
            var steamRow = MakeRow(settings, holder.transform, SteamRow, "Steam only", ModConfig.SteamOnly, () => ModConfig.SteamOnlyChosen.Value = true, out steam);
            header.transform.SetParent(content, false);
            fadeRow.transform.SetParent(content, false);
            voteRow.transform.SetParent(content, false);
            steamRow.transform.SetParent(content, false);
            UnityEngine.Object.Destroy(holder);

            // First, so that nobody has to scroll for it.
            header.transform.SetSiblingIndex(0);
            fadeRow.transform.SetSiblingIndex(1);
            voteRow.transform.SetSiblingIndex(2);
            steamRow.transform.SetSiblingIndex(3);
            settings.gameContentNav?.Refresh();
        }

        private static GameObject MakeRow(Settings settings, Transform holder, string name, string title, BepInEx.Configuration.ConfigEntry<bool> setting,
            Action onSwitched, out TextMeshProUGUI value)
        {
            var row = UnityEngine.Object.Instantiate(settings.enumPrefab, holder, false);
            row.name = name;

            var theirs = row.GetComponent<EnumSetting>();
            value = theirs.valueText;
            theirs.settingName.text = title;
            UnityEngine.Object.DestroyImmediate(theirs);

            var original = row.GetComponent<MyButtonSetting>();
            var (background, normal, hover, button) = (original.background, original.defaultColor, original.hoverColor, original.button);
            UnityEngine.Object.DestroyImmediate(original);
            var ours = row.AddComponent<CustomButton>();
            (ours.background, ours.defaultColor, ours.hoverColor, ours.button, ours.colorInited) = (background, normal, hover, button, true);

            // The arrows belonged to the row's old script; now a press anywhere on the row switches it.
            foreach (var graphic in row.transform.Find("Content").gameObject.RuntimeGetComponentsInChildren<Graphic>(true))
            {
                graphic.raycastTarget = false;
            }

            ours.SetOnClickAction(() =>
            {
                setting.Value = !setting.Value;
                onSwitched?.Invoke();
                ModConfig.Save();
                ShowValues();
            });

            return row;
        }
    }
}
