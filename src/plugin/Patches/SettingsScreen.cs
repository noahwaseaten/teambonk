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
    /// <summary>Our one setting that is worth changing in the middle of a run, as a row like the others in the game's own settings.</summary>
    [HarmonyPatch(typeof(Settings))]
    internal static class SettingsScreenPatches
    {
        private const string RowName = "TeamBonkFade", HeaderName = "TeamBonkHeader";

        private static TextMeshProUGUI value;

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

                if (__instance.gameContent.Find(RowName) == null)
                {
                    AddRow(__instance);
                }

                ShowValue(); // the lobby has the same switch
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[settings] no row for teammates' attacks, the lobby still has it: {ex}");
            }
        }

        private static void ShowValue() => value.text = ModConfig.FadeTeammateAttacks.Value ? "On" : "Off";

        private static void AddRow(Settings settings)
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
            var row = MakeRow(settings, holder.transform);
            header.transform.SetParent(content, false);
            row.transform.SetParent(content, false);
            UnityEngine.Object.Destroy(holder);

            // First, so that nobody has to scroll for it.
            header.transform.SetSiblingIndex(0);
            row.transform.SetSiblingIndex(1);
            settings.gameContentNav?.Refresh();
        }

        private static GameObject MakeRow(Settings settings, Transform holder)
        {
            var row = UnityEngine.Object.Instantiate(settings.enumPrefab, holder, false);
            row.name = RowName;

            var setting = row.GetComponent<EnumSetting>();
            value = setting.valueText;
            setting.settingName.text = "Fade teammates' attacks";
            UnityEngine.Object.DestroyImmediate(setting);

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
                ModConfig.FadeTeammateAttacks.Value = !ModConfig.FadeTeammateAttacks.Value;
                ModConfig.Save();
                TeammateLook.Switched();
                ShowValue();
            });

            return row;
        }
    }
}
