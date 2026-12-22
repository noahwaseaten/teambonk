using BepInEx.Unity.IL2CPP.Hook;
using HarmonyLib;
using Il2CppInterop.Common;
using Il2CppInterop.Runtime.Runtime;
using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.InteropServices;
using Actors.Enemies;
using Assets.Scripts.Actors.Enemies;
using TeamBonk.Helpers;
using TeamBonk.Patches.Enemies;
using TeamBonk.Patches.Unity;
using UnityEngine;

namespace TeamBonk.Patches
{
    /// <summary>
    /// Hooks for the methods that the game calls most, up to tens of thousands of times per second. A Harmony hook enters
    /// .NET on every call: for Unity's getters alone that was a quarter of the host's frame with 400 enemies. Here a few
    /// machine instructions decide first. The getters enter .NET only while a teammate's action is being replayed
    /// (<see cref="Redirecting"/>) or when the object is destroyed; the enemies' own movement is skipped on guests
    /// (<see cref="IsGuest"/>). Everything else goes straight to the game.
    /// </summary>
    internal static unsafe class NativeGate
    {
        /// <summary>Also fits the void methods: what they leave behind as a result is ignored.</summary>
        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate nint PlainMethod(nint self, nint method);

        /// <summary>Windows x64: a struct comes back through memory that the caller passes as the first argument.</summary>
        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate nint StructGetter(nint result, nint self, nint method);

        private const uint COMMIT_AND_RESERVE = 0x3000;
        private const uint EXECUTE_READ_WRITE = 0x40;
        private const int STUB_BYTES = 64;

        [DllImport("kernel32", SetLastError = true)]
        private static extern nint VirtualAlloc(nint address, nuint size, uint type, uint protect);

        // Everything native code points at stays referenced here for good.
        private static readonly List<object> keepAlive = [];
        private static readonly byte* flags = (byte*)NativeMemory.AllocZeroed(3);

        private static nint page;
        private static int stubs;
        private static bool reported;

        private static delegate* unmanaged<nint, nint, nint> transformOf;
        private static delegate* unmanaged<nint, nint, nint> enemyFixedUpdate;
        private static delegate* unmanaged<nint, nint, nint> enemyUpdate;
        private static delegate* unmanaged<nint, nint, nint, nint> targetPositionOf;
        private static delegate* unmanaged<nint, nint, nint, nint> positionOf;
        private static delegate* unmanaged<nint, nint, nint, nint> rotationOf;
        private static delegate* unmanaged<nint, nint, nint, nint> bodyPositionOf;

        /// <summary>True while a getter may have to answer for a teammate.</summary>
        internal static bool Redirecting { set => flags[0] = value ? (byte)1 : (byte)0; }

        /// <summary>True while the host moves the enemies of this game.</summary>
        internal static bool IsGuest { set => flags[1] = value ? (byte)1 : (byte)0; }

        /// <summary>True while a co-op run is on: enemies then have a target of their own.</summary>
        internal static bool InSession { set => flags[2] = value ? (byte)1 : (byte)0; }

        internal static void Install(Harmony harmony)
        {
            Getter<PlainMethod>(harmony, typeof(Component), "get_transform", typeof(UnityComponentPatches), nameof(UnityComponentPatches.get_transform_Prefix),
                original => { transformOf = (delegate* unmanaged<nint, nint, nint>)original; return GetTransform; });
            Getter<StructGetter>(harmony, typeof(Transform), "get_position", typeof(TransformPatches), nameof(TransformPatches.get_position_Prefix),
                original => { positionOf = (delegate* unmanaged<nint, nint, nint, nint>)original; return GetPosition; });
            Getter<StructGetter>(harmony, typeof(Transform), "get_rotation", typeof(TransformPatches), nameof(TransformPatches.get_rotation_Prefix),
                original => { rotationOf = (delegate* unmanaged<nint, nint, nint, nint>)original; return GetRotation; });
            Getter<StructGetter>(harmony, typeof(Rigidbody), "get_position", typeof(RigidBodyPatches), nameof(RigidBodyPatches.Get_position_PostFix),
                original => { bodyPositionOf = (delegate* unmanaged<nint, nint, nint, nint>)original; return GetBodyPosition; });

            NotOnGuests(harmony, typeof(EnemyMovementRb), nameof(EnemyMovementRb.MyFixedUpdate));
            NotOnGuests(harmony, typeof(Enemy), nameof(Enemy.TryTeleport));

            Install<StructGetter>(typeof(EnemyMovementRb), nameof(EnemyMovementRb.GetTargetPosition),
                original =>
                {
                    targetPositionOf = (delegate* unmanaged<nint, nint, nint, nint>)original;
                    StructGetter managed = GetTargetPosition;
                    keepAlive.Add(managed);
                    return Gate((nint)(flags + 2), original, Marshal.GetFunctionPointerForDelegate(managed));
                },
                target => harmony.Patch(target, new HarmonyMethod(typeof(EnemyMovementRbPatch), nameof(EnemyMovementRbPatch.GetTargetPosition_Prefix))));

            enemyFixedUpdate = ForGuests(harmony, nameof(Enemy.MyFixedUpdate), EnemyFixedUpdate);
            enemyUpdate = ForGuests(harmony, nameof(Enemy.MyUpdate), EnemyUpdate);
            Plugin.Log.LogInfo($"[perf] native gates: {stubs} of 9 in place");
        }

