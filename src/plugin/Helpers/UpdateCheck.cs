using System;
using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using TeamBonk.Common;
using TeamBonk.Configuration;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// Asks GitHub once per start for the number of the newest release, and installs that release when the player presses the button.
    /// An installation of a mod manager asks Thunderstore instead, and the manager does the updating. Packages there may not be able to
    /// update themselves, so the build for Thunderstore (-p:Thunderstore=true) has no code for it.
    /// Everyone in a team needs the same version, so it is worth knowing before friends meet in a lobby. Nothing about the player is sent.
    /// </summary>
    internal static class UpdateCheck
    {
        internal enum Step
        {
            None,
            Available,
            Installing,
            Installed,
            Failed,
        }

        private const string Repository = "https://github.com/noahwaseaten/teambonk/releases/";
        private const string Question = "https://api.github.com/repos/noahwaseaten/teambonk/releases/latest";

        private static string checksum = "";

        /// <summary>"1.17"</summary>
        internal static string Newer { get; private set; } = "";

        internal static Step State { get; private set; }

        private static string Folder => Path.GetDirectoryName(typeof(UpdateCheck).Assembly.Location);

        /// <summary>Installed by a mod manager, which leaves its own note beside the files and wants to do the updating.</summary>
#if THUNDERSTORE
        private static bool IsManaged => true;
#else
        private static bool IsManaged => File.Exists(Path.Combine(Folder, "manifest.json")) || File.Exists(Path.Combine(Folder, "..", "manifest.json"));
#endif

        /// <summary>Mod managers name the folder "Team-TeamBonk". Empty for a zip that was unpacked by hand.</summary>
        private static string Team => IsManaged ? Regex.Match(Folder, @"[\\/]([A-Za-z0-9_]+)-TeamBonk(?=[\\/]|$)", RegexOptions.RightToLeft).Groups[1].Value : "";

        private static string Page => Team.Length > 0 ? $"https://thunderstore.io/c/megabonk/p/{Team}/TeamBonk/" : Repository + "latest";

        internal static void Start()
        {
#if !THUNDERSTORE
            try
            {
                PluginFiles.Clean(Folder);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogInfo($"[update] files of the last version are still there: {ex.Message}");
            }
#endif

            if (ModConfig.CheckForUpdates.Value)
            {
                _ = Task.Run(Ask);
            }
        }

        /// <summary>The one button of the note: install, and once that is done, close the game.</summary>
        internal static void Press()
        {
            if (State == Step.Installed)
            {
                Application.Quit();
            }
            else if (State == Step.Failed || IsManaged || checksum.Length == 0)
            {
                Application.OpenURL(Page);
            }
#if !THUNDERSTORE
            else if (State == Step.Available)
            {
                State = Step.Installing;
                _ = Task.Run(Install);
            }
#endif
        }

        internal static (string Text, string Button) Note() => State switch
        {
            Step.Installing => ($"Installing {Newer}...", "Wait"),
            Step.Installed => ("Restart the game", "Quit"),
            Step.Failed => ("That did not work", "Open Page"),
            _ => ($"TeamBonk {Newer} is out", IsManaged || checksum.Length == 0 ? "Open Page" : "Update"),
        };

        private static HttpClient Http(int seconds)
        {
            var http = new HttpClient { Timeout = TimeSpan.FromSeconds(seconds) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("TeamBonk");
            return http;
        }

        private static async Task Ask()
        {
            try
            {
                var own = MyPluginInfo.PLUGIN_VERSION;
#if DEBUG
                own = Environment.GetEnvironmentVariable("TB_OWNVERSION") ?? own;
#endif
                using var http = Http(15);
                var answer = await http.GetStringAsync(Team.Length > 0 ? $"https://thunderstore.io/api/experimental/package/{Team}/TeamBonk/" : Question);
                Newer = NewerThan(own, answer);
                checksum = ChecksumOf($"TeamBonk-{Newer}.zip", answer);
                State = Newer.Length > 0 ? Step.Available : Step.None;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogInfo($"[update] could not ask for the newest version: {ex.Message}"); // offline is fine
            }
        }

#if !THUNDERSTORE
        private static async Task Install()
        {
            try
            {
                using var http = Http(120);
                PluginFiles.Replace(await http.GetByteArrayAsync($"{Repository}download/v{Newer}/TeamBonk-{Newer}.zip"), checksum, Folder);
                State = Step.Installed;
                Plugin.Log.LogInfo($"[update] {Newer} is installed and used from the next start.");
            }
            catch (Exception ex)
            {
                State = Step.Failed;
                Plugin.Log.LogWarning($"[update] {Newer} could not be installed, everything is as before: {ex.Message}");
            }
        }
#endif

#if DEBUG
        internal static void Pretend(Step step) => (Newer, checksum, State) = ("1.17", "-", step);
#endif

        internal static string NewerThan(string own, string answer)
        {
            var tag = Regex.Match(answer, "\"(?:tag_name|version_number)\"\\s*:\\s*\"v?([0-9.]+)\"").Groups[1].Value;
            return Version.TryParse(tag, out var newest) && Version.TryParse(own, out var mine) && newest > mine ? tag : "";
        }

        /// <summary>Each file of a release is described by an object of its own, which holds another one only for who uploaded it.</summary>
        internal static string ChecksumOf(string file, string answer) =>
            Regex.Match(answer, "\"name\"\\s*:\\s*\"" + Regex.Escape(file) + "\"(?:(?!\"name\"\\s*:).)*?\"digest\"\\s*:\\s*\"sha256:([0-9a-f]{64})\"", RegexOptions.Singleline).Groups[1].Value;
    }
}
