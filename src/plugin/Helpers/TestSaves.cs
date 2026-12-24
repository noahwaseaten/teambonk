#if DEBUG
using HarmonyLib;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// Debug builds only: a test copy keeps its saves in its own <c>test-saves</c> folder when that folder exists, so hands-off
    /// sessions never touch the player's real progress.
    /// </summary>
    [HarmonyPatch(typeof(SaveManager))]
    internal static class TestSaves
    {
        internal static readonly string Folder = System.IO.Path.Combine(BepInEx.Paths.GameRootPath, "test-saves");
        internal static readonly bool Enabled = System.IO.Directory.Exists(Folder);
        private static bool logged;

        [HarmonyPostfix, HarmonyPatch(nameof(SaveManager.GetDataPath))]
        private static void GetDataPath(ref string __result) => Redirect(ref __result);

        [HarmonyPostfix, HarmonyPatch(nameof(SaveManager.GetDataPathDefault))]
        private static void GetDataPathDefault(ref string __result) => Redirect(ref __result);

        private static void Redirect(ref string path)
        {
            if (!Enabled || path == null)
            {
                return;
            }

            path = path.Replace(Application.persistentDataPath, Folder);
            if (!logged)
            {
                logged = true;
                Plugin.Log.LogInfo($"[bot] saves redirected to {path}");
            }
        }
    }
}
#endif
