using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace TeamBonk.Common
{
    /// <summary>A published version that is newer than the running one.</summary>
    public sealed class Release
    {
        public string Version { get; init; } = "";
        public bool IsBeta { get; init; }

        /// <summary>SHA-256 of the package for installations without a mod manager. Empty if there is none.</summary>
        public string Checksum { get; init; } = "";

        /// <param name="answer">From GitHub one release or a list of them, from Thunderstore one package.</param>
        /// <returns>The newest one, or null if none is newer than <paramref name="own"/>.</returns>
        public static Release? Newest(string own, string answer)
        {
            using var document = JsonDocument.Parse(answer);
            var root = document.RootElement;
            return (root.ValueKind == JsonValueKind.Array ? root.EnumerateArray().ToArray() : new[] { root })
                .Select(Read)
                .Where(r => IsNewer(r.Version, own))
                .Aggregate((Release?)null, (best, r) => best == null || IsNewer(r.Version, best.Version) ? r : best);
        }

        private static bool IsNewer(string one, string other) =>
            System.Version.TryParse(one, out var a) && System.Version.TryParse(other, out var b) && a > b;

        private static Release Read(JsonElement one)
        {
            if (one.ValueKind != JsonValueKind.Object || Flag(one, "draft"))
            {
                return new Release();
            }

            if (one.TryGetProperty("latest", out var latest) && latest.ValueKind == JsonValueKind.Object)
            {
                return new Release { Version = Text(latest, "version_number") };
            }

            var tag = Text(one, "tag_name");
            var version = tag.StartsWith("v", StringComparison.Ordinal) ? tag[1..] : tag;
            const string kind = "sha256:";
            var digest = Files(one).Where(f => Text(f, "name") == $"TeamBonk-{version}.zip").Select(f => Text(f, "digest")).FirstOrDefault() ?? "";
            return new Release
            {
                Version = version,
                IsBeta = Flag(one, "prerelease"),
                Checksum = digest.StartsWith(kind, StringComparison.Ordinal) ? digest[kind.Length..] : "",
            };
        }

        private static IEnumerable<JsonElement> Files(JsonElement release) =>
            release.TryGetProperty("assets", out var files) && files.ValueKind == JsonValueKind.Array ? files.EnumerateArray() : Enumerable.Empty<JsonElement>();

        private static string Text(JsonElement one, string name) =>
            one.ValueKind == JsonValueKind.Object && one.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

        private static bool Flag(JsonElement one, string name) => one.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
    }
}
