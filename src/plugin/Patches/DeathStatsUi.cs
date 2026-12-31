using HarmonyLib;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using TMPro;

namespace TeamBonk.Patches
{
    /// <summary>No ownership check: display only, nothing is sent, and every peer's counts agree.</summary>
    [HarmonyPatch(typeof(DeathStatsUi))]
    internal static class DeathStatsUiPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IEndlessRunService endlessRunService = Plugin.Services.GetService<IEndlessRunService>();

        [HarmonyPostfix]
        [HarmonyPatch("Start")]
        public static void Start_Postfix(DeathStatsUi __instance)
        {
            if (!synchronizationService.HasNetplaySessionInitialized())
            {
                return;
            }

            try
            {
                var screen = UnityEngine.Object.FindObjectOfType<DeathScreen>();
                var won = screen != null && screen.tierVictory;
                Helpers.PastRuns.Begin(won);
                Helpers.QuestBook.OnRunOver(won);
                Helpers.TeamStats.IsOver = true;
                Helpers.TeamStats.Send();
                Scripts.Modal.TeamSummary.Show(__instance);
                Helpers.TeamStats.SendDamage(); // last: without it only the list in a player's details is missing
            }
            catch (System.Exception ex)
            {
                // The way back to the lobby leads through this screen.
                Plugin.Log.LogWarning($"[summary] No team table: {ex}");
            }

            try
            {
                // The game shows only this run's silver here. With what the player owns beside it, neither number looks like a mistake.
                var owned = SaveManager.Instance.progression.silver;
                Plugin.Log.LogInfo($"[silver] end screen '{__instance.t_silver.text}', owned {owned}.");
                __instance.t_silver.enableWordWrapping = false;
                __instance.t_silver.text += $" <size=60%>({owned} in total)</size>";
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning($"[silver] {ex.Message}");
            }

            if (!endlessRunService.Active)
            {
                return;
            }

            // Start (0x180532DE0) writes t_gold per Ghidra, whose names can be off by a slot (t_stats 0x20, t_gold 0x28).
            var text = PickSummaryText(__instance.t_gold) ?? PickSummaryText(__instance.t_stats);
            if (text == null)
            {
                Plugin.Log.LogWarning("[endless] End screen has no summary text; rooms survived not shown.");
                return;
            }

            var current = text.text;
            var separator = current.EndsWith("\n") ? "" : "\n";
            text.text = $"{current}{separator}Rooms: {endlessRunService.Transitions} / Loops: {endlessRunService.CompletedLoops}\n";
        }

        private static TextMeshProUGUI PickSummaryText(TextMeshProUGUI text)
            => text != null && !string.IsNullOrEmpty(text.text) && text.text.Contains('\n') ? text : null;
    }
}
