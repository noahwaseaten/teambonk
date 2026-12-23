#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using HarmonyLib;
using Il2CppInterop.Common;
using Il2CppInterop.Runtime;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// TB_SHAREDCODE=1: names every hooked method whose machine code the game's compiler shares with others that happen to do the same.
    /// A hook on such a method also runs for the others, with an object of a class it does not expect.
    /// </summary>
    internal static unsafe class SharedCodeCheck
    {
        internal static void Run()
        {
            if (Environment.GetEnvironmentVariable("TB_SHAREDCODE") != "1")
            {
                return;
            }

            var names = new Dictionary<nint, List<string>>();
            uint assemblies = 0;
            var all = IL2CPP.il2cpp_domain_get_assemblies(IL2CPP.il2cpp_domain_get(), ref assemblies);
            for (var a = 0; a < assemblies; a++)
            {
                var image = IL2CPP.il2cpp_assembly_get_image(all[a]);
                var count = IL2CPP.il2cpp_image_get_class_count(image);
                for (uint c = 0; c < count; c++)
                {
                    var type = IL2CPP.il2cpp_image_get_class(image, c);
                    var typeName = Marshal.PtrToStringAnsi(IL2CPP.il2cpp_class_get_name(type));
                    nint next = 0;
                    nint method;
                    while ((method = IL2CPP.il2cpp_class_get_methods(type, ref next)) != 0)
                    {
                        var code = *(nint*)method; // the first field of every version of the struct
                        if (code != 0)
                        {
                            (names.TryGetValue(code, out var list) ? list : names[code] = []).Add($"{typeName}.{Marshal.PtrToStringAnsi(IL2CPP.il2cpp_method_get_name(method))}");
                        }
                    }
                }
            }

            var hooked = 0;
            foreach (var method in Harmony.GetAllPatchedMethods().ToList())
            {
                var field = Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(method);
                if (field?.GetValue(null) is not nint info || info == 0)
                {
                    continue;
                }

                hooked++;
                if (names.TryGetValue(*(nint*)info, out var list) && list.Count > 1)
                {
                    Plugin.Log.LogWarning($"[shared-code] {method.DeclaringType?.Name}.{method.Name} is the same code as {list.Count - 1} more: {string.Join(", ", list.Take(60))}");
                }
            }

            Plugin.Log.LogInfo($"[shared-code] looked at {hooked} hooks.");
        }
    }
}
#endif
