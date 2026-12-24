using System;
using System.IO;
using System.Linq;
using TeamBonk.Common;
using Xunit;

namespace TeamBonk.Tests
{
    public sealed class SaveBackupTests : IDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "teambonk-saves-" + Guid.NewGuid());
        private DateTime now = new(2026, 12, 24, 14, 0, 0);

        private string Saves => Path.Combine(root, "Saves");
        private string Backups => Path.Combine(root, "TeamBonk Backups");
        private string Progress => Path.Combine(Saves, "CloudDir", "1", "progression.json");

        public void Dispose() => Directory.Delete(root, true);

        private SaveBackup.Result Start(string progress)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Progress)!);
            File.WriteAllText(Progress, progress);
            now = now.AddMinutes(1);
            return SaveBackup.Make(Saves, Backups, now);
        }

        private string InBackup(int index) => File.ReadAllText(Path.Combine(SaveBackup.All(Backups)[index], "CloudDir", "1", "progression.json"));

        [Fact]
        public void Only_changed_saves_are_copied()
        {
            Assert.Equal(SaveBackup.Result.NoSaves, SaveBackup.Make(Saves, Backups, now));
            Assert.Equal(SaveBackup.Result.Made, Start("a"));
            Assert.Equal(SaveBackup.Result.Unchanged, Start("a"));
            Assert.Equal(SaveBackup.Result.Made, Start("b"));
            Assert.Equal("a", InBackup(0));
            Assert.Equal("b", InBackup(1));
            Assert.Equal("b", File.ReadAllText(Progress));
        }

        [Theory]
        [InlineData("")]
        [InlineData("\0\0\0\0")]
        public void A_damaged_save_does_not_push_out_a_good_copy(string damaged)
        {
            Start("good");
            Assert.Equal(SaveBackup.Result.Damaged, Start(damaged));
            Assert.Equal("good", InBackup(0));
            Assert.Single(SaveBackup.All(Backups));
        }

        [Fact]
        public void The_first_copy_and_the_newest_stay_and_so_does_what_a_player_put_there()
        {
            var own = Directory.CreateDirectory(Path.Combine(Backups, "my own")).FullName;
            for (var i = 0; i < 30; i++)
            {
                Start($"save {i}");
            }

            var all = SaveBackup.All(Backups);
            Assert.Equal(SaveBackup.Kept + 1, all.Count);
            Assert.Equal("save 0", InBackup(0));
            Assert.Equal("save 10", InBackup(1));
            Assert.Equal("save 29", InBackup(all.Count - 1));
            Assert.True(Directory.Exists(own));
        }

        [Fact]
        public void What_a_crash_left_half_done_does_not_count()
        {
            Directory.CreateDirectory(Path.Combine(Backups, "2026-12-24 13.00.00.unfinished"));
            Assert.Equal(SaveBackup.Result.Made, Start("a"));
            Assert.Single(SaveBackup.All(Backups));
        }
    }
}
