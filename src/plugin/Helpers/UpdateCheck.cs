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
    /// Asks GitHub at the start and after every run for the number of the newest release, and installs that release when the player presses the button.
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
        private const string Question = "https://api.github.com/repos/noahwaseaten/teambonk/releases";

        private static string checksum = "";
        private static bool isBeta;
        private static int questions;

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

        private static string Page => Team.Length > 0 ? $"https://thunderstore.io/c/megabonk/p/{Team}/TeamBonk/" : isBeta ? $"{Repository}tag/v{Newer}" : Repository + "latest";

        /// <summary>A mod manager only knows what is on Thunderstore, and there are no betas there.</summary>
        internal static bool HasBetas => !IsManaged;

        /// <summary>After switching the betas on or off.</summary>
        internal static void AskAgain()
        {
            if (State is Step.None or Step.Available or Step.Failed)
            {
                State = Step.None;
                _ = Task.Run(Ask);
            }
        }

        private const float LeastSecondsBetween = 60f;
        private static float askedAt = float.NegativeInfinity;

        /// <summary>The main menu is there: the game has started, or a run is over. What is known stays until the new answer.</summary>
        internal static void OnMainMenu()
        {
            if (ModConfig.CheckForUpdates.Value && Time.unscaledTime >= askedAt + LeastSecondsBetween)
            {
                askedAt = Time.unscaledTime;
                _ = Task.Run(Ask);
            }
        }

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
            Step.Failed => ("That didn't work", "Open Page"),
            _ => ($"{(isBeta ? "Beta" : "TeamBonk")} {Newer} is out", IsManaged || checksum.Length == 0 ? "Open Page" : "Update"),
        };

        private static HttpClient Http(int seconds)
        {
            var http = new HttpClient { Timeout = TimeSpan.FromSeconds(seconds) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("TeamBonk");
            return http;
        }

        private static async Task Ask()
        {
            var question = System.Threading.Interlocked.Increment(ref questions);
            try
            {
                var own = MyPluginInfo.PLUGIN_VERSION;
#if DEBUG
                own = Environment.GetEnvironmentVariable("TB_OWNVERSION") ?? own;
#endif
                using var http = Http(15);
                var found = Release.Newest(own, await http.GetStringAsync(Team.Length > 0 ? $"https://thunderstore.io/api/experimental/package/{Team}/TeamBonk/"
                    : ModConfig.BetaVersions.Value && HasBetas ? Question + "?per_page=10" : Question + "/latest"));
                if (question != questions || State is Step.Installing or Step.Installed)
                {
                    return; // asked again since, or the button was faster
                }

                (Newer, checksum, isBeta) = (found?.Version ?? "", found?.Checksum ?? "", found?.IsBeta ?? false);
                State = found != null ? Step.Available : Step.None;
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
    }
}
