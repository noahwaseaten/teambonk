using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Utility;
using HarmonyLib;
using TeamBonk.Helpers;
using Microsoft.Extensions.DependencyInjection;
using UnityEngine;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(ChestOpening))]
    internal static class ChestOpeningPatches
    {
        private static readonly Services.ISynchronizationService synchronizationService = Plugin.Services.GetService<Services.ISynchronizationService>();
        private static readonly Services.IEncounterService encounterService = Plugin.Services.GetService<Services.IEncounterService>();

        /// <summary>Skip the opening animation unless everyone is choosing together.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(ChestOpening.OpenChest))]
        public static void OpenChest_Postfix(ChestOpening __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (encounterService.IsSharedRound)
            {
                return;
            }

            __instance.skipped = true;
        }
    }


    [HarmonyPatch(typeof(ChestWindowUi))]
    internal static class ChestWindowUiPatches
    {
        private static readonly Services.ISynchronizationService synchronizationService = Plugin.Services.GetService<Services.ISynchronizationService>();
        private static readonly Services.IEncounterService encounterService = Plugin.Services.GetService<Services.IEncounterService>();

        // SE-12 diagnostic; null = not sampled yet.
        private static bool? itemCallbacksWereSet;
        private static bool reportedStrandedItemCallbacks;

        /// <summary>Diagnostic for #93 (chest soft lock). No netplay guard: logging only.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(ChestWindowUi.Open))]
        public static void Open_Prefix(ChestWindowUi __instance, Assets.Scripts.UI.InGame.Rewards.EEncounter encounterType)
        {
            if (__instance.chestOpening == null || __instance.b_open == null ||
                __instance.b_leave == null || __instance.b_take == null ||
                __instance.b_banish == null || __instance.t_itemName == null)
            {
                Plugin.Log.LogError($"[chest #93] ChestWindowUi.Open about to dereference a destroyed ref: " +
                    $"encounter={encounterType} shared={synchronizationService.IsSharedExperienceEnabled()} " +
                    $"chestOpening={__instance.chestOpening == null} b_open={__instance.b_open == null} " +
                    $"b_leave={__instance.b_leave == null} b_take={__instance.b_take == null} " +
                    $"b_banish={__instance.b_banish == null} t_itemName={__instance.t_itemName == null}");
            }

            ReportStrandedItemCallbacks();
        }

        /// <summary>Reports once if the item-callback statics were stranded by a throw (cf. P1-9).</summary>
        private static void ReportStrandedItemCallbacks()
        {
            var setNow = ItemInventory.A_ItemAdded != null && ItemInventory.A_ItemRemoved != null;

            if (!itemCallbacksWereSet.HasValue)
            {
                itemCallbacksWereSet = setNow;
                return;
            }

            if (!itemCallbacksWereSet.Value || setNow || reportedStrandedItemCallbacks)
            {
                return;
            }

            reportedStrandedItemCallbacks = true;
            Plugin.Log.LogError(
                "[chest #81] ItemInventory.A_ItemAdded/A_ItemRemoved were set when the first chest " +
                $"opened and are null now (added={ItemInventory.A_ItemAdded == null} " +
                $"removed={ItemInventory.A_ItemRemoved == null}). The mod borrows and restores those " +
                "around NetPlayer.AddItem/RemoveItem, so something threw in between and the game's " +
                "item callbacks are dead for the rest of the process - the suspected cause of " +
                "chests only offering banish after the first one.");
        }

        /// <summary>Opens itself, unless everyone is choosing together.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(ChestWindowUi.Open))]
        public static void Open_Postfix(ChestWindowUi __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (encounterService.IsSharedRound)
            {
                return;
            }

            __instance.OpenButton();
        }

        /// <summary>The game shows the open button a moment after the window; by then this chest is open already.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(ChestWindowUi.ShowOpenButton))]
        public static bool ShowOpenButton_Prefix() =>
            !synchronizationService.HasNetplaySessionStarted() || encounterService.IsSharedRound;

        /// <summary>5 s of invulnerability after opening a chest, when not in shared experience.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(ChestWindowUi.OpeningFinished))]
        public static void OpeningFinished_Postfix(ChestWindowUi __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (encounterService.IsSharedRound)
            {
                return;
            }

            if (!GameManager.Instance.player.playerInput.CanInput())
            {
                Plugin.Log.LogInfo("Player cannot input, skipping invulnerability after chest opening.");
                return;
            }

            MyTime.Unpause();

            Protection.Start(5f, windowOpen: true);
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(ChestWindowUi.OnClose))]
        public static void OnClose_Postfix(ChestWindowUi __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            Protection.WindowClosed(0.3f);
        }

        /// <summary>Clears session statics.</summary>
        internal static void Reset()
        {
            itemCallbacksWereSet = null;
            reportedStrandedItemCallbacks = false;
        }
    }
}
