using TeamBonk.Helpers;
using TeamBonk.Scripts.Modal;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Scripts.NetPlayer
{
    /// <summary>A bar like the player's own at the top left: black, filled from the left, the numbers on it.</summary>
    internal sealed class DisplayBar
    {
        private const float Edge = 2f;
        private const float Speed = 5f;

        private readonly RectTransform root;
        private readonly RectTransform fill;
        private readonly RawImage fillImage;
        private readonly RectTransform over;
        private readonly TextMeshProUGUI text;
        private Vector2 place;
        private readonly float width;
        private readonly float height;

        private Color colour;
        private Color flash;
        private float flashSeconds, flashLeft;
        private float shake, shakeLeft;
        private float shown = 1f, target = 1f;
        private (int Current, int Max) numbers = (-1, -1);

        internal DisplayBar(Transform parent, float x, float y, float width, float height, bool hasText)
        {
            root = MenuKit.Box(parent, "Bar", x, y, width, height, Color.black);
            place = root.anchoredPosition;
            this.width = width - (2f * Edge);
            this.height = height - (2f * Edge);
            fill = MenuKit.Box(root, "Fill", Edge, Edge, this.width, this.height, Color.white);
            fillImage = fill.GetComponent<RawImage>();
            over = MenuKit.Box(root, "Over", Edge, Edge, 0f, this.height, Color.clear);
            if (hasText)
            {
                text = WorldMark.Text(root, 0f, height * 0.72f);
            }
        }

        internal void MoveTo(float x, float y) => root.anchoredPosition = place = new Vector2(x, -y);

        internal void SetShown(bool isShown) => root.gameObject.SetActive(isShown);

        /// <summary>More than full: over the bar, from the left again, like the player's own.</summary>
        internal void SetOver(float share, Color colour)
        {
            overShown = Mathf.Lerp(overShown, Mathf.Clamp01(share), Time.unscaledDeltaTime * Speed);
            over.sizeDelta = new Vector2(width * overShown, height);
            over.GetComponent<RawImage>().color = overShown > 0.005f ? colour : Color.clear;
        }

        private float overShown;

        /// <param name="max">Below 0: <paramref name="current"/> is a percentage.</param>
        internal void Set(float share, int current, int max, Color newColour, bool atOnce = false)
        {
            target = Mathf.Clamp01(share);
            shown = atOnce ? target : shown;
            colour = newColour;
            if (text != null && numbers != (current, max))
            {
                numbers = (current, max);
                text.text = max < 0 ? $"{current}%" : $"{current}/{max}";
            }
        }

        internal void Flash(Color with, float seconds, float strength)
        {
            (flash, flashSeconds, flashLeft) = (with, seconds, seconds);
            (shake, shakeLeft) = (strength, seconds);
        }

        /// <summary>Every frame.</summary>
        internal void Animate()
        {
            shown = Mathf.Lerp(shown, target, Time.unscaledDeltaTime * Speed);
            fill.sizeDelta = new Vector2(width * shown, height);
            flashLeft = Mathf.Max(0f, flashLeft - Time.unscaledDeltaTime);
            fillImage.color = flashLeft > 0f ? Color.Lerp(colour, flash, flashLeft / flashSeconds) : colour;
            if (shakeLeft > 0f)
            {
                shakeLeft -= Time.unscaledDeltaTime;
                root.anchoredPosition = shakeLeft > 0f ? place + new Vector2(Random.Range(-shake, shake), Random.Range(-shake, shake)) : place;
            }
        }
    }
}
