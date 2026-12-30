using System.Collections;
using System.Collections.Generic;
using TeamBonk.Scripts.Modal;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Helpers
{
    /// <summary>Several players charge the same thing: the game's own circle over it turns green and has the speed in it.</summary>
    internal static class DuoMark
    {
        /// <summary>And how fast.</summary>
        private static readonly Dictionary<int, float> wanted = [];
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

            wanted[id] = speed;
            if (running.Add(id))
            {
                CoroutineRunner.Instance.Run(Run(circle, id));
            }
        }

        private static IEnumerator Run(Image circle, int id)
        {
            var size = circle.rectTransform.rect.height;
            var plain = circle.color;
            var label = WorldMark.Text(circle.transform, 0f, size * 0.45f);
            label.color = MenuKit.Green;
            circle.color = MenuKit.Green;
            var shown = 0f;
            for (var t = 0f; circle != null && label != null && wanted.TryGetValue(id, out var speed); t += Time.deltaTime)
            {
                if (speed != shown)
                {
                    label.text = $"x{speed:0.#}";
                    (shown, t) = (speed, 0f); // pops again for everyone who joins
                }

                // The circle turns towards the camera, which for a text can mean its back.
                if (GameManager.Instance is { } game && game != null && game.playerCamera != null)
                {
                    label.transform.rotation = game.playerCamera.camera.transform.rotation;
                }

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

        private static readonly List<(WorldMark Mark, TextMeshProUGUI Metres)> marks = [];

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
                    var (mark, label) = MarkAt(used++, pylon);
                    var colour = pylon.charging ? MenuKit.Green : Color.white;
                    mark.SetShown(true);
                    mark.Show(pylon.transform.position + (Vector3.up * Height), colour, pylon.chargeProgress);
                    WorldMark.Set(label, $"{metres:F0} m");
                    label.color = colour;
                }
            }

            for (var i = used; i < marks.Count; i++)
            {
                marks[i].Mark.SetShown(false);
            }
        }

        private static (WorldMark Mark, TextMeshProUGUI Metres) MarkAt(int index, BossPylon pylon)
        {
            if (index < marks.Count && marks[index].Mark.Root != null)
            {
                return marks[index];
            }

            ShrineParts.UseCircle(pylon.circleProgress == null ? null : pylon.circleProgress.sprite);
            var mark = new WorldMark("TeamBonkPylonMark", CircleSize, (Texture)null);
            var made = (mark, mark.Line(0f, 20f, Color.white));
            if (index < marks.Count)
            {
                marks[index] = made; // the old one went down with its stage
            }
            else
            {
                marks.Add(made);
            }

            return made;
        }
    }
}
