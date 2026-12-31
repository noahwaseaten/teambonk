using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Utility;
using System.Collections;
using TeamBonk.Scripts.Modal;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// A moment in which the local player cannot be hurt: in a shop while the fight goes on, coming back from the dead,
    /// cut off from the host. It stops the damage itself (PlayerHealthPatches): the game's own isTeleporting also takes the controls
    /// away, and then no reward window opens while the whole team waits for it.
    /// </summary>
    internal static class Protection
    {
        private const float WorthShowingSeconds = 1.5f;

        private static Coroutine routine;
        private static GameObject panel;
        private static RectTransform bar;
        private static string shown;

        internal static bool IsActive { get; private set; }

        /// <summary>Long enough for others to see, too.</summary>
        internal static bool IsShown { get; private set; }

        internal static float SecondsLeft => secondsLeft;

        private static float secondsLeft;
        private static bool isForWindow;

        /// <summary>Never shortens a protection that is already there.</summary>
        /// <param name="windowOpen">Says so when it ends, because the player is still reading a window.</param>
        /// <param name="full">What a full bar stands for, if there can be more than this.</param>
        public static void Start(float seconds, bool windowOpen = false, float full = 0f) =>
            Restart(Mathf.Max(FinalSwarm.Limit(seconds), routine == null ? 0f : secondsLeft), windowOpen, FinalSwarm.Limit(full));

        /// <summary>The window closed: a short moment more, and no text left behind.</summary>
        public static void WindowClosed(float seconds)
        {
            if (routine != null && isForWindow)
            {
                Restart(seconds);
            }
        }

        /// <summary>For when the time that is left no longer applies.</summary>
        public static void Restart(float seconds, bool windowOpen = false, float full = 0f, string reason = "Protected")
        {
            CoroutineRunner.Instance.Stop(routine);
            isForWindow = windowOpen;
            routine = CoroutineRunner.Instance.Run(Run(seconds, windowOpen, Mathf.Max(seconds, full), reason));
        }

        public static void Stop()
        {
            CoroutineRunner.Instance.Stop(routine);
            routine = null;
            IsActive = IsShown = false;
            Show(null);
        }

        private static IEnumerator Run(float seconds, bool windowOpen, float full, string reason)
        {
            IsActive = true;
#if DEBUG
            var lastHealth = 0f;
#endif

            var show = IsShown = seconds >= WorthShowingSeconds;
            Show(null);

            for (secondsLeft = seconds; secondsLeft > 0f; secondsLeft -= MyTime.paused ? 0f : Time.deltaTime)
            {
                if (show)
                {
                    // Nothing to protect from while the game stands still, and a window is in its place.
                    Show(MyTime.paused ? null : reason, secondsLeft / full);
                }

                yield return null;
#if DEBUG
                var health = GameManager.Instance.player.inventory.playerHealth;
                var now = health.hp + health.shield;
                if (now < lastHealth - 0.5f && health.hp > 1)
                {
                    Plugin.Log.LogWarning($"[protection] lost {lastHealth - now:F1} health while protected.");
                }

                lastHealth = now;
#endif
            }

            IsActive = IsShown = false;
            Show(windowOpen ? "Enemies can hurt you again" : null);

            // With a window open the routine still counts as running, so that closing it takes the warning away.
            if (!windowOpen)
            {
                routine = null;
            }
        }

        private const float Height = 70f;
        private const float Icon = 46f;
        private const float Margin = 18f;

        /// <summary>Between the window and the row of items.</summary>
        private const float Bottom = 91f;
        private const float MinWidth = 400f;

        /// <param name="left">1 to 0; without it there is nothing left, and it is a warning.</param>
        private static void Show(string text, float left = 0f)
        {
            var ui = UiManager.Instance;
            if (text == null || ui == null || ui.encounterWindows == null)
            {
                if (panel != null)
                {
                    panel.SetActive(false);
                }

                return;
            }

            if (panel == null || text != shown)
            {
                if (panel != null)
                {
                    Object.Destroy(panel);
                }

                shown = text;
                Build(ui.encounterWindows.transform, text, left > 0f);
            }

            panel.SetActive(true);
            if (bar != null)
            {
                bar.localScale = new Vector3(Mathf.Clamp01(left), 1f, 1f);
            }
        }

        private static void Build(Transform parent, string text, bool isProtected)
        {
            panel = MenuKit.Group(parent, "TeamBonkProtection");
            var words = MenuKit.Label(TMPro.TMP_Settings.defaultFontAsset, panel.transform, text, 0f, 0f, 10f, 10f, 32f,
                isProtected ? Color.white : new Color(1f, 0.35f, 0.3f), TMPro.TextAlignmentOptions.Left);
            words.enableWordWrapping = false;
            var wide = Mathf.Max(words.GetPreferredValues(text).x, MinWidth - (2f * Margin) - Icon - 10f);
            var width = Margin + Icon + 10f + wide + Margin;

            var rect = panel.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, Bottom);
            rect.sizeDelta = new Vector2(width, Height);
            var frame = VotePanel.AddFrame(panel.transform, "Frame", 0f, 0f, width, Height);
            words.transform.SetAsLastSibling();
            words.rectTransform.anchoredPosition = new Vector2(Margin + Icon + 10f, isProtected ? -8f : -15f);
            words.rectTransform.sizeDelta = new Vector2(wide + 4f, 40f);

            var data = DataManager.Instance;
            var icon = MenuKit.Box(frame, "Icon", Margin, (Height - Icon) / 2f, Icon, Icon, Color.white).GetComponent<UnityEngine.UI.RawImage>();
            icon.texture = data.itemData.ContainsKey(EItem.GoldenShield) ? data.GetItem(EItem.GoldenShield).icon : null;
            icon.enabled = icon.texture != null;
            bar = null;
            if (isProtected)
            {
                MenuKit.Box(frame, "TimeBack", Margin + Icon + 10f, Height - 23f, wide, 10f, Color.black);
                bar = MenuKit.Box(frame, "Time", Margin + Icon + 10f, Height - 23f, wide, 10f, new Color(0.35f, 0.75f, 1f));
            }
        }
    }
}
