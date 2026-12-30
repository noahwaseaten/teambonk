using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Injection;
using System;
using System.Runtime.InteropServices;

namespace TeamBonk.Helpers
{
    internal static class Injected
    {
        /// <summary>The engine's own function that readies a class before it answers.</summary>
        [DllImport("GameAssembly")]
        private static extern int mono_class_instance_size(IntPtr klass);

        /// <summary>
        /// Every class of ours goes through here. BepInEx 6.0.0-be.794 finds the wrong function for Class::Init in this game (the one
        /// that only sets up fields), so a game class that was not used yet, like its buttons, has no method table to build on.
        /// </summary>
        internal static void Register<T>() where T : class
        {
            try
            {
                _ = mono_class_instance_size(Il2CppClassPointerStore.GetNativeClassPointer(typeof(T).BaseType));
            }
            catch (EntryPointNotFoundException)
            {
                // Then it is up to BepInEx alone.
            }

            ClassInjector.RegisterTypeInIl2Cpp<T>();
        }
    }
}
