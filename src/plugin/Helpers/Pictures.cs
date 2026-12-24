using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TeamBonk.Common;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>The mod's own pictures, which travel inside its file, and a mouse drawn here.</summary>
    internal static class Pictures
    {
        private static Texture2D wordmark, icon, clock;

        internal static Texture2D Wordmark => wordmark != null ? wordmark : wordmark = Load("wordmark.png");

        internal static Texture2D Icon => icon != null ? icon : icon = Load("icon.png");

        /// <summary>10 by 8 drawings of 64 pixels: the time left in steps of 5 degrees, then the dial with 10 and with 9 marks.</summary>
        internal static Texture2D Clock
        {
            get
            {
                if (clock == null && (clock = Load("laststand.png")) != null)
                {
                    clock.filterMode = FilterMode.Point;
                }

                return clock;
            }
        }

        private static readonly Dictionary<string, Task<(int, int, byte[])>> decoded = [];

        /// <summary>Unpacks them beside the game, long before the first one is shown.</summary>
        internal static void Prepare()
        {
            foreach (var name in new[] { "wordmark.png", "icon.png", "laststand.png" })
            {
                if (!decoded.ContainsKey(name))
                {
                    decoded[name] = Task.Run(() =>
                    {
                        using var stream = typeof(Pictures).Assembly.GetManifestResourceStream(name);
                        return Png.Read(stream);
                    });
                }
            }
        }

        /// <summary>X: outline, L and R: the buttons, W: the rest.</summary>
        private static readonly string[] mouse =
        [
            "..XXXXXXX..",
            ".XLLLXRRRX.",
            "XLLLLXRRRRX",
            "XLLLLXRRRRX",
            "XLLLLXRRRRX",
            "XLLLLXRRRRX",
            "XXXXXXXXXXX",
            "XWWWWWWWWWX",
            "XWWWWWWWWWX",
            "XWWWWWWWWWX",
            "XWWWWWWWWWX",
            ".XWWWWWWWX.",
            "..XXXXXXX..",
        ];

        private static readonly Texture2D[] mice = new Texture2D[2];

        /// <summary>A mouse with one button in a colour, in pixels as big as the game's.</summary>
        internal static Texture2D Mouse(bool isLeft, Color colour)
        {
            ref var picture = ref mice[isLeft ? 0 : 1];
            if (picture != null)
            {
                return picture;
            }

            var (width, height) = (mouse[0].Length, mouse.Length);
            picture = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var part = mouse[height - 1 - y][x];
                    picture.SetPixel(x, y, part == '.' ? Color.clear : part == 'X' ? Color.black : part == (isLeft ? 'L' : 'R') ? colour : Color.white);
                }
            }

            picture.Apply();
            return picture;
        }

        private static unsafe Texture2D Load(string name)
        {
            try
            {
                Prepare();
                var (width, height, pixels) = decoded[name].Result;
                var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
                fixed (byte* data = pixels)
                {
                    texture.LoadRawTextureData((IntPtr)data, pixels.Length); // the one with an array looks different in the running game
                }

                texture.Apply();
                decoded[name] = null; // the texture stays, the bytes need not
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.hideFlags = HideFlags.HideAndDontSave;
                return texture;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[picture] {name}: {ex}");
                return null;
            }
        }
    }
}
