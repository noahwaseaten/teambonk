using Assets.Scripts.Inventory__Items__Pickups;
using Assets.Scripts.Inventory__Items__Pickups.Stats;
using Assets.Scripts.Menu.Shop;
using Assets.Scripts.UI.InGame.Rewards;
using Assets.Scripts.UI.InGame.Rewards.Effects;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Common;
using TeamBonk.Helpers;
using TeamBonk.Services;
using UnityEngine;

namespace TeamBonk.Patches
{
    /// <summary>
    /// "Revive Speed" among the options of a charge shrine, now and then and only in a team. The option is one of the game's own, marked
    /// with the stat the game does not use; what it says and what it does are ours.
    /// </summary>
    [HarmonyPatch]
    internal static class ReviveUpgradePatches
    {
        internal const EStat Marker = EStat.Unused0;
        private const float Chance = 0.25f;

        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();

        /// <summary>Never more than there is still room for, so that nobody pays for nothing.</summary>
        private static float Amount(ERarity rarity) => Mathf.Min(ReviveCharge.MaxSpeed - ReviveSpeed.Own, rarity switch
        {
            ERarity.Legendary => 0.5f,
            ERarity.Epic => 0.3f,
            ERarity.Rare => 0.2f,
            ERarity.Uncommon => 0.15f,
            _ => 0.1f,
        });

        private static bool IsOurs(EncounterOffer offer) => offer?.effects is { Length: 1 } effects && effects[0]?.statModifier?.stat == Marker;

        private static string Describe(EncounterOffer offer) =>
            $"Gain <b><color=#24ff36>{Amount(offer.rarity) * 100f:F0}%</color></b> <color=#ffe88a>Revive Speed</color>";

        /// <summary>Before the finalizer of SameStart, so that a roll shared by the team is shared here too.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(typeof(EncounterData), nameof(EncounterData.GetOffers))]
        public static void GetOffers_Postfix(EncounterData __instance, Il2CppReferenceArray<EncounterOffer> __result)
        {
            if (__instance.encounterType != EEncounter.RandomStats || __result == null || __result.Length < 2
                || !synchronizationService.HasNetplaySessionStarted() || playerManagerService.IsAlone
#if DEBUG
                || (Random.value >= Chance && !Scripts.Bot.BotController.ReviveUpgradeTour)
#else
                || Random.value >= Chance
#endif
                || ReviveSpeed.IsFull)
            {
                return;
            }

            // The last one: when the time runs out the first is taken.
            var offer = __result[__result.Length - 1];
            if (offer?.effects is { Length: 1 } effects && effects[0].effectType == EEncounterEffect.StatChange)
            {
                effects[0].statModifier = new StatModifier { stat = Marker, modifyType = EStatModifyType.Addition, modification = Amount(offer.rarity) };
                Plugin.Log.LogInfo($"[revive] a shrine offers {Amount(offer.rarity):P0} revive speed.");
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(EncounterOffer), nameof(EncounterOffer.GetEffectsDescription))]
        public static bool GetEffectsDescription_Prefix(EncounterOffer __instance, ref string __result)
        {
            if (!IsOurs(__instance))
            {
                return true;
            }

            __result = Describe(__instance);
            return false;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(EncounterButton), nameof(EncounterButton.SetOffer))]
        public static void SetOffer_Postfix(EncounterButton __instance, EncounterOffer offer)
        {
            if (IsOurs(offer))
            {
                __instance.t_description.text = Describe(offer);
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(EncounterOffer), nameof(EncounterOffer.ApplyEffects))]
        public static bool ApplyEffects_Prefix(EncounterOffer __instance)
        {
            if (!IsOurs(__instance))
            {
                return true;
            }

            var amount = Amount(__instance.rarity);
            ReviveSpeed.Add(amount);
            UiManager.Instance.shrineLogs?.AddLog(new StatModifier { stat = Marker, modifyType = EStatModifyType.Addition, modification = amount }, true);
            return false;
        }
    }
}
