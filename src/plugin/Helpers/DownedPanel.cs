using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Utility;
using TeamBonk.Common.Messages;
using TeamBonk.Common.Models;
using TeamBonk.Scripts.Interactables;
using TeamBonk.Scripts.Modal;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// The screen of a player who is down. Their face in the circle that fills, the key to press, who is near, and what waits to be
    /// picked: a card with a picture for each, in place of sentences. At the bottom, who is being watched.
    /// </summary>
    internal sealed class DownedPanel
    {
        private const float CircleSize = 132f;
        private const float FaceSize = 82f;
        private const float CardHeight = 44f;
        private const float Gap = 8f;
        private const float BarWidth = 260f;
        private const float HurrySeconds = 3f;
        private const float PopSeconds = 0.4f;

        private static readonly Color Red = new(1f, 0.3f, 0.25f);

        private readonly IPlayerManagerService players = Plugin.Services.GetRequiredService<IPlayerManagerService>();
        private readonly IEncounterService encounters = Plugin.Services.GetRequiredService<IEncounterService>();
        private readonly RectTransform top;
        private readonly RectTransform bottom;
        private readonly RectTransform circle;
        private readonly TextMeshProUGUI title;
        private readonly TextMeshProUGUI percent;
        private readonly Card action;
        private readonly Card teammate;
        private readonly Card rewards;
        private readonly Card watched;
        private readonly Card previous;
        private readonly Card next;
        private readonly RectTransform bar;
        private readonly RectTransform barFill;
        private readonly RawImage face;
        private readonly RawImage edges;
        private static Texture2D edgesLook;
        private int beatSecond;
        private Image fill;
        private int rewardCount;
        private float poppedAt = -10f;

        internal DownedPanel(Transform screen)
        {
            top = Area(screen, 1f, -215f);
            bottom = Area(screen, 0f, 220f);
            title = Text(top, 0f, 46f);
            circle = Area(top, 1f, -58f);
            circle.sizeDelta = Vector2.one * CircleSize;
            percent = Text(top, 192f, 26f);
            action = new Card(top, 232f);
            teammate = new Card(top, 232f + CardHeight + Gap);
            rewards = new Card(top, 232f + CardHeight + Gap);
            watched = new Card(bottom, 0f);
            previous = new Card(bottom, 0f);
            next = new Card(bottom, 0f);
            bar = MenuKit.Box(top, "Time", (800f - BarWidth) / 2f, 47f, BarWidth, 8f, new Color(0f, 0f, 0f, 0.7f));
            barFill = MenuKit.Box(bar, "Left", 0f, 0f, BarWidth, 8f, Color.white);

            face = MenuKit.Box(circle, "Face", (CircleSize - FaceSize) / 2f, (CircleSize - FaceSize) / 2f, FaceSize, FaceSize, Color.white).GetComponent<RawImage>();
            edges = MenuKit.Box(screen, "TeamBonkEdges", 0f, 0f, 0f, 0f, Color.clear).GetComponent<RawImage>();
            edges.texture = Edges();
            var all = edges.rectTransform;
            all.anchorMin = Vector2.zero;
            all.anchorMax = Vector2.one;
            all.offsetMin = all.offsetMax = Vector2.zero;
            all.SetAsFirstSibling(); // under everything
        }

        /// <summary>The screen it was on went down with its stage.</summary>
        internal bool IsGone => top == null || bottom == null;

        internal bool IsShown => top != null && top.gameObject.activeSelf;

        internal void SetShown(bool isShown)
        {
            top.gameObject.SetActive(isShown);
            bottom.gameObject.SetActive(isShown);
            edges.gameObject.SetActive(isShown);
        }

        internal void Remove()
        {
            if (!IsGone)
            {
                Object.Destroy(top.gameObject);
                Object.Destroy(bottom.gameObject);
                Object.Destroy(edges.gameObject);
            }
        }

        private static Texture FaceOf(Player player) => Skins.Icon((ECharacter)player.Character);

        /// <summary>A few times a second: what the cards say.</summary>
        internal void Refresh(uint target, List<Scripts.NetPlayer.NetPlayer> watchable)
        {
            var me = players.GetLocalPlayer();
            var grave = me == null ? null : InteractableReviver.Of(me.ConnectionId);
            var isLastStand = InteractableReviver.LastStandLeft > 0f;
            var isChoosing = encounters.IsWaiting || TeamBreak.IsSomebodyChoosing;

            // Nobody can dig while the game stands still, but they can look around.
            if (isChoosing)
            {
                action.Set(MenuKit.ButtonName(MyInputManager.MapOverlay, "Map"), Color.white, null, "Map", Color.white);
            }
            else if (grave != null && grave.Helpers > 0)
            {
                action.Set(null, Color.white, null, "Help is here!", MenuKit.Green);
            }
            else
            {
                action.Set(MenuKit.ButtonName(MyInputManager.Jump, "Jump"), Color.white, null, isLastStand ? "Dig together!" : "Dig yourself out", Color.white);
            }

            if (isChoosing)
            {
                var chooser = Chooser();
                teammate.Set(null, Color.white, chooser == null ? null : FaceOf(chooser), chooser == null ? "Choosing..." : $"{chooser.Name} is choosing", MenuKit.Yellow);
            }
            else if (isLastStand)
            {
                var first = InteractableReviver.Leading();
                var firstPlayer = first == null ? null : players.GetPlayer(first.OwnerId);
                teammate.Set(null, Color.white, null, firstPlayer == null ? "" : players.IsLocalConnectionId(first.OwnerId) ? "You get up first" : $"{firstPlayer.Name} gets up first", Color.white);
            }
            else
            {
                ShowNearest(grave, watchable);
            }

            var count = UiManager.Instance.encounterWindows.rewardQueue?.Count ?? 0;
            if (count > rewardCount)
            {
                poppedAt = Time.unscaledTime;
                MenuKit.PlaySelectSfx();
            }

            rewardCount = count;
            rewards.Set(null, Color.white, null, count == 0 || isLastStand ? "" : count == 1 ? "1 reward saved for you" : $"{count} rewards saved for you", MenuKit.Yellow);
            Card.PlaceInRow(teammate, rewards);

            var other = players.GetPlayer(target);
            var isOneOfMany = watchable.Count > 1;
            watched.Set(null, Color.white, other == null ? null : FaceOf(other), other == null ? "" : other.Name, PlayerColours.Of(target));

            // On either side of who is being watched: what brings the one before and the one after.
            var isController = MyInputManager.IsUsingController();
            previous.Set(!isOneOfMany ? null : isController ? "<" : "Left click", Color.white, null, "", Color.white);
            next.Set(!isOneOfMany ? null : isController ? ">" : "Right click", Color.white, null, "", Color.white);
            Card.PlaceInRow(previous, watched, next);
        }

        /// <summary>Whom the game waits for.</summary>
        private Player Chooser()
        {
            var others = players.GetAllPlayersExceptLocal().ToList();
            return others.FirstOrDefault(p => TeamBreak.Of(p.ConnectionId) == Busy.Choosing)
                ?? others.FirstOrDefault(p => !string.IsNullOrEmpty(p.Name) && encounters.WaitingFor.StartsWith(p.Name, System.StringComparison.Ordinal));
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
            var isLastStand = InteractableReviver.LastStandLeft > 0f;

            // In a last stand everybody digs for the same one, and sees the same circle.
            var grave = isLastStand ? InteractableReviver.Leading() : me == null ? null : InteractableReviver.Of(me.ConnectionId);
            var shownPlayer = grave == null ? me : players.GetPlayer(grave.OwnerId) ?? me;
            var look = shownPlayer == null ? null : FaceOf(shownPlayer);
            face.enabled = look != null;
            face.texture = look;
            var isHelped = grave != null && grave.Helpers > 0;
            var left = InteractableReviver.LastStandLeft;
            Write(title, !isLastStand ? "You are down!" : InteractableReviver.IsFinalStand ? "FINAL STAND" : "LAST STAND");
            title.color = isLastStand && left > HurrySeconds ? MenuKit.Orange : Red;
            title.transform.localScale = Vector3.one * (isLastStand && left <= HurrySeconds ? 1f + (0.08f * Mathf.PingPong(Time.unscaledTime * 4f, 1f)) : 1f);
            bar.gameObject.SetActive(isLastStand);
            if (isLastStand)
            {
                // The host says how long only a few times a second.
                var wide = BarWidth * Mathf.Clamp01(InteractableReviver.LastStandShare);
                barFill.sizeDelta = new Vector2(Mathf.Lerp(barFill.sizeDelta.x, wide, Time.unscaledDeltaTime * 10f), 8f);
                barFill.GetComponent<RawImage>().color = title.color;

                var second = Mathf.CeilToInt(left);
                if (second != beatSecond && second <= HurrySeconds && !MyTime.paused)
                {
                    MenuKit.PlaySelectSfx();
                }

                beatSecond = second;
            }

            // Closing in from the edges as the time runs out.
            edges.color = isLastStand
                ? new Color(0.8f, 0f, 0f, Mathf.Lerp(0.85f, 0.3f, InteractableReviver.LastStandShare) * (0.8f + (0.2f * Mathf.PingPong(Time.unscaledTime * 2f, 1f))))
                : Color.clear;

            Write(percent, grave == null ? "" : $"{grave.Percent}%{grave.BonusText}");
            if (fill == null && grave != null)
            {
                // Not before: on a guest the first shrine of the run may have come only just now.
                fill = ShrineParts.AddCircle(circle, CircleSize);
                fill?.transform.parent.SetAsFirstSibling(); // behind the face
            }

            if (fill != null)
            {
                fill.fillAmount = grave == null ? 0f : grave.Shown;
                fill.color = isHelped ? MenuKit.Green : Color.white;
            }

            var isPressed = MyInputManager.GetButton(MyInputManager.Jump) || MyInputManager.GetButton(MyInputManager.JumpBhop);
            action.Press(isPressed || Mathf.Repeat(Time.unscaledTime, 0.5f) > 0.4f);
            rewards.Pop(1f - Mathf.Clamp01((Time.unscaledTime - poppedAt) / PopSeconds));
        }

        /// <summary>Clear in the middle, full at the edges.</summary>
        private static Texture2D Edges()
        {
            if (edgesLook != null)
            {
                return edgesLook;
            }

            const int size = 32;
            edgesLook = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (var x = 0; x < size; x++)
            {
                for (var y = 0; y < size; y++)
                {
                    var from = new Vector2((x + 0.5f) / size, (y + 0.5f) / size) - new Vector2(0.5f, 0.5f);
                    var alpha = Mathf.Clamp01((from.magnitude * 2f) - 0.6f);
                    edgesLook.SetPixel(x, y, new Color(1f, 1f, 1f, alpha * alpha));
                }
            }

            edgesLook.Apply();
            return edgesLook;
        }

        private static void Write(TextMeshProUGUI label, string text)
        {
            if (label.text != text)
            {
                label.text = text;
            }
        }

        private static RectTransform Area(Transform parent, float anchor, float y)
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

        /// <summary>A dark strip like the game's own objectives: a key or a number, a face, and a word or two. As wide as it has to be; gone without content.</summary>
        private sealed class Card
        {
            private const float Pad = 8f;
            private const float Picture = 32f;
            private const float CapSize = 30f;

            private readonly RectTransform root;
            private readonly RectTransform cap;
            private readonly TextMeshProUGUI capText;
            private readonly RawImage face;
            private readonly TextMeshProUGUI label;
            private readonly float y;
            private float width;

            internal Card(Transform parent, float top)
            {
                y = -(top + (CardHeight / 2f));
                root = MenuKit.Box(parent, "Card", 0f, 0f, CardHeight, CardHeight, new Color(0f, 0f, 0f, 0.7f));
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
                    var capWidth = MenuKit.SetKey(cap, capText, key, CapSize);
                    cap.GetComponent<RawImage>().color = keyColour;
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
    }
}
