using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Game.Combat.ConstantAttacks;
using HarmonyLib;
using Microsoft.Extensions.DependencyInjection;
using MonoMod.Utils;
using System.Collections.Generic;
using TeamBonk.Common.Messages;
using TeamBonk.Common.Net;
using TeamBonk.Services;

namespace TeamBonk.Patches.ConstantAttacks
{
    /// <summary>
    /// The laser and Dragon's Breath look for a target every few frames and fire when they find one. The owner's game decides;
    /// every other copy fires when, and at what, the owner's does.
    /// </summary>
    internal static class AimSync
    {
        private class Aim
        {
            public bool Firing;
            public bool StartPending;
            public uint EnemyId;
        }

        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly IEnemyManagerService enemyManagerService = Plugin.Services.GetService<IEnemyManagerService>();
        private static readonly INetTransport transport = Plugin.Services.GetService<INetTransport>();

        private static readonly Dictionary<EWeapon, Aim> mine = [];
        private static readonly Dictionary<(uint owner, EWeapon weapon), Aim> theirs = [];

        internal static void Reset()
        {
            mine.Clear();
            theirs.Clear();
        }

        internal static void OnReceived(AttackAimed message)
        {
            var key = (message.OwnerId, (EWeapon)message.Weapon);
            if (!theirs.TryGetValue(key, out var aim))
            {
                theirs[key] = aim = new Aim();
            }

            if (aim.StartPending && !message.Firing)
            {
                Trace("MISSED a burst of", key.Item2, false, aim.EnemyId);
            }

            aim.StartPending = message.Firing && (aim.StartPending || !aim.Firing);
            aim.Firing = message.Firing;
            aim.EnemyId = message.EnemyId;
        }

        /// <summary>The owner's orders for a teammate's copy; null when the attack is our own or this is not a co-op run.</summary>
        private static Aim OrdersFor(ConstantAttack attack, EWeapon weapon)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return null;
            }

            var owner = DynamicData.For(attack).Get<uint?>("ownerId");
            if (!owner.HasValue || playerManagerService.IsLocalConnectionId(owner.Value))
            {
                return null;
            }

            if (!theirs.TryGetValue((owner.Value, weapon), out var aim))
            {
                theirs[(owner.Value, weapon)] = aim = new Aim();
            }

            return aim;
        }

        private static void Report(ConstantAttack attack, EWeapon weapon, bool firing, Enemy target)
        {
            if (!synchronizationService.HasNetplaySessionStarted()
                || DynamicData.For(attack).Get<uint?>("ownerId").HasValue)
            {
                return;
            }

            if (!mine.TryGetValue(weapon, out var last))
            {
                mine[weapon] = last = new Aim();
            }

            // 0: the target just died. Keep the last one until the game picks another.
            var enemyId = firing && target != null ? enemyManagerService.GetEnemyByReference(target).Key : 0;
            if (enemyId == 0)
            {
                enemyId = last.EnemyId;
            }

            if (firing == last.Firing && enemyId == last.EnemyId)
            {
                return;
            }

            Trace(firing && !last.Firing ? "started" : "sent", weapon, firing, enemyId);
            last.Firing = firing;
            last.EnemyId = enemyId;

            var message = new AttackAimed
            {
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId,
                Weapon = (int)weapon,
                Firing = firing,
                EnemyId = enemyId
            };

            if (synchronizationService.IsServerMode() ?? false)
            {
                transport.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                transport.SendToHost(message, NetDelivery.ReliableOrdered);
            }
        }

        [System.Diagnostics.Conditional("DEBUG")]
        private static void Trace(string what, EWeapon weapon, bool firing, uint enemyId)
            => Plugin.Log.LogInfo($"[aim] {weapon} {what}: {(firing ? $"firing at {enemyId}" : "stopped")}.");

        [HarmonyPatch(typeof(LaserBeamAttack))]
        private static class Laser
        {
            [HarmonyPrefix, HarmonyPatch(nameof(LaserBeamAttack.Update))]
            private static void Update_Prefix(LaserBeamAttack __instance)
            {
                var orders = OrdersFor(__instance, EWeapon.SpaceNoodle);
                if (orders == null)
                {
                    return;
                }

                if (orders.StartPending)
                {
                    __instance.laserReadyTime = 0f;
                }

                if (!__instance.isShooting)
                {
                    return;
                }

                if (!orders.Firing)
                {
                    __instance.StopLaser();
                }
                else if (enemyManagerService.GetEnemyById(orders.EnemyId) is { } enemy && enemy != null)
                {
                    __instance.target = enemy;
                }
            }

            [HarmonyPostfix, HarmonyPatch(nameof(LaserBeamAttack.Update))]
            private static void Update_Postfix(LaserBeamAttack __instance)
                => Report(__instance, EWeapon.SpaceNoodle, __instance.isShooting, __instance.target);

            [HarmonyPrefix, HarmonyPatch(nameof(LaserBeamAttack.StartLaser))]
            private static bool StartLaser_Prefix(LaserBeamAttack __instance)
                => OrdersFor(__instance, EWeapon.SpaceNoodle) is not { StartPending: false };

            [HarmonyPostfix, HarmonyPatch(nameof(LaserBeamAttack.StartLaser))]
            private static void StartLaser_Postfix(LaserBeamAttack __instance)
            {
                if (__instance.isShooting && OrdersFor(__instance, EWeapon.SpaceNoodle) is { StartPending: true } orders)
                {
                    orders.StartPending = false;
                    Trace("followed", EWeapon.SpaceNoodle, true, orders.EnemyId);
                }
            }
        }

        [HarmonyPatch(typeof(ProjectileDragonsBreath))]
        private static class Breath
        {
            /// <summary>Without a target it does not fire.</summary>
            [HarmonyPrefix, HarmonyPatch(nameof(ProjectileDragonsBreath.FindClosestTarget))]
            private static bool FindClosestTarget_Prefix(ProjectileDragonsBreath __instance)
            {
                var orders = OrdersFor(__instance, EWeapon.DragonsBreath);
                if (orders == null)
                {
                    return true;
                }

                __instance.enemyTarget = orders.Firing ? enemyManagerService.GetEnemyById(orders.EnemyId) : null;
                return false;
            }

            [HarmonyPostfix, HarmonyPatch(nameof(ProjectileDragonsBreath.Update))]
            private static void Update_Postfix(ProjectileDragonsBreath __instance)
            {
                var orders = OrdersFor(__instance, EWeapon.DragonsBreath);
                if (orders == null)
                {
                    Report(__instance, EWeapon.DragonsBreath, __instance.isActive, __instance.enemyTarget);
                }
                else if (orders.StartPending && __instance.isActive)
                {
                    orders.StartPending = false;
                    Trace("followed", EWeapon.DragonsBreath, true, orders.EnemyId);
                }
            }
        }
    }
}
