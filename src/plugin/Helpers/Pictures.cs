using System;
using System.Collections.Generic;
using System.IO;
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

        private static Texture2D steam;
        private static bool lookedForSteam;

        /// <summary>
        /// Steam's icon as the Steam program on this computer has it. It belongs to Valve, so the mod brings none of its own. Null where there
        /// is no Steam.
        /// </summary>
        internal static Texture2D Steam
        {
            get
            {
                if (!lookedForSteam)
                {
                    lookedForSteam = true;
                    try
                    {
                        steam = LoadSteam();
                    }
                    catch (Exception ex)
                    {
                        Plugin.Log.LogWarning($"[picture] no Steam icon: {ex.Message}");
                    }
                }

                return steam;
            }
        }

        private static unsafe Texture2D LoadSteam()
        {
            const int Size = 48, Header = 40;
            var folder = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
            var path = Path.Combine(folder ?? "", "public", "steam_tray.ico");
            if (string.IsNullOrEmpty(folder) || !File.Exists(path))
            {
                return null;
            }

            // An icon file is a list of the same picture in many sizes. This one is 32 bits per pixel, from the bottom row up like the engine's.
            var file = File.ReadAllBytes(path);
            for (int i = 0, at = 6; i < BitConverter.ToUInt16(file, 4); i++, at += 16)
            {
                var start = BitConverter.ToInt32(file, at + 12) + Header;
                if (file[at] != Size || file[at + 1] != Size || BitConverter.ToUInt16(file, at + 6) != 32 || start < Header || start + (Size * Size * 4) > file.Length)
                {
                    continue;
                }

                var texture = new Texture2D(Size, Size, TextureFormat.BGRA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                fixed (byte* data = &file[start])
                {
                    texture.LoadRawTextureData((IntPtr)data, Size * Size * 4);
                }

                texture.Apply();
                return texture;
            }

            return null;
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
