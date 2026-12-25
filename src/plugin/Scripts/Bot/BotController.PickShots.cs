// Debug-only test tooling. See docs/netplay/05-local-testing.md.
#if DEBUG
using System.Collections.Generic;
using TeamBonk.Helpers;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>TB_PICKSHOTS=1: a picture of every way in which rewards wait or are chosen, twice each.</summary>
    public partial class BotController
    {
        private static readonly bool pickShots = System.Environment.GetEnvironmentVariable("TB_PICKSHOTS") == "1";
        private readonly Dictionary<string, int> shotsOf = [];
        /// <summary>TB_PICKFALL=seconds: the guest falls that long into the run and after every revive, and the host takes its time to choose.</summary>
        internal static readonly float PickFall = float.TryParse(System.Environment.GetEnvironmentVariable("TB_PICKFALL"), out var fall) ? fall : 0f;
        private static readonly bool pickFallAll = System.Environment.GetEnvironmentVariable("TB_PICKFALLALL") == "1"; // the host soon after them
        private float upSince = -1f;
        private string pickState = "";
        private float pickSince;

        private void TickPickShots()
        {
            var ui = UiManager.Instance;
            if (!pickShots || ui == null || ui.encounterWindows == null || GameManager.Instance?.player == null || !synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            var encounters = Plugin.Services.GetRequiredService<IEncounterService>();
            var isDown = GameManager.Instance.player.IsDead();
            upSince = isDown ? -1f : upSince < 0f ? Time.time : upSince;
            if (PickFall > 0f && (!IsAutoHost || pickFallAll) && !isDown && Time.time > upSince + PickFall + (IsAutoHost ? 6f : 0f) && !Assets.Scripts.Utility.MyTime.paused)
            {
                Fall(GameManager.Instance.player);
            }

            var state = BotRewards.ActiveWindow() != null ? "window" : encounters.IsWaiting ? "waits" : ChoicePrompt.IsShown ? "card" : "";
            state = state.Length == 0 ? "" : (IsAutoHost ? "host" : "guest") + (isDown ? "-down-" : "-up-") + state;
            if (state != pickState)
            {
                Plugin.Log.LogInfo($"[picks] {state} (was {pickState} for {Time.unscaledTime - pickSince:F1} s), paused {Assets.Scripts.Utility.MyTime.paused}, queue {ui.encounterWindows.rewardQueue.Count}, level {GameManager.Instance.player.inventory.playerXp.level}.");
                pickState = state;
                pickSince = Time.unscaledTime;
            }

            var taken = shotsOf.GetValueOrDefault(state);
            if (state.Length > 0 && taken < 2 && Time.unscaledTime > pickSince + 0.7f)
            {
                shotsOf[state] = taken + 1;
                pickSince = Time.unscaledTime + 2f;
                CoroutineRunner.Instance.Run(OwnShot.TakeOwn(System.IO.Path.Combine(System.Environment.GetEnvironmentVariable("TB_PICTURES"), $"{state}-{taken + 1}.want")));
            }
        }
    }
}
#endif
