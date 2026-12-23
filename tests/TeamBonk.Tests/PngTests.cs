using System.IO;
using TeamBonk.Common;
using Xunit;

namespace TeamBonk.Tests
{
    public class PngTests
    {
        /// <summary>Also fails when somebody saves the pictures in a format that the reader does not know.</summary>
        [Theory]
        [InlineData("wordmark.png", 1100, 257)]
        [InlineData("icon.png", 256, 256)]
        public void Reads_the_pictures_of_the_mod(string name, int width, int height)
        {
            var folder = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (!Directory.Exists(Path.Combine(folder.FullName, "images")))
            {
                folder = folder.Parent;
            }

            using var file = File.OpenRead(Path.Combine(folder.FullName, "images", name));
            var picture = Png.Read(file);

            Assert.Equal((width, height, width * height * 4), (picture.Width, picture.Height, picture.Pixels.Length));
        }
    }
}
