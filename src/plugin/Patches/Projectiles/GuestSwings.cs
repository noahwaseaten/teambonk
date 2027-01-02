using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts.Inventory__Items__Pickups.Weapons.Projectiles;
using HarmonyLib;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Services;

namespace TeamBonk.Patches.Projectiles
{
    /// <summary>
    /// A swing looks for everybody in its reach. The host does that for the whole team, and a guest's own result was thrown away one enemy at
    /// a time: in a final swarm that was 7,000 hits a second, and the game stuttered. Dexecutioner has the same in its own file.
    /// </summary>
    [HarmonyPatch]
    internal static class GuestSwings
    {
        private static readonly ISynchronizationService session = Plugin.Services.GetRequiredService<ISynchronizationService>();

        public static IEnumerable<MethodBase> TargetMethods() =>
        [
            AccessTools.Method(typeof(ProjectileKatana), nameof(ProjectileKatana.CheckZone)),
            AccessTools.Method(typeof(ProjectileMelee), nameof(ProjectileMelee.CheckZone)),
            AccessTools.Method(typeof(ProjectileScythe), nameof(ProjectileScythe.CheckZone)),
            AccessTools.Method(typeof(ProjectileHeroSword), nameof(ProjectileHeroSword.CheckZone)),
            AccessTools.Method(typeof(ProjectileCringeSword), nameof(ProjectileCringeSword.CheckZone)),
        ];

        public static bool Prefix() => !session.HasNetplaySessionStarted() || session.IsServerMode() == true;
    }
}
