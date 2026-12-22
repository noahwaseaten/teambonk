using HarmonyLib;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(FullMap))]
    internal static class FullMapPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetRequiredService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetRequiredService<IPlayerManagerService>();

        private const float OwnArrowSize = 1.8f;

        private static int begunOn;

        private static UnityEngine.Transform ownArrow;
        private static UnityEngine.Vector3 ownArrowScale;

        /// <summary>Among the teammates' arrows, which are copies of it, the own one is the big one. Only here: the small map is centred on it.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(FullMap.Update))]
        public static void Update_Postfix(FullMap __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (ownArrow == null)
            {
                var player = GameManager.Instance == null ? null : GameManager.Instance.player;
                var camera = player == null || player.minimapCamera == null ? null : player.minimapCamera.GetComponent<Assets.Scripts.Camera.MinimapCamera>();
                if (camera == null || camera.playerIcon == null || __instance.IsMapOpen())
                {
                    return;
                }

                ownArrow = camera.playerIcon;
                ownArrowScale = ownArrow.localScale;
            }

            ownArrow.localScale = __instance.IsMapOpen() ? ownArrowScale * OwnArrowSize : ownArrowScale;
        }

        /// <summary>Reveal fog around all NetPlayers too.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(FullMap.FixedUpdate))]
        public static void FixedUpdate_Postfix(FullMap __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            // Only until the stage has begun, before which nobody stands where they will. Later it is also locked for whoever is down or has a
            // window open, and what the team explored in the meantime stayed dark for them.
            if (begunOn != __instance.GetInstanceID())
            {
                if (!GameManager.Instance.player.playerInput.CanInput())
                {
                    return;
                }

                begunOn = __instance.GetInstanceID();
            }

            var netPlayers = playerManagerService.GetAllSpawnedNetPlayers();

            foreach (var netPlayer in netPlayers)
            {
                if (netPlayer?.Model != null && netPlayer.Model.activeSelf)
                {
                    // Push and pop in one method, so try/finally (P1-11).
                    playerManagerService.AddGetNetplayerPositionRequest(netPlayer.ConnectionId);
                    try
                    {
                        __instance.QueueRevealFog(netPlayer.Model.transform.position);
                        __instance.RevealFog();
                    }
                    finally
                    {
                        playerManagerService.UnqueueNetplayerPositionRequest();
                    }
                }
            }
        }
    }

}
