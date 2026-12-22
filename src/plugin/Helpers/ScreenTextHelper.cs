using Assets.Scripts.Utility;
using System.Collections;
using UnityEngine;

namespace TeamBonk.Helpers
{
    public static class ScreenTextHelper
    {
        private static TMPro.TextMeshProUGUI textComponent;
        private static Coroutine fadeRoutine;

        public static void Show(string text, Vector2 anchoredPosition, bool fade = true)
        {
            if (textComponent == null)
            {
                var go = new GameObject("ScreenTextHelper");
                textComponent = go.AddComponent<TMPro.TextMeshProUGUI>();
                textComponent.raycastTarget = false; // it lies over the buttons of windows
                textComponent.outlineColor = Color.black; // white on the sky or on snow is not there
                textComponent.outlineWidth = 0.2f;
            }

            textComponent.text = text;
            textComponent.enabled = true;
            textComponent.transform.SetParent(UiManager.Instance.transform);
            textComponent.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            textComponent.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            textComponent.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            textComponent.rectTransform.anchoredPosition = anchoredPosition;
            textComponent.alignment = TMPro.TextAlignmentOptions.Center;
            textComponent.rectTransform.sizeDelta = new Vector2(1200, 200);
            textComponent.fontSize = 40;
            textComponent.color = Color.white;

            StopFadeRoutine();

            if (fade)
            {
                fadeRoutine = CoroutineRunner.Instance.Run(FadeRoutine());
            }
        }

        /// <summary>News, for a few seconds. A text that is there already tells the player what to do, so it stays.</summary>
        public static void ShowNews(string text, Vector2 anchoredPosition, float seconds)
        {
            if (Shown == null)
            {
                Show(text, anchoredPosition, fade: false);
                fadeRoutine = CoroutineRunner.Instance.Run(ClearAfter(seconds));
            }
        }

        private static IEnumerator ClearAfter(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            fadeRoutine = null;
            Clear();
        }

        /// <summary>Null while there is none.</summary>
        public static string Shown => textComponent != null && textComponent.enabled ? textComponent.text : null;

        /// <summary>Leaves a newer text alone.</summary>
        public static void ClearIf(string text)
        {
            if (textComponent != null && textComponent.text == text)
            {
                Clear();
            }
        }

        public static void Clear()
        {
            StopFadeRoutine();

            if (textComponent != null)
            {
                textComponent.enabled = false;
            }
        }

        private static void StopFadeRoutine()
        {
            if (fadeRoutine != null)
            {
                CoroutineRunner.Instance.Stop(fadeRoutine);
                fadeRoutine = null;
            }
        }

        private static IEnumerator FadeRoutine()
        {
            while (textComponent != null && textComponent.enabled)
            {
                if (!MyTime.paused)
                {
                    textComponent.enabled = false;
                    yield break;
                }

                float t = Mathf.PingPong(Time.time * 1.5f, 1f);
                float alpha = Mathf.Lerp(0.2f, 1f, t);
                textComponent.color = new Color(1f, 1f, 1f, alpha);
                yield return null;
            }
        }
    }
}
