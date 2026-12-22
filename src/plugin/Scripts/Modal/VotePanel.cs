using System;
using System.Collections;
using System.Linq;
using Assets.Scripts._Data;
using TeamBonk.Common.Messages;
using TeamBonk.Configuration;
using TeamBonk.Helpers;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using Rewired;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Scripts.Modal
{
    /// <summary>
    /// The team vote as a notice that slides in under the minimap while the fight goes on, laid out like the game's quest pop-up. The
    /// frame exists only in the main menu, so the lobby builds one there and keeps it; every vote shows a copy. Without it (or if
    /// anything in it fails) the question is plain text. Under it hangs a slim strip with the next question, if there is one.
    /// </summary>
    internal sealed class VotePanel
    {
        private const int Slots = 6;
        private const float Width = 320f;
        private const float Height = 112f;
        private const float Margin = 14f;
        private const float BarWidth = Width - (2f * Margin);
        private const float BarHeight = 5f;
        private const float KeyRow = 63f;
        private const float KeySize = 26f;
        private const float BelowMinimap = 430f;
        internal const float SlideSeconds = 0.3f;
        internal const float ResultSeconds = 1.2f;
        private const float StripWidth = Width - 24f;
        private const float StripHeight = 28f;
        private const float UnfoldSeconds = 0.2f;

        private static readonly Color Undecided = new(1f, 1f, 1f, 0.25f);
        private static readonly Color Red = new(0.95f, 0.3f, 0.25f);

        private static GameObject template;

        private readonly float openedAt = Time.unscaledTime;
        private GameObject panel;
        private Transform body;
        private string shownText;
        private int shownNext = -1;
        private float stripOpen;

        internal static void Prepare(MenuKit kit, Transform parent)
        {
            if (template != null)
            {
                return;
            }

            try
            {
                var window = kit.Panel(parent, "TeamBonkVote", 0f, 0f, Width, Height);
                var root = window.parent.gameObject;
                root.SetActive(false);

                kit.Portrait(window, Margin, 12f, 46f);
                Label(window, "Name", 68f, 12f, Width - 68f - Margin, 20f, MenuKit.Yellow);
                Label(window, "Question", 68f, 34f, Width - 68f - Margin, 22f, Color.white);
                Label(window, "Prompt", Margin, KeyRow + 1f, 170f, 20f, Color.white);

                for (var i = 0; i < Slots; i++)
                {
                    MenuKit.Box(window, "Voter" + i, Width - Margin - 14f - (i * 19f), KeyRow + 6f, 14f, 14f, Undecided);
                }

                MenuKit.Box(window, "TimeBack", Margin, 94f, BarWidth, BarHeight, new Color(0f, 0f, 0f, 0.5f));
                MenuKit.Box(window, "Time", Margin, 94f, BarWidth, BarHeight, MenuKit.Blue);
                MenuKit.Box(window, "Hold", Margin, 94f, 0f, BarHeight, Red);

                var strip = MenuKit.Box(window, "Strip", 12f, Height, StripWidth, StripHeight, new Color(0f, 0f, 0f, 0.8f));
                MenuKit.Box(strip, "Face", 4f, 4f, 20f, 20f, Color.white);
                Label(strip, "Next", 31f, 2f, StripWidth - 31f - 44f, 17f, Color.white);
                Label(strip, "More", StripWidth - 40f, 2f, 34f, 17f, MenuKit.Yellow);
                strip.Find("More").GetComponent<TextMeshProUGUI>().alignment = TextAlignmentOptions.Right;

                var rect = root.GetComponent<RectTransform>();
                rect.SetParent(null, false);
                rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one; // the top right corner
                UnityEngine.Object.DontDestroyOnLoad(root);
                template = root;

                void Label(Transform parent, string name, float x, float y, float width, float size, Color color)
                {
                    var label = kit.Label(parent, "", x, y, width, 24f, size, color, TextAlignmentOptions.Left);
                    label.gameObject.name = name;
                    label.richText = false; // players choose their names
                    label.enableWordWrapping = false;
                    label.enableAutoSizing = true;
                    label.fontSizeMin = 13f;
                    label.fontSizeMax = size;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[vote] no notice, votes will be shown as text: {ex}");
            }
        }

        internal VotePanel(VoteState vote)
        {
            if (template == null)
            {
                return;
            }

            try
            {
                panel = UnityEngine.Object.Instantiate(template, UiManager.Instance.encounterWindows.transform, false);
                body = panel.transform.Find("Body");
                Text("Name").text = NameOf(vote.AskedBy);
                Text("Question").text = TeamVote.Question(vote.Topic);

                ShowFace("Portrait/Icon", vote.AskedBy);

                for (var i = 0; i < Slots; i++)
                {
                    body.Find("Voter" + i).gameObject.SetActive(i < vote.Voters.Length);
                }

                ShowNext(vote);
                Slide(0f);
                panel.SetActive(true);
                AddKeys();
                MenuKit.PlaySelectSfx();
            }
            catch (Exception ex)
            {
                GiveUp(ex);
            }
        }

        private void ShowFace(string image, uint player)
        {
            var asker = Plugin.Services.GetRequiredService<IPlayerManagerService>().GetPlayer(player);
            if (asker != null && Plugin.Instance.CharactersIcon.TryGetValue((ECharacter)asker.Character, out var icon) && icon != null)
            {
                body.Find(image).GetComponent<RawImage>().texture = icon.texture;
            }
        }

        /// <summary>Who wants what next, and how many more wait behind that. Unfolds from the notice, and only when there is something.</summary>
        private void ShowNext(VoteState vote)
        {
            var next = vote.Waiting == 0 ? 0 : HashCode.Combine(vote.Waiting, vote.NextTopic, vote.NextBy);
            if (next != shownNext && vote.Waiting > 0)
            {
                ShowFace("Strip/Face", vote.NextBy);
                Text("Strip/Next").text = $"Next: {TeamVote.Short(vote.NextTopic)}";
                Text("Strip/More").text = vote.Waiting > 1 ? $"+{vote.Waiting - 1}" : "";
            }

            shownNext = next;
            stripOpen = Mathf.MoveTowards(stripOpen, vote.Waiting > 0 ? 1f : 0f, Time.unscaledDeltaTime / UnfoldSeconds);
            var strip = body.Find("Strip");
            strip.gameObject.SetActive(stripOpen > 0f);
            strip.localScale = new Vector3(1f, stripOpen, 1f);
        }

        /// <summary>The player's own keys; on a controller a tap and a hold of the interact button.</summary>
        private static (string Yes, string No) KeyNames()
        {
            if (!MyInputManager.IsUsingController())
            {
                return (ModConfig.VoteYesKey.Value.ToString(), ModConfig.VoteNoKey.Value.ToString());
            }

            var map = MyInputManager.GetPlayer().controllers.maps.GetFirstElementMapWithAction(ControllerType.Joystick, MyInputManager.Interact, true);
            return (map == null ? "Interact" : map.elementIdentifierName, "Hold");
        }

        private void AddKeys()
        {
            var (yes, no) = KeyNames();
            var row = MenuKit.Box(body, "Keys", Margin, KeyRow, 1f, KeySize, Color.clear);
            var x = AddKey(row, 0f, yes, "Yes", MenuKit.Green);
            AddKey(row, x + 12f, no, "No", Red);
        }

        /// <summary>A key cap and what it does. Returns where it ends.</summary>
        private float AddKey(Transform row, float x, string key, string meaning, Color color)
        {
            var font = Text("Prompt").font;
            var cap = MenuKit.Box(row, "Cap", x, 0f, KeySize, KeySize, Color.white);
            var name = MenuKit.Label(font, cap, key, 0f, 0f, KeySize, KeySize, 18f, Color.black, TextAlignmentOptions.Center);
            name.enableWordWrapping = false;
            var width = Mathf.Max(KeySize, name.GetPreferredValues(key).x + 10f);
            cap.sizeDelta = name.rectTransform.sizeDelta = new Vector2(width, KeySize);

            x += width + 6f;
            var label = MenuKit.Label(font, row, meaning, x, 0f, 60f, KeySize, 20f, color, TextAlignmentOptions.Left);
            label.enableWordWrapping = false;
            return x + label.GetPreferredValues(meaning).x;
        }

        /// <param name="timeLeft">1 to 0</param>
        /// <param name="hold">0 to 1: how far the button has been held towards a no</param>
        /// <param name="visible">Not on top of a reward window</param>
        internal void Refresh(VoteState vote, bool canAnswer, float timeLeft, float hold, bool visible)
        {
            if (panel == null)
            {
                var (yes, no) = KeyNames();
                ShowText(visible ? $"{NameOf(vote.AskedBy)}: {TeamVote.Question(vote.Topic)}\n"
                    + (canAnswer ? $"{yes}: yes     {no}: no" : $"{vote.Yes.Length} yes, {vote.No.Length} no")
                    + (vote.Waiting > 0 ? $"\nNext: {TeamVote.Short(vote.NextTopic)}" : "") : "");
                return;
            }

            try
            {
                panel.SetActive(visible);
                Slide((Time.unscaledTime - openedAt) / SlideSeconds);
                ShowVotes(vote);
                ShowNext(vote);
                Text("Prompt").text = canAnswer ? "" : "Waiting...";
                body.Find("Keys").gameObject.SetActive(canAnswer);
                Bar("Time", timeLeft);
                Bar("Hold", hold);
            }
            catch (Exception ex)
            {
                GiveUp(ex);
            }
        }

        /// <summary>Says how it ended, then slides out by itself.</summary>
        internal void Finish(VoteState vote, bool? passed)
        {
            if (passed == null)
            {
                Close();
                return;
            }

            CoroutineRunner.Instance.Run(ShowResult(vote, passed.Value));
        }

        private IEnumerator ShowResult(VoteState vote, bool passed)
        {
            var text = passed ? "The team agrees!" : "The team said no";
            if (panel == null)
            {
                ShowText(text);
            }
            else
            {
                panel.SetActive(true);
                Slide(1f); // all had said yes while it waited in line: decided before it could slide in
                ShowVotes(vote);
                body.Find("Keys").gameObject.SetActive(false);
                Bar("Hold", 0f);
                Bar("Time", 1f);
                body.Find("Time").GetComponent<RawImage>().color = passed ? MenuKit.Green : Red;
                Text("Prompt").text = text;
                Text("Prompt").color = passed ? MenuKit.Green : Red;
            }

            yield return new WaitForSecondsRealtime(ResultSeconds);
            for (var t = 1f; t > 0f && panel != null; t -= Time.unscaledDeltaTime / SlideSeconds)
            {
                Slide(t);
                yield return null;
            }

            Close();
        }

        private TextMeshProUGUI Text(string name) => body.Find(name).GetComponent<TextMeshProUGUI>();

        private void Bar(string name, float part) =>
            body.Find(name).GetComponent<RectTransform>().sizeDelta = new Vector2(BarWidth * Mathf.Clamp01(part), BarHeight);

        /// <summary>From beyond the edge of the screen (0) to its place (1), fast first and then settling.</summary>
        private void Slide(float t)
        {
            var left = 1f - Mathf.Clamp01(t);
            panel.GetComponent<RectTransform>().anchoredPosition = new Vector2(-20f + ((Width + 40f) * left * left * left), -BelowMinimap);
        }

        private void ShowVotes(VoteState vote)
        {
            for (var i = 0; i < Mathf.Min(vote.Voters.Length, Slots); i++)
            {
                body.Find("Voter" + i).GetComponent<RawImage>().color =
                    i < vote.Yes.Length ? MenuKit.Green : i < vote.Yes.Length + vote.No.Length ? Red : Undecided;
            }
        }

        private void ShowText(string text)
        {
            if (text != shownText)
            {
                shownText = text;
                ScreenTextHelper.Show(text, new Vector2(0f, -200f), fade: false);
            }
        }

        private void GiveUp(Exception ex)
        {
            Plugin.Log.LogWarning($"[vote] the notice failed, showing text: {ex}");
            Close();
        }

        internal void Close()
        {
            if (panel != null)
            {
                UnityEngine.Object.Destroy(panel);
                panel = null;
            }

            if (shownText != null)
            {
                ScreenTextHelper.ClearIf(shownText);
                shownText = null;
            }
        }

        private static string NameOf(uint player) =>
            Plugin.Services.GetRequiredService<IPlayerManagerService>().GetPlayer(player)?.Name ?? "A teammate";
    }
}
