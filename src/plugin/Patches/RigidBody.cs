using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using UnityEngine;

namespace TeamBonk.Patches
{
    /// <summary>Called by <see cref="NativeGate"/>, only while it is open.</summary>
    internal class RigidBodyPatches
    {
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        /// <summary>Redirects get_position (used by enemy spawn positioning) so enemies can spawn near a remote player.</summary>
        public static void Get_position_PostFix(ref Vector3 __result)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            var netplayerIdNullable = playerManagerService.PeakNetplayerPosition();
            if (netplayerIdNullable.HasValue)
            {
                var netPlayer = playerManagerService.GetNetPlayerByNetplayId(netplayerIdNullable.Value);
                if (netPlayer != null && netPlayer.Model != null)
                {
                    __result = netPlayer.Model.transform.position;
                }

                return;
            }
        }
    }
}
