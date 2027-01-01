using Assets.Scripts.Utility;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Services;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// What must always be true in a run, whichever message got lost or came in the wrong order. When it is not, it is put right after a
    /// moment and written to the log: that line is where to start looking.
    /// </summary>
    internal static class Watchdog
    {
        private const float Patience = 3f;

        private static float pausedSince = -1f, upSince = -1f, goesOnSince = -1f;

        /// <summary>Every frame with a player on the map, also after the end of the run.</summary>
        internal static void Tick(bool isInRun)
        {
            var manager = GameManager.Instance;
            var ui = UiManager.Instance;
            if (ui == null || ui.encounterWindows == null || ui.pause == null)
            {
                return;
            }

            var isLost = !isInRun && manager.isGameOver && Plugin.Services.GetRequiredService<ISynchronizationService>().HasRunEnded();
            if (Lasts(ref goesOnSince, isLost && !MyTime.paused, "the run is over and the game goes on"))
            {
                MyTime.Pause();
            }

            var rounds = Plugin.Services.GetRequiredService<IEncounterService>();
            var hasReason = ui.encounterWindows.encounterInProgress || ui.pause.IsPaused() || rounds.IsWaiting || rounds.AwaitedSeconds >= 0f
                || TeamBreak.IsOn || TeamBreak.RoundSeconds >= 0f || manager.cutscene || manager.isGameOver;
            if (Lasts(ref pausedSince, isInRun && MyTime.paused && !hasReason, "the game stands still and nobody is choosing"))
            {
                MyTime.Unpause();
            }

            var health = manager.player.inventory.playerHealth;
            if (Lasts(ref upSince, isInRun && Patches.PlayerHealthPatches.IsLocalPlayerDown && health.hp > 0, "this player is down and has health"))
            {
                health.hp = 0;
            }
        }

        private static bool Lasts(ref float since, bool isWrong, string what)
        {
            if (!isWrong)
            {
                since = -1f;
                return false;
            }

            since = since < 0f ? Time.unscaledTime : since;
            if (Time.unscaledTime < since + Patience)
            {
                return false;
            }

            since = -1f;
            Plugin.Log.LogWarning($"[guard] {System.DateTime.Now:HH:mm:ss} {what}; put right.");
            return true;
        }
    }
}
