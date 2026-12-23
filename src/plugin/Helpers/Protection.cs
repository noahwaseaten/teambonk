using Assets.Scripts.Utility;
using System.Collections;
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
        private static TMPro.TextMeshProUGUI label;
        private static string shown;

        internal static bool IsActive { get; private set; }

        private static float secondsLeft;
        private static bool isForWindow;

        /// <summary>Never shortens a protection that is already there.</summary>
        /// <param name="windowOpen">Says so when it ends, because the player is still reading a window.</param>
        public static void Start(float seconds, bool windowOpen = false, string reason = "Protected") =>
            Restart(Mathf.Max(seconds, routine == null ? 0f : secondsLeft), windowOpen, reason);

        /// <summary>The window closed: a short moment more, and no text left behind.</summary>
        public static void WindowClosed(float seconds)
        {
            if (routine != null && isForWindow)
            {
                Restart(seconds);
            }
        }

        /// <summary>For when the time that is left no longer applies.</summary>
        public static void Restart(float seconds, bool windowOpen = false, string reason = "Protected")
        {
            CoroutineRunner.Instance.Stop(routine);
            isForWindow = windowOpen;
            routine = CoroutineRunner.Instance.Run(Run(seconds, windowOpen, reason));
        }

        public static void Stop()
        {
            CoroutineRunner.Instance.Stop(routine);
            routine = null;
            IsActive = false;
            Show(null, Color.white);
        }

        private static IEnumerator Run(float seconds, bool windowOpen, string reason)
        {
            IsActive = true;
#if DEBUG
            var lastHealth = 0f;
#endif

            var show = seconds >= WorthShowingSeconds;
            Show(null, Color.white);

            for (secondsLeft = seconds; secondsLeft > 0f; secondsLeft -= MyTime.paused ? 0f : Time.deltaTime)
            {
                if (show)
                {
                    // Nothing to protect from while the game stands still, and a window is in its place.
                    Show(MyTime.paused ? null : $"{reason} {Mathf.CeilToInt(secondsLeft)}", Color.white);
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

            IsActive = false;
            Show(windowOpen ? "Enemies can hurt you again" : null, new Color(1f, 0.35f, 0.3f));

            // With a window open the routine still counts as running, so that closing it takes the warning away.
            if (!windowOpen)
            {
                routine = null;
            }
        }

        private static void Show(string text, Color color)
        {
            if (text == null)
            {
                if (label != null)
                {
                    label.enabled = false;
                }

                return;
            }

            if (label == null)
            {
                var ui = UiManager.Instance;
                if (ui == null || ui.encounterWindows == null)
                {
                    return;
                }

                label = new GameObject("TeamBonkProtection").AddComponent<TMPro.TextMeshProUGUI>();
                label.transform.SetParent(ui.encounterWindows.transform, false);
                label.raycastTarget = false;
                label.alignment = TMPro.TextAlignmentOptions.Center;
                label.fontSize = 30;
                var rect = label.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0f);
                rect.anchoredPosition = new Vector2(0f, 105f);
                rect.sizeDelta = new Vector2(800f, 44f);
                shown = null;
            }

            label.enabled = true;
            if (text != shown) // asked every frame, new once a second
            {
                shown = text;
                label.color = color;
                label.text = text;
            }
        }
    }
}
