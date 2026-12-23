using System.Collections.Generic;
using TeamBonk.Scripts.Modal;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// The one way in which the team is shown a place: the game's own circle, which can fill, with a face in it and words under it.
    /// Out of view it waits at the edge of the screen with an arrow. Used for fallen teammates, pings and the last boss's pylons.
    /// </summary>
    internal sealed class WorldMark
    {
        private const float EdgeMargin = 90f;

        /// <summary>Under the timer and the health bar of a boss, for a screen of 1080 lines.</summary>
        private const float TopMargin = 290f;

        /// <summary>On the left are the teammates' panels, at the top right the minimap with the vote notice under it.</summary>
        private const float LeftMargin = 460f;
        private const float MinimapWidth = 500f;
        private const float MinimapMargin = 720f;

        private readonly TextMeshProUGUI arrow;
        private readonly float arrowAt;

        internal RectTransform Root { get; }

        /// <summary>One for each face. Null as long as the game has not shown a circle yet.</summary>
        internal List<Image> Rings { get; } = [];

        internal WorldMark(string name, float size, params Texture[] faces)
        {
            Root = new GameObject(name).AddComponent<RectTransform>();
            Root.SetParent(UiManager.Instance.encounterWindows.transform.parent, false);
            Root.SetAsFirstSibling(); // under windows
            Root.anchorMin = Root.anchorMax = Root.pivot = new Vector2(0.5f, 0.5f);

            var step = size * 0.9f;
            for (var i = 0; i < faces.Length; i++)
            {
                var place = new GameObject("Face").AddComponent<RectTransform>();
                place.SetParent(Root, false);
                place.anchoredPosition = new Vector2((i - ((faces.Length - 1) / 2f)) * step, 0f);
                Rings.Add(ShrineParts.AddCircle(place, size));
                if (faces[i] == null)
                {
                    continue;
                }

                var face = size * 0.63f;
                var picture = MenuKit.Box(place, "Picture", 0f, 0f, face, face, Color.white);
                picture.anchorMin = picture.anchorMax = picture.pivot = new Vector2(0.5f, 0.5f);
                picture.anchoredPosition = Vector2.zero;
                picture.GetComponent<RawImage>().texture = faces[i];
            }

            arrowAt = (((faces.Length - 1) * step) + size) / 2f;
            arrow = Text(Root, 0f, size * 0.55f);
            arrowAt += arrow.fontSize * 0.35f;
        }

        /// <summary>A line of words, this far above (or under) the middle of the circle.</summary>
        internal TextMeshProUGUI Line(float y, float size, Color colour, string text = "")
        {
            var line = Text(Root, y, size);
            line.color = colour;
            line.text = text;
            return line;
        }

        /// <param name="bottomMargin">So that the words under it stay on the screen, for one of 1080 lines.</param>
        internal void Show(Vector3 world, Color colour, float share, float bottomMargin = EdgeMargin)
        {
            var at = OnScreen(world, out _, out var side);
            Root.position = new Vector3(at.x, Mathf.Max(at.y, bottomMargin * Screen.height / 1080f), 0f);
            Point(side, colour);
            foreach (var ring in Rings)
            {
                if (ring != null)
                {
                    ring.color = colour;
                    ring.fillAmount = share;
                }
            }
        }

        internal void Point(int side, Color colour)
        {
            Set(arrow, side < 0 ? "<" : side > 0 ? ">" : "");
            if (side != 0)
            {
                arrow.color = colour;
                arrow.rectTransform.anchoredPosition = new Vector2(side * (arrowAt + (10f * Mathf.PingPong(Time.unscaledTime * 2f, 1f))), 0f);
            }
        }

        internal void SetShown(bool isShown)
        {
            if (Root != null && Root.gameObject.activeSelf != isShown)
            {
                Root.gameObject.SetActive(isShown);
            }
        }

        internal void Remove()
        {
            if (Root != null)
            {
                Object.Destroy(Root.gameObject);
            }
        }

        internal static void Set(TextMeshProUGUI label, string text)
        {
            if (label.text != text)
            {
                label.text = text;
            }
        }

        internal static TextMeshProUGUI Text(Transform parent, float y, float size)
        {
            var label = new GameObject("Text").AddComponent<TextMeshProUGUI>();
            label.richText = false; // players choose their names
            label.raycastTarget = false;
            label.enableWordWrapping = false;
            label.fontSize = size;
            label.fontStyle = FontStyles.Bold;
            label.outlineColor = Color.black;
            label.outlineWidth = 0.25f;
            label.alignment = TextAlignmentOptions.Midline;
            label.text = "";

            var rect = label.rectTransform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(300f, size * 1.3f);
            rect.anchoredPosition = new Vector2(0f, y);
            return label;
        }

        /// <summary>The spot, or the edge of the free part of the screen that is nearest to it. Side: -1 or 1 while it is out of view there.</summary>
        internal static Vector2 OnScreen(Vector3 world, out float top, out int side)
        {
            var at = GameManager.Instance.playerCamera.camera.WorldToScreenPoint(world);
            if (at.z < 0f)
            {
                // Behind the camera everything is mirrored; to the left or right is enough to turn around by.
                at.x = at.x < Screen.width / 2f ? Screen.width : 0f;
                at.y = Screen.height / 2f;
            }

            var unit = Screen.height / 1080f;
            var x = Mathf.Clamp(at.x, LeftMargin * unit, Screen.width - (EdgeMargin * 1.5f * unit));
            top = Screen.height - ((x > Screen.width - (MinimapWidth * unit) ? MinimapMargin : TopMargin) * unit);
            side = at.x < 0f || (at.z < 0f && at.x <= 0f) ? -1 : at.x > Screen.width || at.z < 0f ? 1 : 0;
            return new Vector2(x, Mathf.Clamp(at.y, EdgeMargin * unit, top));
        }
    }
}
