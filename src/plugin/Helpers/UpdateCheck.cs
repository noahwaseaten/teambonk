using System;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using TeamBonk.Configuration;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// Asks GitHub once per start for the number of the newest release. Everyone in a team needs the same version, so it is worth
    /// knowing before friends meet in a lobby. Nothing about the player is sent, and nothing is downloaded.
    /// </summary>
    internal static class UpdateCheck
    {
        private const string Page = "https://github.com/noahwaseaten/teambonk/releases/latest";
        private const string Question = "https://api.github.com/repos/noahwaseaten/teambonk/releases/latest";

        /// <summary>"1.17", or empty when this is the newest or nobody answered.</summary>
        internal static string Newer { get; private set; } = "";

        internal static void Start()
        {
            if (ModConfig.CheckForUpdates.Value)
            {
                _ = Task.Run(Ask);
            }
        }

        internal static void OpenPage() => Application.OpenURL(Page);

        private static async Task Ask()
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("TeamBonk");
                Newer = NewerThan(MyPluginInfo.PLUGIN_VERSION, await http.GetStringAsync(Question));
            }
            catch (Exception ex)
            {
                Plugin.Log.LogInfo($"[update] could not ask for the newest version: {ex.Message}"); // offline is fine
            }
        }

        internal static string NewerThan(string own, string answer)
        {
            var tag = Regex.Match(answer, "\"tag_name\"\\s*:\\s*\"v?([0-9.]+)\"").Groups[1].Value;
            return Version.TryParse(tag, out var newest) && Version.TryParse(own, out var mine) && newest > mine ? tag : "";
        }
    }
}
