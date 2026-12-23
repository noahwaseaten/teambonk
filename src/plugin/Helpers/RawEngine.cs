using Assets.Scripts.Actors.Enemies;
using Il2CppInterop.Runtime;
using System;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// For what runs per enemy and per frame, hundreds of times each. A property of a game object goes through a handle look-up, a
    /// field look-up and often a new wrapper: with 550 enemies that was most of what this mod cost. These take the object's address,
    /// which stays the same for as long as somebody holds its wrapper, and read or call directly. Ask <see cref="IsGone"/> first:
    /// the engine does not forgive a destroyed object here. Where something could not be found, the ordinary way is used.
    /// </summary>
    internal static unsafe class RawEngine
    {
        private static readonly delegate* unmanaged<nint, Vector3*, void> getPosition =
            (delegate* unmanaged<nint, Vector3*, void>)EngineCall("get_position_Injected", 1);

        private static readonly delegate* unmanaged<nint, Quaternion*, void> getRotation =
            (delegate* unmanaged<nint, Quaternion*, void>)EngineCall("get_rotation_Injected", 1);

        private static readonly delegate* unmanaged<nint, Vector3*, Quaternion*, void> setBoth =
            (delegate* unmanaged<nint, Vector3*, Quaternion*, void>)EngineCall("SetPositionAndRotation_Injected", 2);

        private static readonly int hpAt = OffsetOf(Il2CppClassPointerStore<Enemy>.NativeClassPtr, "<hp>k__BackingField");
        private static readonly int debuffsAt = OffsetOf(Il2CppClassPointerStore<Enemy>.NativeClassPtr, "debuffs");
        private static int countAt = -1;
        private static int freeAt;

        internal static bool IsGone(nint thing) =>
            thing == 0 || (UnityNull.EnginePointerOffset > 0 && *(nint*)(thing + UnityNull.EnginePointerOffset) == 0);

        internal static void Read(nint address, Transform transform, out Vector3 position, out Quaternion rotation)
        {
            if (getPosition == null || getRotation == null || UnityNull.EnginePointerOffset <= 0)
            {
                position = transform.position;
                rotation = transform.rotation;
                return;
            }

            fixed (Vector3* p = &position)
            fixed (Quaternion* r = &rotation)
            {
                getPosition(For(address), p);
                getRotation(For(address), r);
            }
        }

        internal static void Place(nint address, Transform transform, Vector3 position, Quaternion rotation)
        {
            if (setBoth == null || UnityNull.EnginePointerOffset <= 0)
            {
                transform.SetPositionAndRotation(position, rotation);
                return;
            }

            setBoth(For(address), &position, &rotation);
        }

        internal static float Hp(nint address, Enemy enemy) => hpAt > 0 ? *(float*)(address + hpAt) : enemy.hp;

        internal static void SetHp(nint address, Enemy enemy, float hp)
        {
            if (hpAt > 0)
            {
                *(float*)(address + hpAt) = hp;
            }
            else
            {
                enemy._hp_k__BackingField = hp;
            }
        }

        /// <summary>Most enemies are neither burning nor frozen nor anything else. False also when that is not known.</summary>
        internal static bool HasNoDebuffs(nint address)
        {
            if (debuffsAt <= 0)
            {
                return false;
            }

            var debuffs = *(nint*)(address + debuffsAt);
            if (debuffs == 0)
            {
                return true;
            }

            if (countAt < 0)
            {
                var type = IL2CPP.il2cpp_object_get_class(debuffs);
                freeAt = OffsetOf(type, "_freeCount", "freeCount");
                countAt = freeAt == 0 ? 0 : OffsetOf(type, "_count", "count");
            }

            return countAt > 0 && *(int*)(debuffs + countAt) == *(int*)(debuffs + freeAt);
        }

        private static int OffsetOf(nint type, params string[] names)
        {
            foreach (var name in names)
            {
                var field = type == IntPtr.Zero ? IntPtr.Zero : IL2CPP.il2cpp_class_get_field_from_name(type, name);
                if (field != IntPtr.Zero)
                {
                    return (int)IL2CPP.il2cpp_field_get_offset(field);
                }
            }

            Plugin.Log.LogInfo($"[perf] no field {names[0]}; reading it the slower way.");
            return 0;
        }

        /// <summary>Whether this engine takes its own pointer, which newer ones do, or the game's object.</summary>
        private static bool takesEnginePointer;

        private static nint For(nint address) => takesEnginePointer ? *(nint*)(address + UnityNull.EnginePointerOffset) : address;

        private static nint EngineCall(string name, int parameters)
        {
            var type = Il2CppClassPointerStore<Transform>.NativeClassPtr;
            takesEnginePointer = IL2CPP.il2cpp_class_get_method_from_name(type, name, parameters + 1) != IntPtr.Zero;
            var isAsExpected = takesEnginePointer || IL2CPP.il2cpp_class_get_method_from_name(type, name, parameters) != IntPtr.Zero;
            var call = isAsExpected ? IL2CPP.il2cpp_resolve_icall($"UnityEngine.Transform::{name}") : IntPtr.Zero;
            if (call == IntPtr.Zero)
            {
                Plugin.Log.LogInfo($"[perf] no direct {name}; using the slower way.");
            }

            return call;
        }
    }
}
