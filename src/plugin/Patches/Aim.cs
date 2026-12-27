using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Inventory__Items__Pickups.Weapons;
using HarmonyLib;
using TeamBonk.Helpers;
using UnityEngine;

namespace TeamBonk.Patches
{
    /// <summary>See <see cref="AimLock"/>.</summary>
    [HarmonyPatch(typeof(EnemyTargeting), nameof(EnemyTargeting.GetEnemy))]
    internal static class AimedEnemyPatches
    {
        [HarmonyPostfix]
        public static void GetEnemy_Postfix(Vector3 position, float range, GameObject exceptObject, ref Enemy __result)
        {
            var aimed = AimLock.For(position, range, exceptObject);
            __result = aimed != null ? aimed : __result;
        }
    }

    /// <summary>A Shotgun or a Sniper Rifle asks this player's crosshair, also when the host fires a teammate's.</summary>
    [HarmonyPatch(typeof(PlayerInput), nameof(PlayerInput.IsAiming))]
    internal static class TeammateAimPatches
    {
        [HarmonyPostfix]
        public static void IsAiming_Postfix(ref bool __result) => __result = __result && AimLock.ShooterElsewhere() == null;
    }
}
