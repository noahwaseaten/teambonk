using TeamBonk.Scripts.Interactables;
using TeamBonk.Scripts.Modal;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// Where a teammate is down: their face in the circle that fills as they come back, name and distance under it. Out of view it waits at the
    /// edge of the screen with an arrow. Red and beating while nobody helps, green while somebody does.
    /// </summary>
    internal sealed class GraveMarker
    {
        private const float CircleSize = 92f;
        private const float FaceSize = 58f;
        private const float ArrowAt = 64f;

        /// <summary>So that the words under it stay on the screen, for one of 1080 lines.</summary>
        private const float BottomMargin = 170f;
        private const float HintMetres = 40f;

        private static readonly Color Alarm = new(1f, 0.3f, 0.25f);

        private readonly RectTransform root;
        private readonly Image fill;
        private readonly TextMeshProUGUI percent;
        private readonly TextMeshProUGUI detail;
        private readonly TextMeshProUGUI arrow;

        internal GraveMarker(Transform screen, Texture face, string name, Color colour)
        {
            root = new GameObject("TeamBonkGraveMarker").AddComponent<RectTransform>();
            root.SetParent(screen, false);
            root.SetAsFirstSibling(); // under windows
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0.5f);

            fill = ShrineParts.AddCircle(root, CircleSize);
            if (face != null)
            {
                var picture = MenuKit.Box(root, "Face", 0f, 0f, FaceSize, FaceSize, Color.white);
                picture.anchorMin = picture.anchorMax = picture.pivot = new Vector2(0.5f, 0.5f);
                picture.anchoredPosition = Vector2.zero;
                picture.GetComponent<RawImage>().texture = face;
            }

            percent = Text(-24f, 24f);
            Text(-62f, 24f, name).color = colour;
            detail = Text(-88f, 20f);
            detail.alignment = TextAlignmentOptions.Top; // a second line goes under the first
            arrow = Text(0f, 52f);
        }

        internal void Hide()
        {
            if (root != null)
            {
                root.gameObject.SetActive(false);
            }
        }

        internal void Remove()
        {
            if (root != null)
            {
                Object.Destroy(root.gameObject);
            }
        }

        internal void Show(Vector3 over, Vector3 me, InteractableReviver grave)
        {
            if (root == null)
            {
                return;
            }

            root.gameObject.SetActive(true);
            var at = Ping.OnScreen(over, out _, out var side);
            root.position = new Vector3(at.x, Mathf.Max(at.y, BottomMargin * Screen.height / 1080f), 0f);

            var beat = Mathf.PingPong(Time.unscaledTime * 2f, 1f);
            var isHelped = grave != null && grave.Helpers > 0;
            var colour = isHelped ? MenuKit.Green : Color.Lerp(Alarm, Color.white, beat * 0.4f);
            root.localScale = Vector3.one * (isHelped ? 1f : 1f + (0.07f * beat));
            if (fill != null)
            {
                fill.color = colour;
                fill.fillAmount = grave == null ? 0f : grave.Shown;
            }

            Set(percent, grave == null ? "" : $"{grave.Percent}%");
            percent.color = colour;

            var metres = grave == null ? Vector3.Distance(me, over) : Vector3.Distance(me, grave.transform.position);
            Set(detail, $"{metres:F0} m" + (grave == null || metres > HintMetres ? ""
                : grave.IsInRing(me) ? $"\nPulling them out!{grave.BonusText}"
                : "\nStand in the ring"));

            Set(arrow, side < 0 ? "<" : side > 0 ? ">" : "");
            arrow.color = colour;
            arrow.rectTransform.anchoredPosition = new Vector2(side * (ArrowAt + (10f * beat)), 0f);
        }

        private TextMeshProUGUI Text(float y, float size, string text = "")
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
            label.text = text;

            var rect = label.rectTransform;
            rect.SetParent(root, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(300f, size * 1.3f);
            rect.anchoredPosition = new Vector2(0f, y);
            return label;
        }

        private static void Set(TextMeshProUGUI label, string text)
        {
            if (label.text != text)
            {
                label.text = text;
            }
        }
    }
}
