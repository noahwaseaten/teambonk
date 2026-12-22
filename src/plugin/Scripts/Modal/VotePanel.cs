using System;
using System.Collections;
using System.Linq;
using Assets.Scripts._Data;
using TeamBonk.Common.Messages;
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
    /// anything in it fails) the question is plain text.
    /// </summary>
    internal sealed class VotePanel
    {
        private const int Slots = 6;
        private const float Width = 480f;
        private const float Height = 172f;
        private const float BarWidth = Width - 32f;
        private const float BelowMinimap = 430f;
        private const float SlideSeconds = 0.3f;
        private const float ResultSeconds = 1.2f;

        private static readonly Color Undecided = new(1f, 1f, 1f, 0.25f);
        private static readonly Color Red = new(0.95f, 0.3f, 0.25f);

        private static GameObject template;

        private readonly float openedAt = Time.unscaledTime;
        private GameObject panel;
        private Transform body;
        private string shownText;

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

                kit.Portrait(window, 16f, 14f, 80f);
                Label("Name", 20f, 30f, 26f, MenuKit.Yellow);
                Label("Question", 54f, 30f, 24f, Color.white);
                var prompt = kit.Label(window, "", 70f, 108f, 270f, 28f, 23f, Color.white, TextAlignmentOptions.Left);
                prompt.gameObject.name = "Prompt";

                for (var i = 0; i < Slots; i++)
                {
                    MenuKit.Box(window, "Voter" + i, Width - 16f - 22f - (i * 28f), 111f, 22f, 22f, Undecided);
                }

                MenuKit.Box(window, "TimeBack", 16f, 148f, BarWidth, 8f, new Color(0f, 0f, 0f, 0.5f));
                MenuKit.Box(window, "Time", 16f, 148f, BarWidth, 8f, MenuKit.Blue);
                MenuKit.Box(window, "Hold", 16f, 148f, 0f, 8f, Red);

                var rect = root.GetComponent<RectTransform>();
                rect.SetParent(null, false);
                rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one; // the top right corner
                UnityEngine.Object.DontDestroyOnLoad(root);
                template = root;

                void Label(string name, float y, float height, float size, Color color)
                {
                    var label = kit.Label(window, "", 112f, y, Width - 128f, height, size, color, TextAlignmentOptions.Left);
                    label.gameObject.name = name;
                    label.richText = false; // players choose their names
                    label.enableWordWrapping = false;
                    label.enableAutoSizing = true;
                    label.fontSizeMin = 14f;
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
                Text("Question").text = "wants to " + TeamVote.Wish(vote.Topic);

                var asker = Plugin.Services.GetRequiredService<IPlayerManagerService>().GetPlayer(vote.AskedBy);
                if (asker != null && Plugin.Instance.CharactersIcon.TryGetValue((ECharacter)asker.Character, out var icon) && icon != null)
                {
                    body.Find("Portrait/Icon").GetComponent<RawImage>().texture = icon.texture;
                }

                for (var i = 0; i < Slots; i++)
                {
                    body.Find("Voter" + i).gameObject.SetActive(i < vote.Voters.Length);
                }

                Slide(0f);
                panel.SetActive(true);
                AddKey();
                MenuKit.PlaySelectSfx();
            }
            catch (Exception ex)
            {
                GiveUp(ex);
            }
        }

        /// <summary>A key cap with the player's own key, or the button of their controller.</summary>
        private void AddKey()
        {
            var type = MyInputManager.IsUsingController() ? ControllerType.Joystick : ControllerType.Keyboard;
            var map = MyInputManager.GetPlayer().controllers.maps.GetFirstElementMapWithAction(type, MyInputManager.Interact, true);
            var key = MenuKit.Box(body, "Key", 16f, 106f, 32f, 32f, Color.white);
            var label = MenuKit.Label(Text("Prompt").font, key, map == null ? "Interact" : map.elementIdentifierName, 0f, 0f, 32f, 32f, 22f, Color.black,
                TextAlignmentOptions.Center);
            label.enableWordWrapping = false;
            var width = Mathf.Max(32f, label.GetPreferredValues(label.text).x + 14f);
            key.sizeDelta = label.rectTransform.sizeDelta = new Vector2(width, 32f);
            Text("Prompt").rectTransform.anchoredPosition = new Vector2(16f + width + 10f, -108f);
        }

        /// <param name="timeLeft">1 to 0</param>
        /// <param name="hold">0 to 1: how far the button has been held towards a no</param>
        /// <param name="visible">Not on top of a reward window</param>
        internal void Refresh(VoteState vote, bool canAnswer, float timeLeft, float hold, bool visible)
        {
            if (panel == null)
            {
                ShowText(visible ? $"{NameOf(vote.AskedBy)} wants to {TeamVote.Wish(vote.Topic)}\n"
                    + (canAnswer ? "Interact: yes     Hold it: no" : $"{vote.Yes.Length} yes, {vote.No.Length} no") : "");
                return;
            }

            try
            {
                panel.SetActive(visible);
                Slide((Time.unscaledTime - openedAt) / SlideSeconds);
                ShowVotes(vote);
                Text("Prompt").text = canAnswer ? "Yes   (hold: No)" : "Waiting for the team";
                ShowKey(canAnswer);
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
            var text = !passed ? "The team said no" : TeamVote.IsForStage(vote.Topic) ? "Yes to all on this stage!" : "The team agrees!";
            if (panel == null)
            {
                ShowText(text);
            }
            else
            {
                panel.SetActive(true);
                ShowVotes(vote);
                ShowKey(false);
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

        private void ShowKey(bool visible)
        {
            var key = body.Find("Key");
            if (key.gameObject.activeSelf && !visible)
            {
                Text("Prompt").rectTransform.anchoredPosition = new Vector2(16f, -108f);
            }

            key.gameObject.SetActive(visible);
        }

        private void Bar(string name, float part) =>
            body.Find(name).GetComponent<RectTransform>().sizeDelta = new Vector2(BarWidth * Mathf.Clamp01(part), 8f);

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
