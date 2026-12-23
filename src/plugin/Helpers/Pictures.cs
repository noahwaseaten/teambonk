using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TeamBonk.Common;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>The mod's own two pictures, which travel inside its file.</summary>
    internal static class Pictures
    {
        private static Texture2D wordmark, icon;

        internal static Texture2D Wordmark => wordmark != null ? wordmark : wordmark = Load("wordmark.png");

        internal static Texture2D Icon => icon != null ? icon : icon = Load("icon.png");

        private static readonly Dictionary<string, Task<(int, int, byte[])>> decoded = [];

        /// <summary>Unpacks them beside the game, long before the first one is shown.</summary>
        internal static void Prepare()
        {
            if (wordmark != null && icon != null)
            {
                return;
            }

            foreach (var name in new[] { "wordmark.png", "icon.png" })
            {
                decoded.TryAdd(name, Task.Run(() =>
                {
                    using var stream = typeof(Pictures).Assembly.GetManifestResourceStream(name);
                    return Png.Read(stream);
                }));
            }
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
                decoded.Remove(name);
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
