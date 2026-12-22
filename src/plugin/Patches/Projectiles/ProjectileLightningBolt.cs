using Assets.Scripts.Inventory__Items__Pickups.Weapons.Projectiles;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using TeamBonk.Helpers;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches.Projectiles
{
    [HarmonyPatch(typeof(ProjectileLightningBolt))]
    internal static class ProjectileLightningBoltPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();

        [HarmonyPrefix]
        [HarmonyPatch(nameof(ProjectileLightningBolt.TryInit))]
        public static bool TryInit_Prefix(ProjectileLightningBolt __instance, out bool __state)
        {
            __state = false;

            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            var isHost = synchronizationService.IsServerMode() ?? false;
            if (!isHost)
            {
                return true;
            }

            var netPlayer = Plugin.Services.GetService<IPlayerManagerService>().GetNetPlayerByWeapon(__instance.weaponBase);
            if (netPlayer == null)
            {
                return true;
            }

            playerManagerService.AddGetNetplayerPositionRequest(netPlayer.ConnectionId);

            TeammateLook.DrawingFor = netPlayer.ConnectionId;
            __state = true;

            return true;
        }

        [HarmonyFinalizer]
        [HarmonyPatch(nameof(ProjectileLightningBolt.TryInit))]
        public static void TryInit_Finalizer(bool __state)
        {
            if (!__state)
            {
                return;
            }

            TeammateLook.DrawingFor = null;
            playerManagerService.UnqueueNetplayerPositionRequest();
        }
    }

    /// <summary>The line of a lightning strike does not come from the pool that the other effects use.</summary>
    [HarmonyPatch(typeof(ChainLightning), nameof(ChainLightning.Set))]
    internal static class ChainLightningPatches
    {
        private static void Postfix(ChainLightning __instance)
        {
            if (TeammateLook.DrawingFor is uint owner)
            {
                TeammateLook.Apply(__instance.gameObject, owner);
            }
            else
            {
                TeammateLook.Clear(__instance.gameObject);
            }
        }
    }
}
