using System.Collections.Generic;
using System.Linq;
using TeamBonk.Common.Messages;
using TeamBonk.Common.Models;
using TeamBonk.Scripts.Interactables;
using TeamBonk.Scripts.Modal;
using TeamBonk.Scripts.NetPlayer;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// The screen of a player who is down. At the top what happened, with a clock when it is a last stand; at the bottom the bar they
    /// dig themselves out with, the others who dig above it, and who is being watched. The middle stays free: that is where to look.
    /// </summary>
    internal sealed class DownedPanel
    {
        private const float CardHeight = 44f;
        private const float Gap = 8f;
        private const float TitleSize = 46f;
        private const float TitleTop = 215f;
        private const float BannerRoom = 70f;
        private const float ClockMiddle = 205f;
        private const float TitleBelowClock = 316f;
        private const float BarHeight = 48f;
        private const float BarTop = 60f; // the faces are above it
        private const float PopSeconds = 0.4f;
        private const float SlamSeconds = 0.3f;

        private static readonly Color Red = new(1f, 0.3f, 0.25f);

        private readonly IPlayerManagerService players = Plugin.Services.GetRequiredService<IPlayerManagerService>();
        private readonly IEncounterService encounters = Plugin.Services.GetRequiredService<IEncounterService>();
        private readonly RectTransform top;
        private readonly RectTransform bottom;
        private readonly TextMeshProUGUI title;
        private readonly DigBar bar;
        private readonly Card action;
        private readonly Card teammate;
        private readonly Card rewards;
        private readonly Card watched;
        private readonly Card previous;
        private readonly Card next;
        private readonly LastStandClock clock;
        private bool isAnyoneUp;
        private bool wasLastStand;
        private float slammedAt = -10f;
        private int rewardCount;
        private float poppedAt = -10f;

        internal DownedPanel(Transform screen)
        {
            top = Area(screen, 1f, 0f);
            bottom = Area(screen, 0f, 310f); // clear of the item row
            clock = new LastStandClock(screen, top, ClockMiddle, Text(top, 0f, TitleSize));
            title = Text(top, TitleTop, TitleSize);
            title.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            teammate = new Card(top, TitleTop + 70f);
            rewards = new Card(top, TitleTop + 70f);
            bar = new DigBar(bottom, BarTop);
            action = new Card(bottom, BarTop + BarHeight + Gap, false);
            watched = new Card(bottom, BarTop + BarHeight + CardHeight + (2f * Gap));
            previous = new Card(bottom, BarTop + BarHeight + CardHeight + (2f * Gap));
            next = new Card(bottom, BarTop + BarHeight + CardHeight + (2f * Gap));
        }

        /// <summary>The screen it was on went down with its stage.</summary>
        internal bool IsGone => top == null || bottom == null;

        private bool IsLastStand => InteractableReviver.LastStandLeft > 0f && !isAnyoneUp;

        internal bool IsShown => top != null && top.gameObject.activeSelf;

        internal void SetShown(bool isShown)
        {
            top.gameObject.SetActive(isShown);
            bottom.gameObject.SetActive(isShown);
            if (!isShown)
            {
                clock.Stop();
            }
        }

        internal void Remove()
        {
            if (!IsGone)
            {
                clock.Remove();
                Object.Destroy(top.gameObject);
                Object.Destroy(bottom.gameObject);
            }
        }

        private static Texture FaceOf(Player player) => Skins.Icon((ECharacter)player.Character);

        /// <summary>A few times a second: what the cards say.</summary>
        internal void Refresh(uint target, List<Scripts.NetPlayer.NetPlayer> watchable)
        {
            isAnyoneUp = watchable.Count > 0; // known here sooner than from the host
            var me = players.GetLocalPlayer();
            var grave = me == null ? null : InteractableReviver.Of(me.ConnectionId);
            var isLastStand = IsLastStand;
            var isChoosing = encounters.IsWaiting || TeamBreak.IsSomebodyChoosing;

            // Nobody can dig while the game stands still; the banner says why it does.
            if (isChoosing)
            {
                action.Set(null, Color.white, null, "", Color.white);
            }
            else if (grave != null && grave.Helpers > 0)
            {
                action.Set(null, Color.white, null, "Help is here!", MenuKit.Green);
            }
            else if (InteractableReviver.IsOriginal)
            {
                action.Set(null, Color.white, null, "A teammate has to get you out", Color.white);
            }
            else
            {
                action.Set(MyInputManager.IsUsingController() ? MenuKit.ButtonName(MyInputManager.Jump, "Jump") : Card.LeftMouse, Color.white, null, isLastStand ? "Dig! One of you has to get up" : "Dig yourself out", Color.white);
            }

            if (isLastStand || isChoosing)
            {
                teammate.Set(null, Color.white, null, "", Color.white); // they are on the bar
            }
            else
            {
                ShowNearest(grave, watchable);
            }

            var queue = UiManager.Instance.encounterWindows.rewardQueue;
            var count = queue?.Count ?? 0;
            if (count > rewardCount)
            {
                poppedAt = Time.unscaledTime;
                MenuKit.PlaySelectSfx();
            }

            rewardCount = count;
            var canChoose = count > 0 && !isLastStand;
            var canPick = canChoose && Plugin.Services.GetRequiredService<ILobbySettingsService>().NeverPause;
            var (icon, text) = canChoose ? ChoicePrompt.Describe(queue, canPick) : (null, "");
            rewards.Set(canPick ? MenuKit.ButtonName(ChoicePrompt.ActionFor(isDown: true), "Interact") : null, Color.white, icon, text, MenuKit.Yellow);
            Card.PlaceInRow(teammate, rewards);

            bar.SetOthers(players.GetAllPlayersExceptLocal()
                .Select(p => (Player: p, Grave: InteractableReviver.Of(p.ConnectionId)))
                .Where(p => p.Grave != null)
                .Select(p => (p.Player.ConnectionId, FaceOf(p.Player), p.Grave))
                .ToList());

            var other = isAnyoneUp ? players.GetPlayer(target) : null;
            var isOneOfMany = watchable.Count > 1;
            watched.Set(null, Color.white, other == null ? null : FaceOf(other), other == null ? "" : other.Name, PlayerColours.Of(target));

            // On either side of who is being watched: what brings the one before and the one after.
            var isController = MyInputManager.IsUsingController();
            previous.Set(!isOneOfMany ? null : isController ? "<" : "Q", Color.white, null, "", Color.white);
            next.Set(!isOneOfMany ? null : isController ? ">" : "E", Color.white, null, "", Color.white);
            Card.PlaceInRow(previous, watched, next);
        }

        /// <summary>Whether help is on its way.</summary>
        private void ShowNearest(InteractableReviver grave, List<Scripts.NetPlayer.NetPlayer> watchable)
        {
            var nearest = grave == null ? null : watchable.OrderBy(p => Vector3.Distance(p.Model.transform.position, grave.transform.position)).FirstOrDefault();
            var player = nearest == null ? null : players.GetPlayer(nearest.ConnectionId);
            if (player == null)
            {
                teammate.Set(null, Color.white, null, "", Color.white);
                return;
            }

            var metres = Vector3.Distance(nearest.Model.transform.position, grave.transform.position);
            teammate.Set(null, Color.white, FaceOf(player), $"{metres:F0} m", grave.Helpers > 0 ? MenuKit.Green : Color.white);
        }

        /// <summary>Every frame: what moves.</summary>
        internal void Animate()
        {
            var me = players.GetLocalPlayer();
            var grave = me == null ? null : InteractableReviver.Of(me.ConnectionId);
            var isLastStand = IsLastStand;
            Write(title, !isLastStand ? "You are down!" : InteractableReviver.IsFinalStand ? "FINAL STAND" : "LAST STAND");
            if (isLastStand)
            {
                clock.Tick();
            }
            else
            {
                clock.Stop();
            }

            // Under the health bars of bosses, and unless it is a last stand with room for a banner in between.
            var bossesEnd = BossBars.Below(top.parent.GetComponent<RectTransform>());
            var starts = isLastStand ? LastStandClock.Top(ClockMiddle) : TitleTop - BannerRoom;
            var lower = bossesEnd > 0f ? Mathf.Max(0f, bossesEnd + Gap - starts) : 0f;
            top.anchoredPosition = new Vector2(0f, Mathf.MoveTowards(top.anchoredPosition.y, -lower, Time.unscaledDeltaTime * 900f));

            var now = Time.unscaledTime;
            slammedAt = isLastStand && !wasLastStand ? now : slammedAt;
            wasLastStand = isLastStand;
            var slam = 1f - Mathf.Clamp01((now - slammedAt) / SlamSeconds);
            title.transform.localScale = Vector3.one * (1f + (1.4f * slam * slam));
            title.color = Color.Lerp(Red, Color.white, slam);
            title.rectTransform.anchoredPosition = new Vector2(0f, -(isLastStand ? TitleBelowClock : TitleTop) - (TitleSize * 0.65f));

            bar.Animate(grave);
            action.Press(InteractableReviver.IsDigHeld || Mathf.Repeat(now, 0.5f) > 0.4f);
            rewards.Pop(1f - Mathf.Clamp01((now - poppedAt) / PopSeconds));
        }

        private static void Write(TextMeshProUGUI label, string text)
        {
            if (label.text != text)
            {
                label.text = text;
            }
        }

        internal static RectTransform Area(Transform parent, float anchor, float y)
        {
            var rect = new GameObject("TeamBonkDowned").AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, anchor);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, y);
            rect.sizeDelta = new Vector2(800f, 340f);
            return rect;
        }

        private static TextMeshProUGUI Text(Transform parent, float y, float size)
        {
            var label = new GameObject("Text").AddComponent<TextMeshProUGUI>();
            var rect = label.rectTransform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -y);
            rect.sizeDelta = new Vector2(800f, size * 1.3f);
            label.fontSize = size;
            label.alignment = TextAlignmentOptions.Center;
            label.enableWordWrapping = false;
            label.richText = false; // names
            label.raycastTarget = false;
            label.outlineColor = Color.black;
            label.outlineWidth = 0.2f;
            return label;
        }

        /// <summary>One of the thin bordered cards: a key or a number, a face, and a word or two. As wide as it has to be; gone without content.</summary>
        internal sealed class Card
        {
            private const float Pad = 10f;
            private const float Picture = 32f;
            private const float CapSize = 30f;

            /// <summary>As a key: a picture of the mouse.</summary>
            internal const string LeftMouse = "Left click";

            private readonly RectTransform root;
            private readonly RectTransform cap;
            private readonly TextMeshProUGUI capText;
            private readonly RawImage face;
            private readonly TextMeshProUGUI label;
            private readonly float y;
            private float width;

            internal Card(Transform parent, float top, bool hasFrame = true)
            {
                y = -(top + (CardHeight / 2f));
                root = hasFrame ? VotePanel.AddCard(parent, "Card", 0f, 0f, CardHeight, CardHeight) : MenuKit.Box(parent, "Row", 0f, 0f, CardHeight, CardHeight, Color.clear);
                root.anchorMin = root.anchorMax = new Vector2(0.5f, 1f);
                root.pivot = new Vector2(0.5f, 0.5f);
                label = Text(root, 0f, 26f);
                label.alignment = TextAlignmentOptions.Left;
                var place = label.rectTransform;
                place.anchorMin = place.anchorMax = place.pivot = new Vector2(0f, 0.5f);
                cap = MenuKit.KeyCap(label.font, root, Pad, (CardHeight - CapSize) / 2f, CapSize, out capText);
                cap.pivot = new Vector2(0.5f, 0.5f);
                face = MenuKit.Box(root, "Face", 0f, (CardHeight - Picture) / 2f, Picture, Picture, Color.white).GetComponent<RawImage>();
                root.gameObject.SetActive(false);
            }

            internal void Set(string key, Color keyColour, Texture picture, string text, Color colour)
            {
                var isShown = key != null || picture != null || text.Length > 0;
                root.gameObject.SetActive(isShown);
                width = 0f;
                if (!isShown)
                {
                    return;
                }

                var x = Pad;
                cap.gameObject.SetActive(key != null);
                if (key != null)
                {
                    var isMouse = key == LeftMouse;
                    var capWidth = MenuKit.SetKey(cap, capText, isMouse ? "" : key, CapSize);
                    var image = cap.GetComponent<RawImage>();
                    (image.color, image.texture) = (keyColour, isMouse ? Pictures.Mouse(isLeft: true, MenuKit.Green) : null);
                    if (isMouse)
                    {
                        capWidth = CapSize * 11f / 13f;
                        cap.sizeDelta = new Vector2(capWidth, CapSize);
                    }

                    cap.anchoredPosition = new Vector2(x + (capWidth / 2f), -CardHeight / 2f);
                    x += capWidth + Pad;
                }

                face.gameObject.SetActive(picture != null);
                if (picture != null)
                {
                    face.texture = picture;
                    face.rectTransform.anchoredPosition = new Vector2(x, -(CardHeight - Picture) / 2f);
                    x += Picture + Pad;
                }

                Write(label, text);
                label.color = colour;
                var textWidth = text.Length == 0 ? 0f : label.GetPreferredValues(text).x + Pad;
                label.rectTransform.sizeDelta = new Vector2(textWidth, CardHeight);
                label.rectTransform.anchoredPosition = new Vector2(x, 0f);
                width = x + textWidth;
                root.sizeDelta = new Vector2(width, CardHeight);
                root.anchoredPosition = new Vector2(0f, y);
            }

            /// <summary>Side by side, together in the middle.</summary>
            internal static void PlaceInRow(params Card[] cards)
            {
                var shown = cards.Where(c => c.width > 0f).ToList();
                var x = -(shown.Sum(c => c.width) + (Gap * (shown.Count - 1))) / 2f;
                foreach (var card in shown)
                {
                    card.root.anchoredPosition = new Vector2(x + (card.width / 2f), card.y);
                    x += card.width + Gap;
                }
            }

            internal void Press(bool isDown) => cap.localScale = Vector3.one * (isDown ? 0.85f : 1f);

            internal void Pop(float amount) => root.localScale = Vector3.one * (1f + (0.4f * amount));
        }

        /// <summary>How far out of the ground this player is, and above it the faces of the others who dig, each as far along as they are.</summary>
        private sealed class DigBar
        {
            private const float Width = 568f;
            private const float Edge = 8f;
            private const float Length = Width - (2f * Edge);
            private const float Speed = 7f;

            private readonly RectTransform root;
            private readonly RectTransform gain;
            private readonly RectTransform fill;
            private readonly RawImage light;
            private readonly RawImage shade;
            private readonly TextMeshProUGUI percent;
            private readonly Dictionary<uint, Pin> pins = [];
            private float shown;

            internal DigBar(Transform parent, float y)
            {
                root = VotePanel.AddCard(parent, "Dig", 0f, 0f, Width, BarHeight);
                root.anchorMin = root.anchorMax = new Vector2(0.5f, 1f);
                root.pivot = new Vector2(0.5f, 0.5f);
                root.anchoredPosition = new Vector2(0f, -y - (BarHeight / 2f));
                gain = MenuKit.Box(root, "Gain", Edge, Edge, 0f, BarHeight - (2f * Edge), new Color(1f, 0.93f, 0.78f));
                fill = MenuKit.Box(root, "Fill", Edge, Edge, 0f, BarHeight - (2f * Edge), Color.white);
                light = fill.GetComponent<RawImage>();
                var lower = MenuKit.Box(fill, "Shade", 0f, 0f, 0f, 0f, Color.white);
                lower.anchorMin = Vector2.zero;
                lower.anchorMax = new Vector2(1f, 0.3f);
                lower.offsetMin = lower.offsetMax = Vector2.zero;
                shade = lower.GetComponent<RawImage>();
                percent = Text(root, 0f, 30f);
                var place = percent.rectTransform;
                place.anchorMin = place.anchorMax = place.pivot = new Vector2(0.5f, 0.5f);
                place.anchoredPosition = Vector2.zero;
            }

            internal void SetOthers(List<(uint Id, Texture Face, InteractableReviver Grave)> digging)
            {
                foreach (var gone in pins.Keys.Where(id => digging.All(d => d.Id != id)).ToList())
                {
                    pins[gone].Remove();
                    pins.Remove(gone);
                }

                foreach (var (id, face, grave) in digging)
                {
                    if (!pins.TryGetValue(id, out var pin))
                    {
                        pins[id] = pin = new Pin(root, PlayerColours.Of(id), face);
                    }

                    pin.Grave = grave;
                }
            }

            internal void Animate(InteractableReviver grave)
            {
                // Every bit they dig is there at once in a light colour, and the bar follows.
                var done = grave == null ? 0 : grave.Percent;
                shown = Mathf.Min(done / 100f, Mathf.Lerp(shown, done / 100f, Time.unscaledDeltaTime * Speed));
                gain.sizeDelta = new Vector2(Length * Mathf.Clamp01(done / 100f), gain.sizeDelta.y);
                fill.sizeDelta = new Vector2(Length * Mathf.Clamp01(shown), fill.sizeDelta.y);
                var colour = grave != null && grave.Helpers > 0 ? MenuKit.Green : MenuKit.Orange;
                light.color = colour;
                shade.color = new Color(colour.r * 0.8f, colour.g * 0.72f, colour.b * 0.65f);
                Write(percent, grave == null ? "" : $"{done}%{grave.BonusText}");
                foreach (var pin in pins.Values)
                {
                    pin.Animate();
                }
            }

            private sealed class Pin
            {
                private const float Outside = 44f;
                private const float Above = 17f;

                private readonly RectTransform root;
                private float shown;

                internal InteractableReviver Grave { get; set; }

                internal Pin(Transform parent, Color colour, Texture face)
                {
                    root = MenuKit.Box(parent, "Pin", 0f, 0f, Outside, Outside, Color.black);
                    root.anchorMin = root.anchorMax = new Vector2(0f, 1f);
                    root.pivot = new Vector2(0.5f, 0f);
                    MenuKit.Box(root, "Frame", 2f, 2f, Outside - 4f, Outside - 4f, colour);
                    MenuKit.Box(root, "Back", 5f, 5f, Outside - 10f, Outside - 10f, new Color32(0x25, 0x24, 0x28, 0xFF));
                    var picture = MenuKit.Box(root, "Face", 5f, 5f, Outside - 10f, Outside - 10f, Color.white).GetComponent<RawImage>();
                    picture.texture = face;
                    picture.enabled = face != null;
                    for (var step = 0; step < 3; step++)
                    {
                        var width = 18f - (6f * step); // an arrow in steps, as in the game's pictures
                        MenuKit.Box(root, "Edge", ((Outside - width) / 2f) - 2f, Outside + (4f * step), width + 4f, 6f, Color.black);
                        MenuKit.Box(root, "Arrow", (Outside - width) / 2f, Outside + (4f * step), width, 4f, colour);
                    }
                }

                internal void Remove() => Object.Destroy(root.gameObject);

                internal void Animate()
                {
                    if (Grave == null)
                    {
                        return;
                    }

                    shown = Mathf.Lerp(shown, Grave.Shown, Time.unscaledDeltaTime * Speed);
                    root.anchoredPosition = new Vector2(Edge + (Length * Mathf.Clamp01(shown)), Above);
                }
            }
        }
    }
}
