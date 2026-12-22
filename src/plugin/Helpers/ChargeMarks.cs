using System.Collections;
using System.Collections.Generic;
using TeamBonk.Scripts.Modal;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Helpers
{
    /// <summary>Two players charge the same thing: the game's own circle over it turns green and has the speed in it.</summary>
    internal static class DuoMark
    {
        private static readonly HashSet<int> wanted = [];
        private static readonly HashSet<int> running = [];

        internal static void Set(Image circle, float speed)
        {
            if (circle == null)
            {
                return;
            }

            var id = circle.GetInstanceID();
            if (speed <= 1f)
            {
                wanted.Remove(id);
                return;
            }

            wanted.Add(id);
            if (running.Add(id))
            {
                CoroutineRunner.Instance.Run(Run(circle, id, $"x{speed:0.#}"));
            }
        }

        private static IEnumerator Run(Image circle, int id, string text)
        {
            var size = circle.rectTransform.rect.height;
            var plain = circle.color;
            var label = PylonMarks.Text(circle.transform, size * 0.45f, Vector2.one * size);
            label.text = text;
            label.color = MenuKit.Green;
            circle.color = MenuKit.Green;
            for (var t = 0f; circle != null && label != null && wanted.Contains(id); t += Time.deltaTime)
            {
                // The circle turns towards the camera, which for a text can mean its back.
                label.transform.rotation = GameManager.Instance.playerCamera.camera.transform.rotation;
                label.transform.localScale = Vector3.one * (1f + Mathf.Max(0f, 0.6f - (t * 3f)));
                yield return null;
            }

            running.Remove(id);
            wanted.Remove(id);
            if (circle != null)
            {
                circle.color = plain;
            }

            if (label != null)
            {
                Object.Destroy(label.gameObject);
            }
        }
    }

    /// <summary>
    /// The final boss's pylons that are still to be charged, for a team that splits up: a circle over each that fills with it, and how far it is.
    /// Out of view it waits at the edge of the screen. Close by, the pylon's own circle takes over.
    /// </summary>
    internal static class PylonMarks
    {
        private const float CircleSize = 72f;
        private const float Height = 7f;
        private const float OwnCircleMetres = 14f;

        private sealed class Mark
        {
            internal RectTransform Root;
            internal Image Fill;
            internal TextMeshProUGUI Metres;
            internal TextMeshProUGUI Arrow;
        }

        private static readonly List<Mark> marks = [];

        /// <summary>Every frame of a run.</summary>
        internal static void Tick()
        {
            var music = MusicController.Instance;
            var fight = music == null ? null : music.finalFightController;
            var pylons = fight == null ? null : fight.activePylons;
            var used = 0;
            for (var i = 0; pylons != null && i < pylons.Count; i++)
            {
                var pylon = pylons[i];
                if (pylon == null || pylon.completed || pylon.burying || !pylon.gameObject.activeInHierarchy)
                {
                    continue;
                }

                var metres = Vector3.Distance(GameManager.Instance.player.transform.position, pylon.transform.position);
                if (metres > OwnCircleMetres)
                {
                    Show(MarkAt(used++, pylon), pylon, metres);
                }
            }

            for (var i = used; i < marks.Count; i++)
            {
                if (marks[i].Root != null)
                {
                    marks[i].Root.gameObject.SetActive(false);
                }
            }
        }

        private static Mark MarkAt(int index, BossPylon pylon)
        {
            if (index < marks.Count && marks[index].Root != null)
            {
                return marks[index];
            }

            ShrineParts.UseCircle(pylon.circleProgress == null ? null : pylon.circleProgress.sprite);
            var root = new GameObject("TeamBonkPylonMark").AddComponent<RectTransform>();
            root.SetParent(UiManager.Instance.encounterWindows.transform, false);
            root.SetAsFirstSibling(); // under windows
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0.5f);
            var mark = new Mark
            {
                Root = root,
                Fill = ShrineParts.AddCircle(root, CircleSize),
                Metres = Text(root, 20f, new Vector2(120f, 30f)),
                Arrow = Text(root, 44f, new Vector2(60f, 60f)),
            };
            if (index < marks.Count)
            {
                marks[index] = mark; // the old one went down with its stage
            }
            else
            {
                marks.Add(mark);
            }

            return mark;
        }

        private static void Show(Mark mark, BossPylon pylon, float metres)
        {
            mark.Root.gameObject.SetActive(true);
            var at = Ping.OnScreen(pylon.transform.position + (Vector3.up * Height), out _, out var side);
            mark.Root.position = new Vector3(at.x, at.y, 0f);
            var colour = pylon.charging ? MenuKit.Green : Color.white;
            if (mark.Fill != null)
            {
                mark.Fill.fillAmount = pylon.chargeProgress;
                mark.Fill.color = colour;
            }

            var text = $"{metres:F0} m";
            if (mark.Metres.text != text)
            {
                mark.Metres.text = text;
            }

            mark.Metres.color = colour;
            mark.Arrow.text = side < 0 ? "<" : side > 0 ? ">" : "";
            mark.Arrow.rectTransform.anchoredPosition = new Vector2(side * 52f, 0f);
        }

        internal static TextMeshProUGUI Text(Transform parent, float size, Vector2 area)
        {
            var label = new GameObject("TeamBonkText").AddComponent<TextMeshProUGUI>();
            label.raycastTarget = false;
            label.enableWordWrapping = false;
            label.fontSize = size;
            label.outlineColor = Color.black;
            label.outlineWidth = 0.25f;
            label.alignment = TextAlignmentOptions.Center;
            var rect = label.rectTransform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = area;
            return label;
        }
    }
}
