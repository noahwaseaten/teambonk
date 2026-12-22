using System.Collections.Generic;
using System.Linq;
using TeamBonk.Common.Messages;
using TeamBonk.Common.Models;
using TeamBonk.Configuration;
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
        private const float PingHintSeconds = 8f;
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
        private readonly Card ping;
        private readonly float openedAt = Time.unscaledTime;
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
            ping = new Card(bottom, CardHeight + Gap);

            var me = players.GetLocalPlayer();
            var face = me == null ? null : FaceOf(me);
            if (face != null)
            {
                var picture = MenuKit.Box(circle, "Face", (CircleSize - FaceSize) / 2f, (CircleSize - FaceSize) / 2f, FaceSize, FaceSize, Color.white);
                picture.GetComponent<RawImage>().texture = face;
            }
        }

        /// <summary>The screen it was on went down with its stage.</summary>
        internal bool IsGone => top == null || bottom == null;

        internal bool IsShown => top != null && top.gameObject.activeSelf;

        internal void SetShown(bool isShown)
        {
            top.gameObject.SetActive(isShown);
            bottom.gameObject.SetActive(isShown);
        }

        internal void Remove()
        {
            if (!IsGone)
            {
                Object.Destroy(top.gameObject);
                Object.Destroy(bottom.gameObject);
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
                action.Set(MenuKit.ButtonName(MyInputManager.Jump, "Jump"), Color.white, null, isLastStand ? "Dig, one of you has to get out!" : "Dig yourself out", Color.white);
            }

            if (isChoosing)
            {
                var chooser = Chooser();
                teammate.Set(null, Color.white, chooser == null ? null : FaceOf(chooser), chooser == null ? "Choosing..." : $"{chooser.Name} is choosing", MenuKit.Yellow);
            }
            else if (isLastStand)
            {
                teammate.Set(null, Color.white, null, InteractableReviver.LastStandCount, MenuKit.Orange);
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
            rewards.Set(count == 0 ? null : count.ToString(), MenuKit.Yellow, null, count == 0 ? "" : "to pick later", Color.white);
            Card.PlaceInRow(teammate, rewards);

            var other = players.GetPlayer(target);
            var isOneOfMany = watchable.Count > 1;
            watched.Set(null, Color.white, other == null ? null : FaceOf(other), other == null ? "" : isOneOfMany ? $"<  {other.Name}  >" : other.Name, PlayerColours.Of(target));
            var hint = Time.unscaledTime < openedAt + PingHintSeconds && !MyInputManager.IsUsingController();
            ping.Set(hint ? PingKey() : null, Color.white, null, hint ? "Ping" : "", Color.white);
        }

        private static string PingKey() => ModConfig.PingKey.Value == KeyCode.Mouse2 ? "Middle mouse" : ModConfig.PingKey.Value.ToString();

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
            var grave = me == null ? null : InteractableReviver.Of(me.ConnectionId);
            var isHelped = grave != null && grave.Helpers > 0;
            Write(title, InteractableReviver.LastStandLeft > 0f ? $"LAST STAND  {Mathf.CeilToInt(InteractableReviver.LastStandLeft)}" : "You are down!");
            title.color = Red;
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

            /// <summary>Two cards side by side, together in the middle.</summary>
            internal static void PlaceInRow(Card left, Card right)
            {
                if (left.width > 0f && right.width > 0f)
                {
                    var start = -(left.width + Gap + right.width) / 2f;
                    left.root.anchoredPosition = new Vector2(start + (left.width / 2f), left.y);
                    right.root.anchoredPosition = new Vector2(start + left.width + Gap + (right.width / 2f), right.y);
                }
            }

            internal void Press(bool isDown) => cap.localScale = Vector3.one * (isDown ? 0.85f : 1f);

            internal void Pop(float amount) => root.localScale = Vector3.one * (1f + (0.4f * amount));
        }
    }
}
