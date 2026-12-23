using Assets.Scripts.UI;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Patches
{
    /// <summary>
    /// The level-up window lays out its panel of stats at once, again a frame later, and the canvas does it a third time before drawing.
    /// That was 20 of the 45 ms that a level-up made the game stand still. Asking the canvas to do it leaves the one before drawing.
    /// </summary>
    [HarmonyPatch(typeof(UiUtility), nameof(UiUtility.RebuildUi))]
    internal static class UiUtilityPatches
    {
        public static bool Prefix(Transform root)
        {
            var rect = root == null ? null : root.GetComponent<RectTransform>();
            if (rect == null)
            {
                return true;
            }

#if DEBUG
            if (System.Environment.GetEnvironmentVariable("TB_LAYOUT") == "game")
            {
                return true;
            }

            if (seen.Add(root.name))
            {
                Plugin.Log.LogInfo($"[layout] {root.name} in {root.root.name}, below {root.parent?.name}");
            }
#endif
            LayoutRebuilder.MarkLayoutForRebuild(rect);
            return false;
        }

#if DEBUG
        private static readonly System.Collections.Generic.HashSet<string> seen = [];
#endif
    }
}
