using Assets.Scripts.Utility;
using HarmonyLib;
using TeamBonk.Helpers;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using System.Collections;
using System.Linq;
using UnityEngine;
using Utility;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(SpawnPlayerPortal))]
    internal static class SpawnPlayerPortalPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private const string Loading = "loading";
        public static Coroutine WaitForLobbyCoroutine;

        [HarmonyPrefix]
        [HarmonyPatch(nameof(SpawnPlayerPortal.StartPortal))]
        public static void StartPortal_Prefix()
        {
            if (!synchronizationService.HasNetplaySessionInitialized())
            {
                return;
            }

            // Not gated on IsLobbyReady(): stale on a client, and this is the only path raising GameEvent.Ready (else the host hangs).
            MyTime.Pause();

            if (WaitForLobbyCoroutine == null)
            {
                WaitForLobbyCoroutine = CoroutineRunner.Instance.Run(WaitForLobbyReady());
            }

        }

        private static IEnumerator WaitForLobbyReady()
        {
            Plugin.Log.LogInfo("Waiting for lobby to be ready");

            Banner.Show(Loading, new Banner.Message
            {
                Title = RunReturn.IsReturning ? "Welcome back!" : "Almost there!",
                Colour = Scripts.Modal.MenuKit.Yellow,
                Detail = RunReturn.IsReturning ? "Getting back to your team" : "Waiting for your team to load",
                Players = playerManagerService.GetAllPlayersExceptLocal().Select(p => p.ConnectionId).ToArray(),
            });

            synchronizationService.TransitionToState(GameEvent.Ready);

            while (!synchronizationService.IsLobbyReady())
            {
                yield return new WaitForSeconds(0.17f);
            }

            Plugin.Log.LogInfo("Lobby is ready, starting the game");

            synchronizationService.TransitionToState(GameEvent.Start);
            var seed = playerManagerService.GetSeed();
            MyRandom.random = new Il2CppSystem.Random(seed);

            Banner.Clear(Loading);
            WaitForLobbyCoroutine = null;

            MyTime.Unpause();
        }
    }
}
