using System.Collections;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// A moment in which the local player cannot be hurt: reading a chest while the fight goes on, closing a window, coming
    /// back from the dead. Using a portal ends it (DetectInteractables), through <c>IS_MANUAL_INVINCIBLE</c>.
    /// </summary>
    internal static class Protection
    {
        private const float WorthShowingSeconds = 1.5f;

        private static Coroutine routine;
        private static TMPro.TextMeshProUGUI label;

        /// <param name="windowOpen">Says so when it ends, because the player is still reading a window.</param>
        public static void Start(float seconds, bool windowOpen = false)
        {
            CoroutineRunner.Instance.Stop(routine);
            routine = CoroutineRunner.Instance.Run(Run(seconds, windowOpen));
        }

        /// <summary>The window closed: a short moment more, and no text left behind.</summary>
        public static void WindowClosed(float seconds)
        {
            if (routine != null)
            {
                Start(seconds);
            }
        }

        /// <summary>For a stage change: the portal has its own hold on isTeleporting, so that is left alone.</summary>
        public static void Stop()
        {
            CoroutineRunner.Instance.Stop(routine);
            routine = null;
            Plugin.Instance.IS_MANUAL_INVINCIBLE = false;
            Show(null, Color.white);
        }

        private static IEnumerator Run(float seconds, bool windowOpen)
        {
            var player = GameManager.Instance.player;
            player.isTeleporting = true;
            Plugin.Instance.IS_MANUAL_INVINCIBLE = true;

            var show = seconds >= WorthShowingSeconds;
            Show(null, Color.white);

            for (var left = seconds; left > 0f; left -= Time.deltaTime)
            {
                if (show)
                {
                    Show($"Protected {Mathf.CeilToInt(left)}", Color.white);
                }

                yield return null;

                if (!Plugin.Instance.IS_MANUAL_INVINCIBLE)
                {
                    Show(null, Color.white);
                    routine = null;
                    yield break;
                }
            }

            // Unity's == also catches a player that is gone with its stage.
            if (player != null)
            {
                player.isTeleporting = false;
            }

            Plugin.Instance.IS_MANUAL_INVINCIBLE = false;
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
            }

            label.enabled = true;
            label.color = color;
            label.text = text;
        }
    }
}
