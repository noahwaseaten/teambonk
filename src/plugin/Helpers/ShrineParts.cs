using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// What the game's charge shrine shows and plays, for the graves: everybody knows already what it means. Taken from the first
    /// shrine seen and kept, because the last boss's arena has none.
    /// </summary>
    internal static class ShrineParts
    {
        /// <summary>The shrine's humming starts low and ends high.</summary>
        internal const float LowPitch = 0.5f;
        internal const float HighPitch = 1.5f;

        internal static Mesh Dome { get; private set; }
        internal static Material DomeLook { get; private set; }
        private static Sprite circle;
        internal static GameObject Start { get; private set; }
        internal static GameObject Loop { get; private set; }
        internal static GameObject Abort { get; private set; }
        internal static GameObject Complete { get; private set; }
        internal static GameObject Burst { get; private set; }
        /// <summary>What a Beacon puts around a shrine, one metre wide, without the healing.</summary>
        internal static GameObject Ring { get; private set; }

        internal static void Find()
        {
            var shrine = DomeLook != null ? null : Object.FindObjectOfType<ChargeShrine>(true);
            if (shrine == null)
            {
                return;
            }

            Dome = shrine.zoneRenderer.GetComponent<MeshFilter>().sharedMesh;
            DomeLook = shrine.zoneRenderer.sharedMaterial;
            Burst = shrine.finishParticles;
            Dome.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            DomeLook.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            Burst.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            circle = shrine.circleProgress.sprite;
            circle.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            Start = Keep(shrine.audioStart.gameObject);
            Loop = Keep(shrine.audioLoop.gameObject);
            Abort = Keep(shrine.audioAbort.gameObject);
            Complete = Keep(shrine.audioComplete.gameObject);
            Ring = Keep(shrine.healingZone);
            Object.DestroyImmediate(Ring.GetComponent<HealingZone>());
            foreach (var solid in Il2CppFindHelper.RuntimeGetComponentsInChildren<Collider>(Ring, true))
            {
                Object.DestroyImmediate(solid); // a wall to the camera that watches a teammate
            }
        }

        /// <summary>A pylon's is the same, for a run that has not seen a shrine.</summary>
        internal static void UseCircle(Sprite other)
        {
            if (circle == null)
            {
                circle = other;
            }
        }

        private static GameObject Keep(GameObject original)
        {
            var copy = Object.Instantiate(original);
            copy.SetActive(false);
            Object.DontDestroyOnLoad(copy);
            return copy;
        }

        /// <param name="everywhere">For the player it is about: their camera may be far away.</param>
        internal static AudioSource Sound(GameObject kept, Vector3 at, bool everywhere)
        {
            if (kept == null)
            {
                return null;
            }

            var copy = Object.Instantiate(kept);
            copy.transform.position = at;
            copy.SetActive(true);
            var sound = copy.GetComponent<AudioSource>();
            sound.spatialBlend = everywhere ? 0f : 1f;
            return sound;
        }

        /// <summary>
        /// The circle that fills up, this wide in the units of its parent. Built from the shrine's picture: a copy of its own keeps
        /// turning towards the camera, which on the screen shows only its edge.
        /// </summary>
        internal static Image AddCircle(Transform parent, float size)
        {
            if (circle == null)
            {
                return null;
            }

            var back = Add(parent, Color.black);
            var fill = Add(back.transform, Color.white);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Radial360;
            fill.fillOrigin = (int)Image.Origin360.Top;
            fill.fillAmount = 0f;
            return fill;

            Image Add(Transform to, Color color)
            {
                var image = new GameObject("TeamBonkCircle").AddComponent<Image>();
                image.sprite = circle;
                image.color = color;
                image.raycastTarget = false;
                var rect = image.rectTransform;
                rect.SetParent(to, false);
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = Vector2.zero;
                rect.sizeDelta = Vector2.one * size;
                return image;
            }
        }
    }
}