        private static void Getter<T>(Harmony harmony, Type type, string name, Type patch, string patchMethod, Func<nint, T> connect) where T : Delegate
        {
            var isStruct = typeof(T) == typeof(StructGetter);
            Install<T>(type, name,
                original =>
                {
                    var managed = connect(original);
                    keepAlive.Add(managed);
                    return Gate((nint)flags, original, Marshal.GetFunctionPointerForDelegate(managed), isStruct ? RDX : RCX, (byte)UnityNull.EnginePointerOffset);
                },
                target =>
                {
                    var hook = new HarmonyMethod(patch, patchMethod);
                    var isPrefix = patchMethod.EndsWith("_Prefix");
                    harmony.Patch(target, isPrefix ? hook : null, isPrefix ? null : hook);
                });
        }

        private static void NotOnGuests(Harmony harmony, Type type, string name) =>
            Install<PlainMethod>(type, name,
                original => Gate((nint)(flags + 1), original, 0),
                target => harmony.Patch(target, new HarmonyMethod(typeof(NativeGate), nameof(IsNotGuest))));

        private static delegate* unmanaged<nint, nint, nint> ForGuests(Harmony harmony, string name, PlainMethod managed)
        {
            nint originalMethod = 0;
            keepAlive.Add(managed);
            Install<PlainMethod>(typeof(Enemy), name,
                original => Gate((nint)(flags + 1), originalMethod = original, Marshal.GetFunctionPointerForDelegate(managed)),
                target => harmony.Patch(target, new HarmonyMethod(typeof(NativeGate), nameof(ShouldUpdate))));
            return (delegate* unmanaged<nint, nint, nint>)originalMethod;
        }

        private static bool IsNotGuest() => flags[1] == 0;

        private static bool ShouldUpdate(Enemy __instance) => flags[1] == 0 || EnemyPatch.EnemiesDistanceThrottler.ShouldUpdate(__instance);

        private static void Install<T>(Type type, string name, Func<nint, byte[]> build, Action<MethodInfo> useHarmony) where T : Delegate
        {
            var target = type.GetMethod(name, BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes)!;
            try
            {
                var info = (nint)Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(target).GetValue(null)!;
                var from = UnityVersionHandler.Wrap((Il2CppMethodInfo*)info).MethodPointer;
                if (UnityNull.EnginePointerOffset is <= 0 or > 127 || !Environment.Is64BitProcess)
                {
                    throw new NotSupportedException("unexpected object layout");
                }

                if (page == 0 && (page = VirtualAlloc(0, 4096, COMMIT_AND_RESERVE, EXECUTE_READ_WRITE)) == 0)
                {
                    throw new OutOfMemoryException($"VirtualAlloc: {Marshal.GetLastWin32Error()}");
                }

                var stub = page + stubs * STUB_BYTES;
                // The gate is native code already; as a delegate it only satisfies the detour library, which asks for its address.
                var gate = Marshal.GetDelegateForFunctionPointer<T>(stub);
                var detour = INativeDetour.Create(from, gate);
                if (detour.DetourMethodPtr != stub)
                {
                    throw new NotSupportedException("the detour library wrapped the gate");
                }

                detour.GenerateTrampoline(target);
                keepAlive.Add(gate);
                keepAlive.Add(detour);
                var code = build(detour.TrampolinePtr);
                Marshal.Copy(code, 0, stub, code.Length);
                detour.Apply();
                stubs++;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[perf] {type.Name}.{name}: no gate ({ex.GetType().Name}: {ex.Message}); using the slower hook.");
                useHarmony(target);
            }
        }

        private const byte RCX = 1;
        private const byte RDX = 2;

