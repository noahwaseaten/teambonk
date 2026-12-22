using System;
using System.Linq;
using Assets.Scripts._Data;
using TeamBonk.Common.Messages;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Button;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Scripts.Modal
{
    /// <summary>
    /// The team vote, in the menu's own window, buttons and portrait frames. Those exist only in the main menu, so the lobby builds
    /// one panel there and keeps it; every vote shows a copy. Without it (or if anything in it fails) the question is plain text.
    /// </summary>
    internal sealed class VotePanel
    {
        private const string Title = "Team vote";
        private const int Slots = 6;
        private const float Width = 640f;
        private const float SlotSize = 76f;
        private const float SlotStep = 96f;

        private static readonly Color Undecided = new(1f, 1f, 1f, 0.25f);

        private static GameObject template;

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
                var root = MenuKit.Group(parent, "TeamBonkVote");
                var window = kit.Window(root.transform, Title, 0f, 130f, Width, 440f, () => { }, out _);
                UnityEngine.Object.DestroyImmediate(window.parent.Find("Header/Header/B_Back").gameObject);

                Name(kit.Label(window, "", 20f, 14f, Width - 40f, 46f, 36f, Color.white, TextAlignmentOptions.Top), "Question");
                Name(kit.Label(window, "", 20f, 60f, Width - 40f, 30f, 22f, MenuKit.Soft, TextAlignmentOptions.Top), "Detail");

                for (var i = 0; i < Slots; i++)
                {
                    var slot = MenuKit.Box(window, "Voter" + i, i * SlotStep, 104f, SlotSize, SlotSize, Undecided);
                    kit.Portrait(slot, 4f, 4f, SlotSize - 8f);
                }

                Decoration(kit.Button(window, "Yes", "YES", 190f, 202f, () => { }, primary: true));
                Decoration(kit.Button(window, "No", "NO", 450f, 202f, () => { }));
                kit.Label(window, "Move left or left click", 40f, 278f, 300f, 26f, 18f, MenuKit.Soft, TextAlignmentOptions.Top);
                kit.Label(window, "Move right or right click", 300f, 278f, 300f, 26f, 18f, MenuKit.Soft, TextAlignmentOptions.Top);

                MenuKit.Box(window, "TimeBack", 20f, 330f, Width - 40f, 10f, new Color(0f, 0f, 0f, 0.5f));
                MenuKit.Box(window, "Time", 20f, 330f, Width - 40f, 10f, MenuKit.Blue);

                root.SetActive(false);
                root.transform.SetParent(null, false);
                UnityEngine.Object.DontDestroyOnLoad(root);
                template = root;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[vote] no panel, votes will be shown as text: {ex}");
            }
        }

        private static void Name(Component label, string name) => label.gameObject.name = name;

        /// <summary>Looks only: a vote is answered without a cursor, and nothing may take the focus in the middle of a run.</summary>
        private static void Decoration(CustomButton button)
        {
            var clickable = button.GetComponentInChildren<UnityEngine.UI.Button>(true);
            UnityEngine.Object.DestroyImmediate(button);
            if (clickable != null)
            {
                UnityEngine.Object.DestroyImmediate(clickable);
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
                panel = UnityEngine.Object.Instantiate(template, UiManager.Instance.transform, false);
                panel.transform.SetAsLastSibling();
                body = panel.transform.Find(Title + "/Body");
                body.Find("Question").GetComponent<TextMeshProUGUI>().text = TeamVote.Question(vote.Topic);
                body.Find("Detail").GetComponent<TextMeshProUGUI>().text = $"Asked by {NameOf(vote.AskedBy)}. {TeamVote.Meaning(vote.Topic)}.";

                var count = Mathf.Min(vote.Voters.Length, Slots);
                var left = (Width - ((count - 1) * SlotStep) - SlotSize) / 2f;
                for (var i = 0; i < Slots; i++)
                {
                    var slot = body.Find("Voter" + i);
                    slot.gameObject.SetActive(i < count);
                    if (i >= count)
                    {
                        continue;
                    }

                    var rect = slot.GetComponent<RectTransform>();
                    rect.anchoredPosition = new Vector2(left + (i * SlotStep), rect.anchoredPosition.y);
                    var player = Plugin.Services.GetRequiredService<IPlayerManagerService>().GetPlayer(vote.Voters[i]);
                    if (player != null && Plugin.Instance.CharactersIcon.TryGetValue((ECharacter)player.Character, out var icon) && icon != null)
                    {
                        slot.Find("Portrait/Icon").GetComponent<RawImage>().texture = icon.texture;
                    }
                }

                body.Find("Yes").gameObject.AddComponent<CanvasGroup>();
                body.Find("No").gameObject.AddComponent<CanvasGroup>();
                panel.SetActive(true);
            }
            catch (Exception ex)
            {
                GiveUp(ex);
            }
        }

        /// <param name="timeLeft">1 to 0</param>
        internal void Refresh(VoteState vote, uint me, float timeLeft)
        {
            if (panel == null)
            {
                ShowText(vote, me);
                return;
            }

            try
            {
                for (var i = 0; i < Mathf.Min(vote.Voters.Length, Slots); i++)
                {
                    var id = vote.Voters[i];
                    body.Find("Voter" + i).GetComponent<RawImage>().color =
                        vote.Yes.Contains(id) ? MenuKit.Green : vote.No.Contains(id) ? new Color(0.95f, 0.3f, 0.25f) : Undecided;
                }

                body.Find("Yes").GetComponent<CanvasGroup>().alpha = CanStillSay(vote.Yes, vote, me) ? 1f : 0.3f;
                body.Find("No").GetComponent<CanvasGroup>().alpha = CanStillSay(vote.No, vote, me) ? 1f : 0.3f;
                var time = body.Find("Time").GetComponent<RectTransform>();
                time.sizeDelta = new Vector2((Width - 40f) * timeLeft, time.sizeDelta.y);
            }
            catch (Exception ex)
            {
                GiveUp(ex);
            }
        }

        /// <summary>Before answering both are lit, afterwards only the answer.</summary>
        private static bool CanStillSay(uint[] side, VoteState vote, uint me) =>
            side.Contains(me) || (vote.Voters.Contains(me) && !vote.Yes.Contains(me) && !vote.No.Contains(me));

        private void ShowText(VoteState vote, uint me)
        {
            var isOpenForMe = CanStillSay(vote.Yes, vote, me) && CanStillSay(vote.No, vote, me);
            var text = $"{NameOf(vote.AskedBy)} asks: {TeamVote.Question(vote.Topic)}\n"
                + (isOpenForMe ? "Left: yes     Right: no" : $"{vote.Yes.Length} yes, {vote.No.Length} no");
            if (text != shownText)
            {
                shownText = text;
                ScreenTextHelper.Show(text, new Vector2(0f, 200f), fade: false);
            }
        }

        private void GiveUp(Exception ex)
        {
            Plugin.Log.LogWarning($"[vote] the panel failed, showing text: {ex}");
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
