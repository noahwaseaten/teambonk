using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Common;
using TeamBonk.Scripts.Modal;
using TeamBonk.Services;
using TMPro;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// "/afk" for somebody who has to leave their keyboard: the team no longer waits for their choices, votes or Team Bonk, and what they
    /// would have chosen waits for them. Any key brings them back. The other commands are typed here too, see <see cref="Commands"/>.
    /// </summary>
    internal static class Afk
    {
        private const float TypingSeconds = 10f;
        private const float DeafSeconds = 0.5f; // the Enter that sent it
        private const float Width = 620f, Height = 96f, Bottom = 180f;
        private const float RowTop = 56f, RowHeight = 31f, NameWidth = 110f;

        /// <summary>Not Input.anyKeyDown: that can be true while none of them is pressed.</summary>
        private static readonly KeyCode[] keys = System.Enum.GetValues<KeyCode>().Distinct().ToArray();

        internal static bool IsAnyKeyHeld() => keys.Any(k => Input.GetKey(k));

        private static string typed;
        private static float typingUntil;
        private static bool isClosing;
        private static float since;
        private static GameObject panel;
        private static string shown;

        internal static bool IsOn { get; private set; }

        /// <summary>The keyboard writes, also until the last key of it is let go. Runs out by itself: nobody may be left without keys.</summary>
        internal static bool IsTyping => typingUntil > Time.unscaledTime;

        /// <summary>Every frame of a run, also while the game stands still.</summary>
        internal static void Tick()
        {
            if (Plugin.Services.GetRequiredService<IPlayerManagerService>().IsAlone)
            {
                Reset(); // then the pause menu does it
                return;
            }

            Commands.Tick();

            if (IsOn)
            {
                if (WindowFocus.IsInFront && Time.unscaledTime > since + DeafSeconds
                    && (keys.Any(k => Input.GetKeyDown(k)) || (MyInputManager.IsUsingController() && MyInputManager.GetPlayer().GetAnyButtonDown())))
                {
                    IsOn = false;
                    Plugin.Log.LogInfo("[afk] Back.");
                    MenuKit.PlaySelectSfx();
                }
            }
            else if (WindowFocus.IsInFront)
            {
                Type();
            }

            Show(IsOn ? "You're AFK" : IsTyping && !isClosing ? $"/{typed}<color=#F0FF00>_</color>" : null,
                IsOn ? "Press any key to come back" : "There's no such command", IsOn || !IsTyping ? [] : CommandList.Matching(typed));
        }

        private static void Type()
        {
            if (!IsTyping)
            {
                if (Input.GetKeyDown(KeyCode.Slash) || Input.inputString.Contains('/'))
                {
                    (typed, isClosing, typingUntil) = ("", false, Time.unscaledTime + TypingSeconds);
                }

                return;
            }

            if (isClosing)
            {
                typingUntil = IsAnyKeyHeld() ? typingUntil : 0f;
                return;
            }

            foreach (var letter in Input.inputString)
            {
                typingUntil = Time.unscaledTime + TypingSeconds;
                if (letter == '\b')
                {
                    isClosing |= typed.Length == 0;
                    typed = typed.Length == 0 ? "" : typed[..^1];
                }
                else if (letter is '\n' or '\r')
                {
                    Enter();
                    return;
                }
                else if (char.IsLetter(letter) && typed.Length < 12)
                {
                    typed += letter;
                }
            }

            if (Input.GetKeyDown(KeyCode.Tab) && typed.Length > 0 && CommandList.Matching(typed) is { Length: > 0 } matching)
            {
                (typed, typingUntil) = (matching[0].Name, Time.unscaledTime + TypingSeconds);
            }

            isClosing |= Input.GetKeyDown(KeyCode.Escape);
        }

        private static void Enter()
        {
            if (typed.ToLowerInvariant() == "help")
            {
                typed = ""; // which shows them all
                return;
            }

            isClosing = true;
            if (CommandList.Find(typed) is { } command)
            {
                Commands.Run(command);
            }
            else if (typed.Length > 0)
            {
                Banner.ShowNews(new Banner.Message { Title = $"There is no /{typed}", Colour = MenuKit.Red, Detail = "Press / to see them all", At = Banner.Place.Low }, 2.5f);
            }
        }

        internal static void Leave()
        {
            since = Time.unscaledTime;
            IsOn = true;
            MenuKit.PlaySelectSfx();
            Plugin.Log.LogInfo("[afk] The team goes on without this player.");
            Patches.EncounterWindowPatches.PutAway();
            Protection.Stop(); // what was left from a window or a revive: being away must not keep anybody alive, least of all in the final swarm
        }

#if DEBUG
        internal static void TestType() => (typed, isClosing, typingUntil) = ("af", false, Time.unscaledTime + TypingSeconds);
#endif

        internal static void Reset()
        {
            IsOn = false;
            typingUntil = 0f;
            Commands.Reset();
            Show(null, null, []);
        }

        private static void Show(string title, string detail, CommandList.Command[] list)
        {
            if (title == shown && (title == null || panel != null))
            {
                return;
            }

            shown = title;
            if (panel != null)
            {
                Object.Destroy(panel);
            }

            panel = null;
            if (title == null || UiManager.Instance == null || UiManager.Instance.encounterWindows == null)
            {
                return;
            }

            panel = MenuKit.Group(UiManager.Instance.encounterWindows.transform, "TeamBonkAfk");
            var rect = panel.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, Bottom);
            var height = list.Length == 0 ? Height : RowTop + (list.Length * RowHeight) + 16f;
            rect.sizeDelta = new Vector2(Width, height);
            var frame = VotePanel.AddFrame(panel.transform, "Frame", 0f, 0f, Width, height);
            var font = TMP_Settings.defaultFontAsset;
            MenuKit.Label(font, frame, title, 20f, 14f, Width - 40f, 38f, 32f, Color.white, TextAlignmentOptions.Center);
            for (var i = 0; i < list.Length; i++)
            {
                var y = RowTop + (i * RowHeight);
                MenuKit.Label(font, frame, $"/{list[i].Name}", 32f, y, NameWidth, 28f, 22f, MenuKit.Yellow, TextAlignmentOptions.Left);
                MenuKit.Label(font, frame, list[i].Help, 32f + NameWidth, y, Width - 64f - NameWidth, 28f, 22f, Color.white, TextAlignmentOptions.Left);
            }

            if (list.Length == 0)
            {
                MenuKit.Label(font, frame, detail, 20f, 52f, Width - 40f, 28f, 22f, Color.white, TextAlignmentOptions.Center);
            }
        }
    }
}
