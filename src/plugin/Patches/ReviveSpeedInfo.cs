using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Inventory__Items__Pickups.Stats;
using HarmonyLib;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Helpers;
using TeamBonk.Services;
using UnityEngine;

namespace TeamBonk.Patches
{
    /// <summary>Revive speed where the game shows its own stats: the stats panel, the shrine log, and the text of the Medkit.</summary>
    [HarmonyPatch]
    internal static class ReviveSpeedInfoPatches
    {
        private const string RowName = "TeamBonkReviveSpeed";

        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();

        private static readonly ILobbySettingsService lobbySettingsService = Plugin.Services.GetService<ILobbySettingsService>();

        private static bool Matters => synchronizationService.HasNetplaySessionStarted() && !playerManagerService.IsAlone && !lobbySettingsService.OriginalGame;

        /// <summary>Everything that shows the panel or a new number on it.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(typeof(StatsUi), nameof(StatsUi.Refresh))]
        [HarmonyPatch(typeof(StatsUi), nameof(StatsUi.OnEnable))]
        public static void ShowRow_Postfix(StatsUi __instance)
        {
            var entries = __instance.entries;
            if (entries == null || entries.Count == 0)
            {
                return;
            }

            var last = entries[entries.Count - 1];
            var parent = last.transform.parent;
            var row = parent.Find(RowName);
            if (row == null)
            {
                if (!Matters)
                {
                    return;
                }

                row = MakeRow(last, parent);
            }

            row.gameObject.SetActive(Matters);
            row.GetComponent<StatEntry>().t_value.text = $"{ReviveSpeed.Own:0.0#}x";
        }

        private static Transform MakeRow(StatEntry original, Transform parent)
        {
            var row = Object.Instantiate(original.gameObject, parent, false).transform;
            row.name = RowName;
            row.SetSiblingIndex(original.transform.GetSiblingIndex() + 1);
            var entry = row.GetComponent<StatEntry>();
            entry.enabled = false;
            entry.t_stat.text = "Revive Speed";
            if (entry.toolTipObject != null)
            {
                entry.toolTipObject.text = "How fast you pull teammates and yourself out of a grave. From charge shrines and Medkits.";
            }

            return row;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ShrineLogs), nameof(ShrineLogs.AddLog))]
        public static void AddLog_Postfix(ShrineLogs __instance, StatModifier statModifier)
        {
            if (statModifier?.stat != ReviveUpgradePatches.Marker)
            {
                return;
            }

            var lines = __instance.gameObject.RuntimeGetComponentsInChildren<ShrineLogEntry>(true);
            if (lines.Length > 0)
            {
                lines[lines.Length - 1].Set($"<color=#24ff36>+{statModifier.modification * 100f:F0}%</color> Revive Speed");
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ItemData), nameof(ItemData.GetDescription))]
        public static void GetDescription_Postfix(ItemData __instance, ref string __result)
        {
            if (__instance.eItem == EItem.Medkit && Matters)
            {
                __result += $"\n+{ReviveSpeed.PerMedkit * 100f:F0}% Revive Speed";
            }
            else if (__instance.eItem == EItem.Campfire && Matters)
            {
                __result += "\nAlso heals teammates in its ring";
            }
            else if (TeamItems.Note(__instance.eItem) is { } note)
            {
                __result += "\n" + note;
            }
        }
    }
}
