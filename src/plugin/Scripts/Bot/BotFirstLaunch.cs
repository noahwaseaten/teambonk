#if DEBUG
using HarmonyLib;
using TeamBonk.Configuration;
using TeamBonk.Helpers;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>A copy with an empty save opens on the photosensitivity warning, which would hold a bot forever.</summary>
    [HarmonyPatch(typeof(PhotosensWarning))]
    internal static class BotFirstLaunch
    {
        private static PhotosensWarning warning;

        [HarmonyPostfix]
        [HarmonyPatch(nameof(PhotosensWarning.Start))]
        public static void Start_Postfix(PhotosensWarning __instance) => warning = __instance;

        internal static void Confirm()
        {
            if (warning != null && ModConfig.BotMode.Value && AutoPick.Click(warning.btn))
            {
                Plugin.Log.LogInfo("[bot] confirmed the photosensitivity warning.");
                warning = null;
            }
        }
    }
}
#endif