        /// <summary>
        /// With the flag set, or when the object in <paramref name="self"/> is null or destroyed: jump to <paramref name="managed"/>,
        /// or return at once when there is none. Otherwise: jump to <paramref name="original"/>.
        /// </summary>
        private static byte[] Gate(nint flag, nint original, nint managed, byte self = 0, byte enginePointerOffset = 0)
        {
            var code = new List<byte>();
            var toManaged = new List<int>();
            void Jump(byte condition) { code.Add(condition); toManaged.Add(code.Count); code.Add(0); }
            void LoadRax(nint value) { code.AddRange(new byte[] { 0x48, 0xB8 }); code.AddRange(BitConverter.GetBytes((long)value)); }

            if (self != 0)
            {
                code.AddRange(new byte[] { 0x48, 0x85, (byte)(0xC0 | self << 3 | self) });               // test self, self
                Jump(0x74);                                                                              // je managed
                code.AddRange(new byte[] { 0x48, 0x83, (byte)(0x78 | self), enginePointerOffset, 0 });   // cmp qword [self + offset], 0
                Jump(0x74);                                                                              // je managed
            }

            LoadRax(flag);
            code.AddRange(new byte[] { 0x80, 0x38, 0x00 });                                              // cmp byte [rax], 0
            Jump(0x75);                                                                                  // jne managed
            LoadRax(original);
            code.AddRange(new byte[] { 0xFF, 0xE0 });                                                    // jmp rax
            foreach (var at in toManaged)
            {
                code[at] = (byte)(code.Count - at - 1);
            }

            if (managed == 0)
            {
                code.AddRange(new byte[] { 0x31, 0xC0, 0xC3 });                                          // xor eax, eax; ret
                return code.ToArray();
            }

            LoadRax(managed);
            code.AddRange(new byte[] { 0xFF, 0xE0 });                                                    // jmp rax
            return code.ToArray();
        }

        private static nint GetTargetPosition(nint result, nint self, nint method)
        {
            try
            {
                if (EnemyMovementRbPatch.TryGetTargetPosition(self, out var position))
                {
                    *(Vector3*)result = position;
                    return result;
                }
            }
            catch (Exception ex)
            {
                Report(ex);
            }

            return targetPositionOf(result, self, method);
        }

        private static nint EnemyFixedUpdate(nint self, nint method) => RunIfDue(enemyFixedUpdate, self, method);

        private static nint EnemyUpdate(nint self, nint method) => RunIfDue(enemyUpdate, self, method);

        private static nint RunIfDue(delegate* unmanaged<nint, nint, nint> original, nint self, nint method)
        {
            var due = true;
            try
            {
                due = EnemyPatch.EnemiesDistanceThrottler.ShouldUpdate(self);
            }
            catch (Exception ex)
            {
                Report(ex);
            }

            return due ? original(self, method) : 0;
        }

        private static nint GetTransform(nint self, nint method)
        {
            try
            {
                Transform result = null;
                if (!UnityComponentPatches.get_transform_Prefix(Wrapper<Component>.Of(self), ref result))
                {
                    return result is null ? 0 : result.NativePointer();
                }
            }
            catch (Exception ex)
            {
                Report(ex);
            }

            return transformOf(self, method);
        }

        private static nint GetPosition(nint result, nint self, nint method)
        {
            try
            {
                if (!TransformPatches.get_position_Prefix(Wrapper<Transform>.Of(self), ref *(Vector3*)result))
                {
                    return result;
                }
            }
            catch (Exception ex)
            {
                Report(ex);
            }

            return positionOf(result, self, method);
        }

        private static nint GetRotation(nint result, nint self, nint method)
        {
            try
            {
                if (!TransformPatches.get_rotation_Prefix(Wrapper<Transform>.Of(self), ref *(Quaternion*)result))
                {
                    return result;
                }
            }
            catch (Exception ex)
            {
                Report(ex);
            }

            return rotationOf(result, self, method);
        }

        private static nint GetBodyPosition(nint result, nint self, nint method)
        {
            bodyPositionOf(result, self, method);
            try
            {
                RigidBodyPatches.Get_position_PostFix(ref *(Vector3*)result);
            }
            catch (Exception ex)
            {
                Report(ex);
            }

            return result;
        }

        /// <summary>An exception must not travel into the game's native code.</summary>
        private static void Report(Exception ex)
        {
            if (!reported)
            {
                reported = true;
                Plugin.Log.LogError($"Native hook failed (reported once): {ex}");
            }
        }

        internal static class Wrapper<T> where T : UnityEngine.Object
        {
            private static readonly Func<nint, T> create = Compile();

            internal static T Of(nint pointer) => pointer == 0 ? null : create(pointer);

            private static Func<nint, T> Compile()
            {
                var pointer = Expression.Parameter(typeof(nint));
                return Expression.Lambda<Func<nint, T>>(Expression.New(typeof(T).GetConstructor(new[] { typeof(nint) })!, pointer), pointer).Compile();
            }
        }
    }
}
