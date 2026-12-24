using HarmonyLib;
using System;
using TeamBonk.Configuration;

namespace TeamBonk.Patches
{
    /// <summary>
    /// "Save progress" off: a team run leaves nothing in the player's save. Skipping the writes is not enough, because the game keeps
    /// what was earned in memory and writes it with the next save, so the save is read again once the run is over.
    /// </summary>
    [HarmonyPatch(typeof(SaveManager))]
    internal static class SaveManagerPatches
    {
        private static bool isDropping;

        /// <summary>What the player has up to here is kept in any case.</summary>
        internal static void OnTeamRunStarting()
        {
            if (isDropping || ModConfig.SaveProgress.Value)
            {
                return;
            }

            SaveManager.Instance.SaveProgression();
            SaveManager.Instance.SaveStats();
            isDropping = true;
            Plugin.Log.LogInfo($"[saves] this run is not saved. {Held()}");
        }

        /// <summary>Every way out of a run leads to the main menu.</summary>
        internal static void OnMainMenu()
        {
            if (!isDropping)
            {
                return;
            }

            isDropping = false;
            try
            {
                var earned = Held();
                SaveManager.Instance.progression.OnDestroy(); // it listens to static events
                SaveManager.Instance.Load(false);
                Plugin.Log.LogInfo($"[saves] back to before the run. {earned} -> {Held()}");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[saves] the save could not be read again: {ex.Message}");
            }
        }

        private static string Held()
        {
            var progress = SaveManager.Instance.progression;
            return $"{progress.silver} silver, {progress.achievements.Count} quests";
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(SaveManager.SaveStats))]
        [HarmonyPatch(nameof(SaveManager.SaveProgression))]
        public static bool Save_Prefix() => !isDropping;
    }
}
