using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using TeamBonk.Common;
using Xunit;

namespace TeamBonk.Tests
{
    public sealed class PluginFilesTests : IDisposable
    {
        private readonly string folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())).FullName;

        public void Dispose() => Directory.Delete(folder, true);

        private static byte[] Package(params string[] names)
        {
            var memory = new MemoryStream();
            using (var zip = new ZipArchive(memory, ZipArchiveMode.Create))
            {
                foreach (var name in names)
                {
                    using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                    writer.Write("new");
                }
            }

            return memory.ToArray();
        }

        private static string Sum(byte[] package) => Convert.ToHexString(SHA256.HashData(package)).ToLowerInvariant();

        private string Read(string name) => File.ReadAllText(Path.Combine(folder, name));

        [Fact]
        public void A_library_in_use_is_replaced_and_cleaned_up_later()
        {
            File.Copy(typeof(Protocol).Assembly.Location, Path.Combine(folder, "TeamBonk.dll"));
            File.WriteAllText(Path.Combine(folder, "notes.txt"), "mine");
            var package = Package("manifest.json", "BepInEx/plugins/TeamBonk/TeamBonk.dll", "../../Extra.dll");
            // As Windows opens a library that a program has loaded: others may read, rename and delete it, but not write.
            using (File.Open(Path.Combine(folder, "TeamBonk.dll"), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                PluginFiles.Replace(package, Sum(package), folder);
            }

            Assert.Equal("new", Read("TeamBonk.dll"));
            Assert.Equal("new", Read("Extra.dll"));
            PluginFiles.Clean(folder);
            Assert.Equal(new[] { "Extra.dll", "TeamBonk.dll", "notes.txt" }, Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal));
        }

        [Fact]
        public void A_wrong_download_changes_nothing()
        {
            File.WriteAllText(Path.Combine(folder, "TeamBonk.dll"), "old");
            var good = Package("TeamBonk.dll");
            var empty = Package("readme.txt");
            Assert.Throws<InvalidDataException>(() => PluginFiles.Replace(good, Sum(empty), folder));
            Assert.Throws<InvalidDataException>(() => PluginFiles.Replace(empty, Sum(empty), folder));

            // The second file cannot be replaced: the first one comes back.
            Directory.CreateDirectory(Path.Combine(folder, "Zzz.dll"));
            var blocked = Package("TeamBonk.dll", "Zzz.dll");
            Assert.ThrowsAny<IOException>(() => PluginFiles.Replace(blocked, Sum(blocked), folder));
            Assert.Equal("old", Read("TeamBonk.dll"));
            Assert.Single(Directory.GetFiles(folder));
        }
    }
}
