#if DEBUG
using System.Collections;
using System.IO;
using TeamBonk.Helpers;
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>Pictures that a test copy takes of itself: on a hidden desktop nobody else can.</summary>
    internal static class OwnShot
    {
        internal static void Take(string name)
        {
            if (System.Environment.GetEnvironmentVariable("TB_OWNSHOTS") == "1")
            {
                CoroutineRunner.Instance.Run(TakeOwn(Path.Combine(System.Environment.GetEnvironmentVariable("TB_PICTURES"), $"{name}.want")));
            }
        }

        internal static IEnumerator TakeOwn(string want)
        {
            yield return new WaitForEndOfFrame();
            try
            {
                // Raw, for the script to convert: what takes a string or writes a file throws in this build of the game.
                var picture = ScreenCapture.CaptureScreenshotAsTexture();
                var read = typeof(Texture2D).GetMethod("GetPixels32", System.Type.EmptyTypes); // returns another type here than in the library we compile with
                Color32[] pixels = (Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Color32>)read.Invoke(picture, null);
                File.WriteAllBytes(Path.ChangeExtension(want, $".{picture.width}x{picture.height}.RGBA32.raw"), System.Runtime.InteropServices.MemoryMarshal.AsBytes<Color32>(pixels).ToArray());
                UnityEngine.Object.Destroy(picture);
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogError($"[gallery] no picture: {ex}");
            }

            File.Delete(want);
        }
    }
}
#endif
