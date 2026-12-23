using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;

namespace TeamBonk.Common
{
    /// <summary>Puts a downloaded release in the place of the running one. Windows keeps a library in use from being written, but not from being renamed.</summary>
    public static class PluginFiles
    {
        private const string Old = ".old", New = ".new";

        /// <summary>All of it or nothing: on any failure the folder is as it was, and this throws.</summary>
        public static void Replace(byte[] package, string sha256, string folder)
        {
            if (!Convert.ToHexString(SHA256.HashData(package)).Equals(sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("the download is damaged or not the published one");
            }

            Clean(folder);
            var names = new List<string>();
            using (var zip = new ZipArchive(new MemoryStream(package)))
            {
                // By name alone, so that nothing in the archive can choose another folder.
                foreach (var entry in zip.Entries.Where(e => e.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
                {
                    entry.ExtractToFile(Path.Combine(folder, Path.GetFileName(entry.Name) + New), overwrite: true);
                    names.Add(Path.GetFileName(entry.Name));
                }
            }

            if (!names.Contains("TeamBonk.dll"))
            {
                Clean(folder);
                throw new InvalidDataException("the download has no TeamBonk in it");
            }

            var replaced = new List<string>();
            try
            {
                foreach (var name in names)
                {
                    var path = Path.Combine(folder, name);
                    if (File.Exists(path))
                    {
                        File.Move(path, path + Old);
                    }

                    replaced.Add(path);
                    File.Move(path + New, path);
                }
            }
            catch
            {
                foreach (var path in replaced.Where(p => File.Exists(p + Old)))
                {
                    File.Move(path + Old, path, overwrite: true);
                }

                Clean(folder);
                throw;
            }
        }

        /// <summary>At the next start nothing holds the old files any more.</summary>
        public static void Clean(string folder)
        {
            foreach (var file in Directory.GetFiles(folder).Where(f => f.EndsWith(".dll" + Old) || f.EndsWith(".dll" + New)))
            {
                File.Delete(file);
            }
        }
    }
}
