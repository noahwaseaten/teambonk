using UnityEngine;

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
        internal static GameObject Circle { get; private set; }
        internal static GameObject Start { get; private set; }
        internal static GameObject Loop { get; private set; }
        internal static GameObject Abort { get; private set; }
        internal static GameObject Complete { get; private set; }
        internal static GameObject Burst { get; private set; }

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
            Circle = Keep(shrine.circleProgress.transform.parent.gameObject);
            Start = Keep(shrine.audioStart.gameObject);
            Loop = Keep(shrine.audioLoop.gameObject);
            Abort = Keep(shrine.audioAbort.gameObject);
            Complete = Keep(shrine.audioComplete.gameObject);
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

        /// <summary>The circle that fills up, this wide in the units of its parent. Its first child is what fills.</summary>
        internal static UnityEngine.UI.Image AddCircle(Transform parent, float size)
        {
            if (Circle == null)
            {
                return null;
            }

            var copy = Object.Instantiate(Circle);
            copy.SetActive(true);
            var rect = copy.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one * (size / rect.rect.width);
            foreach (var group in Il2CppFindHelper.RuntimeGetComponentsInChildren<CanvasGroup>(copy, true))
            {
                group.alpha = 1f; // a shrine fades its circle in when somebody comes
            }

            var fill = rect.GetChild(0).GetComponent<UnityEngine.UI.Image>();
            fill.fillAmount = 0f;
            return fill;
        }
    }
}
