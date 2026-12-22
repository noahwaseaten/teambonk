using Actors.Enemies;
using HarmonyLib;
using Microsoft.Extensions.DependencyInjection;
using MonoMod.Utils;
using TeamBonk.Helpers;
using System.Collections.Generic;
using UnityEngine;

namespace TeamBonk.Patches.Enemies
{
    [HarmonyPatch(typeof(EnemyMovementRb))]
    internal class EnemyMovementRbPatch
    {
        private static readonly Services.ISynchronizationService synchronizationService = Plugin.Services.GetService<Services.ISynchronizationService>();
        private static readonly Services.IPlayerManagerService playerManagerService = Plugin.Services.GetService<Services.IPlayerManagerService>();

        private const long PositionMs = 10;

        private static readonly Dictionary<uint, (long At, bool Found, Vector3 Position)> playerPositions = [];

        /// <summary>Hundreds of enemies ask for the same few players in every physics step, so the answer is kept for half a step.</summary>
        private static bool TryGetPlayerPosition(uint id, out Vector3 position)
        {
            var now = System.Environment.TickCount64;
            if (!playerPositions.TryGetValue(id, out var known) || now - known.At >= PositionMs)
            {
                var transform = playerManagerService.GetLocalPlayer().ConnectionId == id
                    ? GameManager.Instance.player.transform
                    : playerManagerService.GetNetPlayerByNetplayId(id)?.Model?.transform; // null: they may have disconnected
                known = (now, transform != null, transform != null ? transform.position : default);
                playerPositions[id] = known;
            }

            position = known.Position;
            return known.Found;
        }

        private const long TargetMs = 250;

        private static readonly Dictionary<System.IntPtr, (long At, uint? Target)> targets = [];

        /// <summary>
        /// Resolves the enemy's target to the right player, local or remote. Called by <see cref="NativeGate"/> for every enemy
        /// in every physics step, so whom it is after gets looked up only now and then.
        /// </summary>
        internal static bool TryGetTargetPosition(System.IntPtr movement, out Vector3 position)
        {
            var now = System.Environment.TickCount64;
            if (!targets.TryGetValue(movement, out var known) || now - known.At >= TargetMs)
            {
                var enemy = NativeGate.Wrapper<EnemyMovementRb>.Of(movement).enemy;
                targets[movement] = known = (now, DynamicData.For(enemy).Get<uint?>("targetId"));
            }

            position = default;
            return known.Target.HasValue && TryGetPlayerPosition(known.Target.Value, out position);
        }

        /// <summary>Used only when the gate could not be installed.</summary>
        public static bool GetTargetPosition_Prefix(ref Vector3 __result, EnemyMovementRb __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted() || !TryGetTargetPosition(__instance.NativePointer(), out var position))
            {
                return true;
            }

            __result = position;
            return false;
        }

        internal static void Forget()
        {
            targets.Clear();
            playerPositions.Clear();
        }


        /// <summary>Enemy movement is host-only.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(EnemyMovementRb.DashStart))]
        public static bool DashStart_Prefix(EnemyMovementRb __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            var isServer = synchronizationService.IsServerMode() ?? false;
            if (!isServer)
            {
                return false;
            }

            return true;
        }

        /// <summary>Enemy movement is host-only.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(EnemyMovementRb.StartMovement))]
        public static bool StartMovement_Prefix(EnemyMovementRb __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            var isServer = synchronizationService.IsServerMode() ?? false;
            if (!isServer)
            {
                return false;
            }

            return true;
        }
    }
}
