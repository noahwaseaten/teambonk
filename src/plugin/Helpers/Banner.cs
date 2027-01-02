using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Utility;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Scripts.Modal;
using TeamBonk.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// Everything the team is told across the screen, in one look: the game's own frame with the faces of whom it is about, what is
    /// going on, and under that what to do. One at a time. What tells the player to do something goes before news; news waits for it.
    /// </summary>
    internal static class Banner
    {
        internal enum Place
        {
            /// <summary>Over a window, under the timer.</summary>
            Top,

            /// <summary>Over the row of items.</summary>
            Low,

            /// <summary>Over the player's head, for what cannot wait.</summary>
            Middle,

            /// <summary>Under the buttons of the pause menu.</summary>
            Bottom,
        }

        internal sealed class Message
        {
            internal string Title { get; init; } = "";
            internal Color Colour { get; init; } = Color.white;
            internal string Detail { get; init; } = "";

            /// <summary>What to press for that.</summary>
            internal string Key { get; init; }

            internal uint[] Players { get; init; } = [];

            /// <summary>Those of them who are not part of it yet.</summary>
            internal uint[] Dimmed { get; init; } = [];

            /// <summary>If it is about a thing and not about players.</summary>
            internal Texture Picture { get; init; }

            /// <summary>1 to 0, or <see cref="NoBar"/>.</summary>
            internal float TimeLeft { get; init; } = NoBar;

            internal Place At { get; init; } = Place.Top;
            internal bool OnlyWhilePaused { get; init; }

            /// <summary>More than 1 for what must not be missed in a fight.</summary>
            internal float Size { get; init; } = 1f;
            internal bool Pulses { get; init; }

            internal bool LooksLike(Message other) => other != null && Title == other.Title && Detail == other.Detail && Key == other.Key && At == other.At
                && Colour == other.Colour && Picture == other.Picture && TimeLeft > NoBar == other.TimeLeft > NoBar
                && Players.SequenceEqual(other.Players) && Dimmed.SequenceEqual(other.Dimmed);
        }

        private const float NoBar = float.MinValue;
        private const string News = "news";
        private const float Margin = 24f;
        private const float FaceSize = 50f;
        private const float FaceGap = 6f;
        private const float TitleSize = 30f;
        private const float DetailSize = 21f;
        private const float CapSize = 24f;
        private const float BarHeight = 6f;
        private const float BarRoom = 18f;
        private const float MinWidth = 280f;
        private const float InSeconds = 0.18f;
        private const float OutSeconds = 0.15f;
        private const float NewsKeepsSeconds = 5f;
        private const int MostNews = 3;

        private static readonly Queue<(Message Message, float Seconds, float At)> waiting = [];

        private static GameObject panel;
        private static CanvasGroup group;
        private static RectTransform bar;
        private static float barWidth;
        private static Message message;
        private static string shown;
        private static float openedAt;
        private static float closesAt;
        private static float closingAt = -1f;
        private static bool isRunning;

        /// <summary>Who shows something right now, or null.</summary>
        internal static string Shown => panel != null && closingAt < 0f ? shown : null;

        /// <param name="id">Whoever shows it; the same one can change it without a new entrance, and take it away.</param>
        internal static void Show(string id, Message next, float seconds = float.MaxValue)
        {
            if (BigBonk.IsCalling && id != BigBonk.BannerId)
            {
                return; // two that are shown every frame would start each other's entrance over and over, and neither could be read
            }

            closesAt = seconds == float.MaxValue ? seconds : Time.unscaledTime + seconds;
            if (Shown != id || !next.LooksLike(message))
            {
                if (Shown != id)
                {
                    openedAt = Time.unscaledTime;
                }

                Build(next);
            }

            shown = id;
            message = next;
            closingAt = -1f;
            SetBar();
            Animate();
            if (!isRunning)
            {
                CoroutineRunner.Instance.Run(Run());
            }
        }

        internal static void ShowNews(Message next, float seconds)
        {
            if (Shown == null)
            {
                Show(News, next, seconds);
            }
            else if (waiting.Count < MostNews)
            {
                waiting.Enqueue((next, seconds, Time.unscaledTime));
            }
        }

        internal static void ClearNews()
        {
            waiting.Clear();
            Clear(News);
        }

        /// <summary>Leaves what somebody else shows alone.</summary>
        internal static void Clear(string id)
        {
            if (Shown == id)
            {
                Clear();
            }
        }

        internal static void Clear()
        {
            if (Shown != null)
            {
                closingAt = Time.unscaledTime;
            }
        }

        /// <summary>"Ann", "Ann and Bob", "Ann, Bob and Cy".</summary>
        internal static string Names(IReadOnlyList<uint> players)
        {
            var all = Plugin.Services.GetRequiredService<IPlayerManagerService>();
            var names = players.Select(id => all.GetPlayer(id)?.Name).Where(n => !string.IsNullOrEmpty(n)).ToList();
            return names.Count == 0 ? "Your team" : names.Count == 1 ? names[0]
                : names.Count > 3 ? $"{names[0]}, {names[1]} and {names.Count - 2} more" // or it is wider than the screen; the faces show who
                : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";
        }

        /// <summary>The one way in which somebody is told that the game waits for others.</summary>
        internal static Message Choosing(uint[] players, float waited, bool onlyWhilePaused = false, string missed = null) => new()
        {
            Title = $"{Names(players)} {(players.Length > 1 ? "are" : "is")} choosing",
            Colour = MenuKit.Yellow,
            Key = missed == null ? MenuKit.ButtonName(MyInputManager.MapOverlay, "Map") : null, // why comes before what to do meanwhile
            Detail = missed ?? "Open the map, or look around",
            Players = players,
            TimeLeft = 1f - (waited / Plugin.Services.GetRequiredService<ILobbySettingsService>().ChoiceSeconds),
            At = Place.Low,
            OnlyWhilePaused = onlyWhilePaused,
        };

        private static IEnumerator Run()
        {
            isRunning = true;
            try
            {
                while (panel != null)
                {
                    var now = Time.unscaledTime;
                    if (closingAt < 0f && (now >= closesAt || (message.OnlyWhilePaused && !MyTime.paused)))
                    {
                        closingAt = now;
                    }

                    if (closingAt >= 0f && now - closingAt >= OutSeconds)
                    {
                        UnityEngine.Object.Destroy(panel);
                        panel = null;
                        ShowWaiting();
                    }
                    else
                    {
                        Animate();
                    }

                    yield return null;
                }
            }
            finally
            {
                isRunning = false;
            }
        }

        private static void ShowWaiting()
        {
            while (waiting.Count > 0)
            {
                var (next, seconds, at) = waiting.Dequeue();
                if (Time.unscaledTime - at < NewsKeepsSeconds)
                {
                    ShowNews(next, seconds);
                    return;
                }
            }
        }

        /// <summary>Grows into place a little too far and settles; leaves by fading.</summary>
        private static void Animate()
        {
            var t = Mathf.Clamp01((Time.unscaledTime - openedAt) / InSeconds) - 1f;
            panel.transform.localScale = Vector3.one * message.Size * (message.Pulses ? 1f + (0.03f * Mathf.Sin(Time.unscaledTime * 9f)) : 1f) * (1f + (0.25f * ((2.7f * t * t * t) + (1.7f * t * t))));
            group.alpha = closingAt >= 0f ? 1f - Mathf.Clamp01((Time.unscaledTime - closingAt) / OutSeconds) : 1f + t;
        }

        private static void SetBar()
        {
            if (bar != null)
            {
                bar.sizeDelta = new Vector2(barWidth * Mathf.Clamp01(message.TimeLeft), BarHeight);
            }
        }

        private static void Build(Message next)
        {
            if (panel != null)
            {
                UnityEngine.Object.Destroy(panel);
            }

            panel = MenuKit.Group(UiManager.Instance.transform, "TeamBonkBanner");
            group = panel.AddComponent<CanvasGroup>();
            group.blocksRaycasts = group.interactable = false; // it lies over the buttons of windows

            var pictures = next.Players.Length > 0 ? next.Players.Length : next.Picture != null ? 1 : 0;
            var textLeft = Margin + (pictures * (FaceSize + FaceGap)) + (pictures > 0 ? 8f : 0f);
            var hasDetail = next.Detail.Length > 0;
            var hasBar = next.TimeLeft > NoBar;
            var height = (pictures > 0 || hasDetail ? 86f : 66f) + (hasBar ? BarRoom : 0f);
            var middle = (height - (hasBar ? BarRoom : 0f)) / 2f;

            // How wide the words are decides how wide everything is.
            var holder = MenuKit.Box(panel.transform, "Words", 0f, 0f, 1f, 1f, Color.clear);
            var title = Label(holder, next.Title, TitleSize, next.Colour);
            var width = title.GetPreferredValues(next.Title).x;
            TextMeshProUGUI detail = null;
            RectTransform cap = null;
            var capWidth = 0f;
            if (hasDetail)
            {
                detail = Label(holder, next.Detail, DetailSize, Color.white);
                if (next.Key != null)
                {
                    cap = MenuKit.KeyCap(title.font, holder, 0f, 0f, CapSize, out var name);
                    capWidth = MenuKit.SetKey(cap, name, next.Key, CapSize) + 8f;
                }

                width = Mathf.Max(width, capWidth + detail.GetPreferredValues(next.Detail).x);
            }

            var total = Mathf.Max(MinWidth, textLeft + width + Margin);
            Settle(panel.GetComponent<RectTransform>(), next.At, total, height);
            var frame = VotePanel.AddFrame(panel.transform, "Frame", 0f, 0f, total, height);
            holder.SetAsLastSibling();

            var room = total - textLeft - Margin;
            var titleTop = hasDetail ? middle - 33f : middle - 20f;
            Put(title, titleTop, 40f, 0f);
            if (detail != null)
            {
                Put(detail, middle + 5f, 28f, capWidth);
                if (cap != null)
                {
                    var left = pictures > 0 ? textLeft : textLeft + ((room - capWidth - detail.GetPreferredValues(next.Detail).x) / 2f);
                    cap.anchoredPosition = new Vector2(left, -(middle + 7f));
                    detail.alignment = TextAlignmentOptions.Left;
                    detail.rectTransform.anchoredPosition = new Vector2(left + capWidth, -(middle + 5f));
                }
            }

            for (var i = 0; i < pictures; i++)
            {
                AddPicture(frame, next, i, middle);
            }

            bar = null;
            if (hasBar)
            {
                barWidth = total - (2f * Margin);
                MenuKit.Box(frame, "TimeBack", Margin, height - 22f, barWidth, BarHeight, Color.black);
                bar = MenuKit.Box(frame, "Time", Margin, height - 22f, barWidth, BarHeight, next.Colour);
            }

            void Put(TextMeshProUGUI label, float top, float high, float indent)
            {
                label.alignment = pictures > 0 ? TextAlignmentOptions.Left : TextAlignmentOptions.Center;
                label.rectTransform.anchoredPosition = new Vector2(textLeft + indent, -top);
                label.rectTransform.sizeDelta = new Vector2(room - indent, high);
            }
        }

        private static void AddPicture(Transform frame, Message next, int i, float middle)
        {
            var box = MenuKit.Box(frame, "Picture", Margin + (i * (FaceSize + FaceGap)), middle - (FaceSize / 2f), FaceSize, FaceSize, Color.white);
            var image = box.GetComponent<RawImage>();
            if (next.Players.Length == 0)
            {
                image.texture = next.Picture;
                return;
            }

            var id = next.Players[i];
            var player = Plugin.Services.GetRequiredService<IPlayerManagerService>().GetPlayer(id);
            image.texture = player == null ? null : Skins.Icon((ECharacter)player.Character);
            var light = next.Dimmed.Contains(id) ? 0.35f : 1f;
            image.color = new Color(light, light, light);
            var border = VotePanel.AddPortraitFrame(box);
            if (border != null)
            {
                border.color = PlayerColours.Of(id) * image.color;
            }
        }

        private static void Settle(RectTransform rect, Place at, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, at switch { Place.Top => 1f, Place.Middle => 0.5f, _ => 0f });
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(0f, at switch
            {
                Place.Top => -Mathf.Max(112f, BossBars.Below(rect.parent.GetComponent<RectTransform>()) + 8f),
                Place.Middle => 230f,
                Place.Bottom => 18f,
                _ => Patches.PlayerHealthPatches.IsLocalPlayerDown ? 320f : 135f, // down, the bar to dig with is there
            });
        }

        private static TextMeshProUGUI Label(Transform parent, string text, float size, Color colour)
        {
            var label = MenuKit.Label(TMP_Settings.defaultFontAsset, parent, text, 0f, 0f, 10f, 10f, size, colour, TextAlignmentOptions.Left);
            label.richText = false; // players choose their names
            label.enableWordWrapping = false;
            return label;
        }
    }
}
