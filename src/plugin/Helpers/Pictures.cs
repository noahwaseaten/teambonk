using System;
using System.IO;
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

        private static unsafe Texture2D Load(string name)
        {
            try
            {
                using var stream = typeof(Pictures).Assembly.GetManifestResourceStream(name);
                var (width, height, pixels) = Png.Read(stream);
                var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
                fixed (byte* data = pixels)
                {
                    texture.LoadRawTextureData((IntPtr)data, pixels.Length); // the one with an array looks different in the running game
                }

                texture.Apply();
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
