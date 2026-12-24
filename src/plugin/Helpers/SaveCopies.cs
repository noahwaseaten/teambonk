using System;
using System.IO;
using TeamBonk.Common;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>Copies the player's saves beside them before the game has opened them.</summary>
    internal static class SaveCopies
    {
        internal static void Make()
        {
            try
            {
                var folder = Application.persistentDataPath;
#if DEBUG
                folder = TestSaves.Enabled ? TestSaves.Folder : folder;
#endif
                var backups = Path.Combine(folder, "TeamBonk Backups");
                var result = SaveBackup.Make(Path.Combine(folder, "Saves"), backups, DateTime.Now);
                if (result == SaveBackup.Result.Damaged)
                {
                    Plugin.Log.LogWarning("[saves] a save is empty, probably after a crash. The last good ones are in the folder \"TeamBonk Backups\" beside it.");
                }
                else
                {
                    Plugin.Log.LogInfo($"[saves] backup: {result}, {SaveBackup.All(backups).Count} kept.");
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[saves] no backup this time: {ex.Message}");
            }
        }
    }
}
