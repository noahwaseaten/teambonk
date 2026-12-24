using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>Where the health bars of bosses end, at the top of the screen, so that nothing of ours lies on them.</summary>
    internal static class BossBars
    {
        private static TargetOfInterestUi bars;
        private static float nextSearch;

        /// <returns>How far it is from the top of the screen, in its own units, to the end of the lowest bar; 0 without a boss.</returns>
        internal static float Below(RectTransform screen)
        {
            if (bars == null && Time.unscaledTime >= nextSearch)
            {
                nextSearch = Time.unscaledTime + 1f; // asked every frame, and a search goes through the whole scene
                bars = Object.FindObjectOfType<TargetOfInterestUi>(true);
            }

            var lowest = 0f;
            for (var i = 0; bars != null && i < bars.prefabs.Count; i++)
            {
                var bar = bars.prefabs[i];
                if (bar == null || !bar.gameObject.activeInHierarchy || bar.canvasGroup.alpha < 0.05f)
                {
                    continue;
                }

                var rect = bar.hpBar.rectTransform;
                var end = screen.InverseTransformPoint(rect.TransformPoint(new Vector3(0f, rect.rect.yMin, 0f))).y;
                lowest = Mathf.Max(lowest, screen.rect.yMax - end);
            }

            return lowest;
        }
    }
}
