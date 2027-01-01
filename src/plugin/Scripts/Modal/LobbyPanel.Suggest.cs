using System;
using System.Linq;
using Il2CppInterop.Runtime.Attributes;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Button;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Scripts.Modal
{
    /// <summary>A guest's wish for the host's options: one card at a time, where the host is looking anyway, answered with one press.</summary>
    internal partial class LobbyPanel
    {
        private const float SuggestionWidth = 1100f, SuggestionTop = -180f;

        private RectTransform suggestionCard;
        private RawImage suggestionIcon;
        private TextMeshProUGUI suggestionTitle, suggestionHelp;
        private CustomButton suggestionYes, suggestionNo;
        private int shownSuggestion = -1;
        private bool suggestedState;
        private float suggestionAt;

        [HideFromIl2Cpp]
        private void BuildSuggestion(Transform screen)
        {
            suggestionCard = MenuKit.Pinned(screen, "Suggestion", 0.5f, 1f, 0f, SuggestionTop, SuggestionWidth, 92f, Color.clear);
            var card = kit.Card(suggestionCard, "Card", 0f, 0f, SuggestionWidth, 92f);
            suggestionIcon = MenuKit.Box(card, "Icon", 18f, 17f, 58f, 58f, Color.white).GetComponent<RawImage>();
            suggestionTitle = kit.Label(card, "", 92f, 12f, 630f, 36f, 27f, MenuKit.Yellow, TextAlignmentOptions.Left);
            suggestionHelp = kit.Label(card, "", 92f, 48f, 630f, 30f, 21f, Color.white, TextAlignmentOptions.Left);
            suggestionTitle.richText = false; // players choose their names
            ShrinkToFit(suggestionTitle, 18f);
            ShrinkToFit(suggestionHelp, 16f);
            suggestionYes = Add(kit.Button(card, "SuggestionYes", "Turn On", 820f, 15f, () => AnswerSuggestion(true), primary: true, fontSize: 26f, width: 160f));
            suggestionNo = Add(kit.Button(card, "SuggestionNo", "Not Now", 995f, 15f, () => AnswerSuggestion(false), fontSize: 26f, width: 160f));
            Active(suggestionCard.gameObject, false);
        }

        /// <summary>"Ann suggests turning on Endless"</summary>
        private string SuggestionText(int rule)
        {
            var people = transport.Session; // a lambda over a field of this class alone would keep the game from loading it
            var names = Suggestions.Open.Where(s => s.Rule == rule).Select(s => people.NameOf(s.Player)).ToList();
            var who = names.Count < 2 ? names.FirstOrDefault() ?? "" : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";
            return $"{who} suggest{(names.Count < 2 ? "s" : "")} turning {(IsOn(rules[rule]) ? "off" : "on")} {rules[rule].Title}";
        }

        private void RefreshSuggestions(float top)
        {
            var isHost = lobby.IsLocalPlayerHost;
            var known = rules.Count;
            var here = lobby.GetMembers().Select(m => m.ConnectionId).ToHashSet();
            var settled = Suggestions.Settle(s => s.Rule >= known || rules[s.Rule].OfHost == null || IsOn(rules[s.Rule]) == s.On
                || (isHost && (!here.Contains(s.Player) || rules[s.Rule].Fixed?.Invoke() != null)));
            if (!isHost)
            {
                var host = lobby.GetMembers().FirstOrDefault(m => m.IsHost).Name;
                foreach (var done in settled.Where(s => s.Rule < known))
                {
                    Notice($"{host} turned {(done.On ? "on" : "off")} {rules[done.Rule].Title}");
                }

                if (Suggestions.Declined is { } no && no.Rule < rules.Count)
                {
                    Notice($"{host} said not now to {rules[no.Rule].Title}");
                }

                Suggestions.Declined = null;
            }

            var next = isHost && Suggestions.Open.Count > 0 ? Suggestions.Open[0].Rule : -1;
            if (next != shownSuggestion)
            {
                shownSuggestion = next;
                suggestionAt = Time.unscaledTime;
                Active(suggestionCard.gameObject, next >= 0);
                if (next >= 0)
                {
                    suggestedState = Suggestions.Open[0].On;
                    suggestionCard.localScale = Vector3.one * OpenFrom;
                    suggestionIcon.texture = rules[next].Icon();
                    suggestionIcon.enabled = suggestionIcon.texture != null;
                    Text(suggestionHelp, rules[next].Title == "Original game" ? "Without everything that TeamBonk adds to the game." : rules[next].Help);
                    MenuKit.SetLabel(suggestionYes, suggestedState ? "Turn On" : "Turn Off");
                    MenuKit.PlaySelectSfx(); // with the card: the host may be looking at the map or a friend
                }

                window?.FindAllButtonsInWindow();
            }

            if (next >= 0)
            {
                suggestionCard.anchoredPosition = new Vector2(0f, top);
                Text(suggestionTitle, SuggestionText(next));
            }
        }

        private void AnswerSuggestion(bool yes)
        {
            var rule = shownSuggestion;
            if (rule < 0 || Time.unscaledTime < suggestionAt + 0.4f) // it came under a button that was being pressed
            {
                return;
            }

            if (yes)
            {
                Set(rules[rule], suggestedState);
            }
            else
            {
                Suggestions.Decline(rule);
            }

            Refresh();
            Focus();
        }

        // ---------------------------------------------------------------- motion

        private const float OpenSeconds = 0.2f, OpenFrom = 0.92f;

        private Transform openingWindow;
        private CanvasGroup openingGroup;
        private Vector3 openingRest, openingSource;
        private float openingAt;
        private CustomButton pressedButton;

        /// <summary>A window over the lobby grows out of the button that opened it.</summary>
        [HideFromIl2Cpp]
        private void BeginOpening(GameObject screen, Vector3? source)
        {
            FinishOpening();
            if (screen.transform.childCount < 2 || screen.transform.GetChild(0).name != "Fill")
            {
                return; // the whole screen and not a window over it
            }

            openingWindow = screen.transform.GetChild(1);
            openingGroup = screen.GetComponent<CanvasGroup>();
            openingGroup = openingGroup == null ? screen.AddComponent<CanvasGroup>() : openingGroup;
            openingRest = openingWindow.position;
            openingSource = source ?? openingRest;
            openingAt = Time.unscaledTime;
            MoveOpening();
        }

        private void FinishOpening()
        {
            if (openingWindow != null)
            {
                openingWindow.localScale = Vector3.one;
                openingWindow.position = openingRest;
                openingGroup.alpha = 1f;
            }

            openingWindow = null;
        }

        private void MoveOpening()
        {
            if (openingWindow == null)
            {
                return;
            }

            var left = 1f - Mathf.Clamp01((Time.unscaledTime - openingAt) / OpenSeconds);
            if (left <= 0f)
            {
                FinishOpening();
                return;
            }

            var size = 1f - ((1f - OpenFrom) * left * left * left);
            openingWindow.localScale = Vector3.one * size;
            openingWindow.position = openingSource + ((openingRest - openingSource) * size);
            openingGroup.alpha = 1f - (left * left * left);
        }

        /// <summary>Per frame.</summary>
        private void Animate()
        {
            MoveOpening();
            var step = 1f - Mathf.Exp(-20f * Time.unscaledDeltaTime);
            if (shownSuggestion >= 0)
            {
                suggestionCard.localScale = Vector3.Lerp(suggestionCard.localScale, Vector3.one, step);
            }

            if (Input.GetMouseButtonDown(0))
            {
                Release();
                pressedButton = buttons.FirstOrDefault(b => b != null && b.isHovering && b.gameObject.activeInHierarchy && b.state == MyButton.EButtonState.Active && IsMouseOn(b));
            }

            if (pressedButton != null)
            {
                var isDown = Input.GetMouseButton(0) && IsMouseOn(pressedButton);
                pressedButton.transform.localScale = Vector3.Lerp(pressedButton.transform.localScale, Vector3.one * (isDown ? 0.96f : 1f), isDown ? 1f - Mathf.Exp(-40f * Time.unscaledDeltaTime) : step);
                if (!Input.GetMouseButton(0) && pressedButton.transform.localScale.x > 0.999f)
                {
                    Release();
                }
            }
        }

        private void Release()
        {
            if (pressedButton != null)
            {
                pressedButton.transform.localScale = Vector3.one;
            }

            pressedButton = null;
        }

        [HideFromIl2Cpp]
        private static bool IsMouseOn(CustomButton button)
        {
            var canvas = button.GetComponentInParent<Canvas>();
            var camera = canvas == null || canvas.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.rootCanvas.worldCamera;
            return RectTransformUtility.RectangleContainsScreenPoint(button.GetComponent<RectTransform>(), Input.mousePosition, camera);
        }
    }
}
