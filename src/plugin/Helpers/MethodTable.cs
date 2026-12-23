#if DEBUG
using Il2CppInterop.Runtime;
using System;
using System.IO;
using System.Runtime.InteropServices;

namespace TeamBonk.Helpers
{
    /// <summary>TB_METHODS=file: where each method of the game lies, so that <c>artifacts/sample.py</c> can name what it finds.</summary>
    internal static unsafe class MethodTable
    {
        private static readonly bool isOn = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TB_METHODS"));
        private static long last;

        /// <summary>From when to when a slow frame lasted, on the clock that the sampler uses as well.</summary>
        internal static void NoteSlowFrame()
        {
            var now = System.Diagnostics.Stopwatch.GetTimestamp();
            if (isOn && last != 0 && now - last > System.Diagnostics.Stopwatch.Frequency / 40)
            {
                Plugin.Log.LogInfo($"[slow] {last} {now} {(now - last) * 1000 / System.Diagnostics.Stopwatch.Frequency} ms, paused {Assets.Scripts.Utility.MyTime.paused}");
            }

            last = now;
        }

        internal static void Write()
        {
            var file = Environment.GetEnvironmentVariable("TB_METHODS");
            if (string.IsNullOrEmpty(file) || File.Exists(file))
            {
                return;
            }

            var start = IntPtr.Zero;
            foreach (System.Diagnostics.ProcessModule module in System.Diagnostics.Process.GetCurrentProcess().Modules)
            {
                if (module.ModuleName == "GameAssembly.dll")
                {
                    start = module.BaseAddress;
                }
            }

            using var to = new StreamWriter(file);
            uint count = 0;
            var assemblies = IL2CPP.il2cpp_domain_get_assemblies(IL2CPP.il2cpp_domain_get(), ref count);
            for (var a = 0; a < count; a++)
            {
                var image = IL2CPP.il2cpp_assembly_get_image(assemblies[a]);
                for (uint c = 0; c < IL2CPP.il2cpp_image_get_class_count(image); c++)
                {
                    var type = IL2CPP.il2cpp_image_get_class(image, c);
                    var walk = IntPtr.Zero;
                    IntPtr method;
                    while ((method = IL2CPP.il2cpp_class_get_methods(type, ref walk)) != IntPtr.Zero)
                    {
                        var code = Marshal.ReadIntPtr(method);
                        if (code != IntPtr.Zero)
                        {
                            to.WriteLine($"{(long)code - (long)start:x}\t{Marshal.PtrToStringUTF8(IL2CPP.il2cpp_class_get_name(type))}.{Marshal.PtrToStringUTF8(IL2CPP.il2cpp_method_get_name(method))}");
                        }
                    }
                }
            }

            to.Flush();
            Plugin.Log.LogInfo("[methods] written.");
        }
    }
}
#endif
