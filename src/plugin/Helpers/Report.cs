using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using TeamBonk.Common;
using TeamBonk.Configuration;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// What a player can send when something broke: the log without anything private, in the clipboard and beside the log, and the page to
    /// paste it into. Nothing leaves the computer until the player sends it.
    /// </summary>
    internal static class Report
    {
        private const string Page = "https://github.com/noahwaseaten/teambonk/issues/new?template=bug_report.yml&version=";
        private const string FileName = "TeamBonk-report.txt";

        private static readonly HashSet<string> names = new();

        /// <summary>Everybody who was in a lobby since the game started, because the log still has them.</summary>
        internal static void Knows(string name)
        {
            // Without Steam and without a name of their own, people are "Player", and so is half of the log.
            if (!string.IsNullOrWhiteSpace(name) && name != (string)ModConfig.PlayerName.DefaultValue)
            {
                names.Add(name);
            }
        }

        /// <returns>Whether it is in the clipboard. If not, it is only in the file.</returns>
        internal static bool Copy()
        {
            Knows(Services.SteamFriends.Instance.OwnName);
            var others = IL2CPPChainloader.Instance.Plugins.Values.Select(p => $"{p.Metadata.Name} {p.Metadata.Version}").OrderBy(n => n);
            var about = $"TeamBonk {MyPluginInfo.PLUGIN_VERSION}, game {Application.version}, BepInEx {Paths.BepInExVersion}\nMods: {string.Join(", ", others)}";
            var text = ProblemReport.Make(about, ReadLines(Path.Combine(Paths.BepInExRootPath, "LogOutput.log")), names,
                ReadLines(Services.UnityExceptionDiagnostics.ResolvePlayerLogPath()));
            File.WriteAllText(Path.Combine(Paths.BepInExRootPath, FileName), text);
            Application.OpenURL(Page + MyPluginInfo.PLUGIN_VERSION);
            try
            {
                GUIUtility.systemCopyBuffer = text;
                return true;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogInfo($"[report] the clipboard is busy, so it is only in {FileName}: {ex.Message}"); // another program can hold it
                return false;
            }
        }

        private static List<string> ReadLines(string path)
        {
            var lines = new List<string>();
            if (!File.Exists(path))
            {
                return lines;
            }

            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); // both are still being written
            using var reader = new StreamReader(file);
            while (reader.ReadLine() is { } line)
            {
                lines.Add(line);
            }

            return lines;
        }
    }
}
