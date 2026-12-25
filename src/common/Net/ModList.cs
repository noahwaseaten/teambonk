using System.Security.Cryptography;
using System.Text;
using LiteNetLib.Utils;

namespace TeamBonk.Common.Net
{
    /// <summary>A mod, or something that a mod adds to the game, such as a character. Without those the game cannot show a teammate who uses them.</summary>
    public sealed record ModEntry(string Name, string Version, bool IsContent);

    /// <param name="Mine">Null when only the host has it.</param>
    /// <param name="Theirs">Null when only this player has it.</param>
    public sealed record ModDifference(string Name, bool IsContent, string? Mine, string? Theirs);

    /// <summary>Which mods a player has. Guests send two short numbers, and only when those differ does the host answer with its list.</summary>
    public static class ModList
    {
        private const int MaxEntries = 400;
        private const int MaxText = 80;

        /// <summary>The same for the same mods, in whatever order they were loaded.</summary>
        public static ulong Fingerprint(IEnumerable<ModEntry> mods, bool content)
        {
            var lines = mods.Where(m => m.IsContent == content).Select(m => $"{Cut(m.Name)}\t{Cut(m.Version)}").Distinct().OrderBy(l => l, StringComparer.Ordinal);
            return BitConverter.ToUInt64(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", lines))));
        }

        /// <summary>What stands in the way of joining comes first.</summary>
        public static List<ModDifference> Compare(IEnumerable<ModEntry> mine, IEnumerable<ModEntry> theirs)
        {
            var here = ByName(mine);
            var there = ByName(theirs);
            return here.Keys.Union(there.Keys)
                .Select(key => new ModDifference(key.Name, key.IsContent, here.GetValueOrDefault(key), there.GetValueOrDefault(key)))
                .Where(d => d.Mine != d.Theirs)
                .OrderByDescending(d => d.IsContent)
                .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>Two with one name count as one with both versions.</summary>
        private static Dictionary<(string Name, bool IsContent), string> ByName(IEnumerable<ModEntry> mods) =>
            mods.GroupBy(m => (Cut(m.Name), m.IsContent))
                .ToDictionary(g => g.Key, g => string.Join(", ", g.Select(m => Cut(m.Version)).Distinct().OrderBy(v => v, StringComparer.Ordinal)));

        public static void Write(NetDataWriter writer, IReadOnlyCollection<ModEntry> mods)
        {
            writer.Put((ushort)Math.Min(mods.Count, MaxEntries));
            foreach (var mod in mods.Take(MaxEntries))
            {
                writer.Put(Cut(mod.Name));
                writer.Put(Cut(mod.Version));
                writer.Put(mod.IsContent);
            }
        }

        public static List<ModEntry> Read(NetDataReader reader)
        {
            var mods = new List<ModEntry>();
            for (var left = Math.Min((int)reader.GetUShort(), MaxEntries); left > 0; left--)
            {
                mods.Add(new ModEntry(reader.GetString(MaxText), reader.GetString(MaxText), reader.GetBool()));
            }

            return mods;
        }

        /// <summary>They come from other mods and other computers, and end up on the screen.</summary>
        private static string Cut(string text)
        {
            var clean = new string(text.Where(c => !char.IsControl(c)).ToArray());
            return clean.Length > MaxText ? clean[..MaxText] : clean;
        }
    }
}
