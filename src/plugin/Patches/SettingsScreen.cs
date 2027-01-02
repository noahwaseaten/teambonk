using System;
using System.Linq;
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
        private const string FadeRow = "TeamBonkFade", VoteRow = "TeamBonkVote", SteamRow = "TeamBonkSteam", BetaRow = "TeamBonkBeta", ReportRow = "TeamBonkReport", HeaderName = "TeamBonkHeader",
            AimRow = "TeamBonkAim", CardsRow = "TeamBonkCards", BonkKeyRow = "TeamBonkBonkKey", PingKeyRow = "TeamBonkPingKey";

        private static TextMeshProUGUI fade, vote, steam, beta, report, aim, cards, bonkKey, pingKey;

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
            if (beta != null)
            {
                beta.text = ModConfig.BetaVersions.Value ? "On" : "Off";
            }

            aim.text = ModConfig.AimMode.Value ? "On" : "Off";
            cards.text = ModConfig.SmallCards.Value ? "On" : "Off";
            bonkKey.text = KeyName(ModConfig.TeamBonkKey.Value);
            pingKey.text = KeyName(ModConfig.PingKey.Value);
            report.text = "Copy Log";
        }

        private static string KeyName(KeyCode key) => key switch
        {
            KeyCode.Mouse2 => "Middle Mouse",
            > KeyCode.Mouse2 and <= KeyCode.Mouse6 => $"Mouse {key - KeyCode.Mouse0 + 1}",
            >= KeyCode.Alpha0 and <= KeyCode.Alpha9 => $"{key - KeyCode.Alpha0}",
            _ => key.ToString(),
        };

        private static TextMeshProUGUI asking;
        private static float askedAt;

        /// <summary>The next key that is pressed. Left and right click pick, vote and aim, and Escape leaves it as it was.</summary>
        private static void AskForKey(BepInEx.Configuration.ConfigEntry<KeyCode> setting, TextMeshProUGUI value)
        {
            // The key that was just chosen can press the row again, if it is the one for that in a menu.
            if (asking != null || Time.unscaledTime < askedAt + 0.3f)
            {
                return;
            }

            CoroutineRunner.Instance.Run(Asking(setting, value));
        }

        private static System.Collections.IEnumerator Asking(BepInEx.Configuration.ConfigEntry<KeyCode> setting, TextMeshProUGUI value)
        {
            asking = value;
            value.text = "Press a Key";
            yield return null; // the press that started it
            while (value != null && value.gameObject.activeInHierarchy && !Input.GetKeyDown(KeyCode.Escape))
            {
                var pressed = Keys.FirstOrDefault(Input.GetKeyDown);
                if (pressed != KeyCode.None)
                {
                    setting.Value = pressed;
                    ModConfig.Save();
                    break;
                }

                yield return null;
            }

            asking = null;
            askedAt = Time.unscaledTime;
            if (value != null)
            {
                value.text = KeyName(setting.Value);
            }
        }

        private static readonly KeyCode[] Keys = Enum.GetValues<KeyCode>()
            .Where(k => k is not (KeyCode.None or KeyCode.Escape or KeyCode.Mouse0 or KeyCode.Mouse1) && k < KeyCode.JoystickButton0).Distinct().ToArray();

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
            var rows = new System.Collections.Generic.List<GameObject>
            {
                header,
                Switch(settings, holder.transform, FadeRow, "Fade teammates' attacks", ModConfig.FadeTeammateAttacks, TeammateLook.Switched, out fade),
                Switch(settings, holder.transform, CardsRow, "Small teammate cards", ModConfig.SmallCards, () =>
                {
                    if (Plugin.Instance.NetPlayersDisplayer != null)
                    {
                        Plugin.Instance.NetPlayersDisplayer.RescaleAndRepositionAllCards();
                    }
                }, out cards),
                Switch(settings, holder.transform, AimRow, "Aim at one enemy", ModConfig.AimMode, null, out aim),
                Switch(settings, holder.transform, VoteRow, "Vote with", ModConfig.VoteWithMouse, null, out vote),
                MakeRow(settings, holder.transform, BonkKeyRow, "Team Bonk key", () => AskForKey(ModConfig.TeamBonkKey, bonkKey), out bonkKey),
                MakeRow(settings, holder.transform, PingKeyRow, "Ping key", () => AskForKey(ModConfig.PingKey, pingKey), out pingKey),
                // A session that is already open goes on as it was made.
                Switch(settings, holder.transform, SteamRow, "Steam only", ModConfig.SteamOnly, () => ModConfig.SteamOnlyChosen.Value = true, out steam),
            };
            beta = null;
            if (UpdateCheck.HasBetas)
            {
                rows.Add(Switch(settings, holder.transform, BetaRow, "Beta versions", ModConfig.BetaVersions, UpdateCheck.AskAgain, out beta));
            }

            rows.Add(MakeRow(settings, holder.transform, ReportRow, "Report a problem", CopyReport, out report));

            // First, so that nobody has to scroll for it.
            for (var i = 0; i < rows.Count; i++)
            {
                rows[i].transform.SetParent(content, false);
                rows[i].transform.SetSiblingIndex(i);
            }

            UnityEngine.Object.Destroy(holder);
            settings.gameContentNav?.Refresh();
        }

        private static void CopyReport()
        {
            try
            {
                report.text = Report.Copy() ? "Copied" : "Saved";
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[report] not made: {ex}");
                report.text = "Didn't work";
            }
        }

        private static GameObject Switch(Settings settings, Transform holder, string name, string title, BepInEx.Configuration.ConfigEntry<bool> setting,
            Action onSwitched, out TextMeshProUGUI value) => MakeRow(settings, holder, name, title, () =>
        {
            setting.Value = !setting.Value;
            onSwitched?.Invoke();
            ModConfig.Save();
            ShowValues();
        }, out value);

        private static GameObject MakeRow(Settings settings, Transform holder, string name, string title, Action onPress, out TextMeshProUGUI value)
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

            ours.SetOnClickAction(onPress);
            return row;
        }
    }
}
