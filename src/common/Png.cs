using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace TeamBonk.Common
{
    /// <summary>
    /// Reads the mod's own pictures: 8 bits per channel with transparency, not interlaced. The engine's reader for these files is
    /// not part of the game.
    /// </summary>
    public static class Png
    {
        /// <summary>Red, green, blue, alpha for each pixel, from the bottom row up as the engine wants them.</summary>
        public static (int Width, int Height, byte[] Pixels) Read(Stream file)
        {
            using var reader = new BinaryReader(file);
            reader.ReadBytes(8); // signature
            var (width, height) = (0, 0);
            using var packed = new MemoryStream();
            for (var kind = ""; kind != "IEND";)
            {
                var length = BinaryPrimitives.ReadInt32BigEndian(reader.ReadBytes(4));
                kind = Encoding.ASCII.GetString(reader.ReadBytes(4));
                var data = reader.ReadBytes(length);
                reader.ReadBytes(4); // checksum
                if (kind == "IHDR")
                {
                    width = BinaryPrimitives.ReadInt32BigEndian(data);
                    height = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(4));
                    if (data[8] != 8 || data[9] != 6 || data[12] != 0)
                    {
                        throw new NotSupportedException("Save it as 8-bit RGBA without interlacing.");
                    }
                }
                else if (kind == "IDAT")
                {
                    packed.Write(data);
                }
            }

            packed.Position = 0;
            using var unpacked = new MemoryStream();
            using (var zlib = new ZLibStream(packed, CompressionMode.Decompress))
            {
                zlib.CopyTo(unpacked);
            }

            // Each row starts with how it was predicted from its neighbours: left, up and up-left.
            var (raw, stride) = (unpacked.GetBuffer(), width * 4);
            var pixels = new byte[stride * height];
            for (var y = 0; y < height; y++)
            {
                var from = y * (stride + 1);
                var to = (height - 1 - y) * stride;
                for (var x = 0; x < stride; x++)
                {
                    int left = x < 4 ? 0 : pixels[to + x - 4], up = y == 0 ? 0 : pixels[to + stride + x], corner = x < 4 || y == 0 ? 0 : pixels[to + stride + x - 4];
                    var guess = raw[from] switch { 0 => 0, 1 => left, 2 => up, 3 => (left + up) / 2, _ => Paeth(left, up, corner) };
                    pixels[to + x] = (byte)(raw[from + 1 + x] + guess);
                }
            }

            return (width, height, pixels);
        }

        private static int Paeth(int left, int up, int corner)
        {
            var (a, b, c) = (Math.Abs(up - corner), Math.Abs(left - corner), Math.Abs(left + up - (2 * corner)));
            return a <= b && a <= c ? left : b <= c ? up : corner;
        }
    }
}
