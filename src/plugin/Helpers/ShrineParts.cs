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
        internal const float HighPitch = 1f; // in tune with the finish

        internal static Mesh Dome { get; private set; }
        internal static Material DomeLook { get; private set; }
        private static Sprite circle;
        internal static GameObject Start { get; private set; }
        internal static GameObject Loop { get; private set; }
        internal static GameObject Abort { get; private set; }
        internal static GameObject Dig { get; private set; }
        internal static GameObject Finish { get; private set; }
        internal static float LoopVolume { get; private set; }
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
            AddSounds(shrine);
            Ring = Keep(shrine.healingZone);
            Object.DestroyImmediate(Ring.GetComponent<HealingZone>());
            foreach (var solid in Il2CppFindHelper.RuntimeGetComponentsInChildren<Collider>(Ring, true))
            {
                Object.DestroyImmediate(solid); // a wall to the camera that watches a teammate
            }
        }

        /// <summary>
        /// Those of the lamps in the crypt's last room, which every stage has somewhere under the map: the hum and the finish are made for
        /// each other, both in C and G. The shrine's own hum has nothing to do with how it ends.
        /// </summary>
        private static void AddSounds(ChargeShrine shrine)
        {
            var lamp = Object.FindObjectOfType<BossLamp>(true);
            if (lamp == null)
            {
                Plugin.Log.LogInfo("[revive] no lamp here; graves sound like shrines.");
            }

            GameObject Take(AudioSource ofLamp, AudioSource ofShrine, float volume)
            {
                var kept = Keep((ofLamp != null ? ofLamp : ofShrine).gameObject);
                var sound = kept.GetComponent<AudioSource>();
                sound.clip.hideFlags |= HideFlags.DontUnloadUnusedAsset;
                sound.volume = ofLamp != null ? volume : sound.volume;
                return kept;
            }

            Start = Take(lamp?.audioStart, shrine.audioStart, 0.35f);
            Loop = Take(lamp?.audioLoop, shrine.audioLoop, 0.6f);
            LoopVolume = Loop.GetComponent<AudioSource>().volume;
            Abort = Take(lamp?.audioAbort, shrine.audioAbort, 0.3f);
            Dig = Take(lamp?.audioStart, shrine.audioStart, 0.25f);
            Finish = Take(lamp?.audioComplete, shrine.audioComplete, 0.55f);
        }

        /// <summary>In half tones from the lamp's start, an F sharp: G A C D E G A C, up to the note of the finish.</summary>
        private static readonly int[] notes = [-11, -9, -6, -4, -2, 1, 3, 6];

        /// <summary>For a dig: higher the further they are.</summary>
        internal static float NoteAt(float share) => Mathf.Pow(2f, notes[Mathf.RoundToInt(Mathf.Clamp01(share) * (notes.Length - 1))] / 12f);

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
