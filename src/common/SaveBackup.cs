using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace TeamBonk.Common
{
    /// <summary>
    /// Copies of the game's save folder, one for each start of the game with changed saves. The game keeps only one of its own, and
    /// overwrites that whenever it saves. The first copy, from before the mod, is never thrown away. The saves are only ever read.
    /// </summary>
    public static class SaveBackup
    {
        public const int Kept = 20;
        private const string Stamp = "yyyy-MM-dd HH.mm.ss";
        private const string Unfinished = ".unfinished";

        public enum Result
        {
            Made,
            Unchanged,
            NoSaves,
            /// <summary>A save is empty or full of zeros, as after a crash. It must not push out a good copy.</summary>
            Damaged,
        }

        public static Result Make(string saves, string backups, DateTime now)
        {
            var files = Read(saves);
            if (files.Count == 0)
            {
                return Result.NoSaves;
            }

            if (files.Any(f => f.Key.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && f.Value.All(b => b == 0)))
            {
                return Result.Damaged;
            }

            var made = All(backups);
            if (made.Count > 0 && IsSame(files, Read(made[^1])))
            {
                return Result.Unchanged;
            }

            // Under its name only once it is complete: half a copy is none.
            var target = Path.Combine(backups, now.ToString(Stamp, CultureInfo.InvariantCulture));
            var draft = target + Unfinished;
            foreach (var (name, content) in files)
            {
                var path = Path.Combine(draft, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, content);
            }

            if (!IsSame(files, Read(draft)))
            {
                Directory.Delete(draft, true);
                throw new IOException("the copy is not the same as the saves");
            }

            Directory.Move(draft, target);
            made = All(backups);
            foreach (var old in made.Skip(1).Take(made.Count - 1 - Kept))
            {
                Directory.Delete(old, true);
            }

            return Result.Made;
        }

        /// <summary>Oldest first. Only folders named by this class: what a player puts there stays.</summary>
        public static List<string> All(string backups) => !Directory.Exists(backups) ? new List<string>() : Directory.GetDirectories(backups)
            .Where(d => DateTime.TryParseExact(Path.GetFileName(d), Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            .OrderBy(d => Path.GetFileName(d), StringComparer.Ordinal).ToList();

        private static Dictionary<string, byte[]> Read(string folder) => !Directory.Exists(folder) ? new Dictionary<string, byte[]>() : Directory
            .GetFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(folder, f), File.ReadAllBytes);

        private static bool IsSame(Dictionary<string, byte[]> one, Dictionary<string, byte[]> other) =>
            one.Count == other.Count && one.All(f => other.TryGetValue(f.Key, out var content) && f.Value.AsSpan().SequenceEqual(content));
    }
}
