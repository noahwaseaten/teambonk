using Assets.Scripts._Data;
using Assets.Scripts.Inventory.Stats;
using Assets.Scripts.Inventory__Items__Pickups;
using Assets.Scripts.Inventory__Items__Pickups.Interactables;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Managers;
using Assets.Scripts.Menu.Shop;
using Assets.Scripts.Saves___Serialization.Progression.Achievements;
using Assets.Scripts.Saves___Serialization.Progression.Unlocks;
using Assets.Scripts.UI.InGame.Levelup;
using Assets.Scripts.UI.InGame.Rewards;
using HarmonyLib;
using Microsoft.Extensions.DependencyInjection;
using System.Collections.Generic;
using System.Linq;
using TeamBonk.Common;
using TeamBonk.Services;
using UnityEngine;
using Utility;

namespace TeamBonk.Patches
{
    /// <summary>
    /// On the first stage everyone is offered the same: the third level-up, Moai or shrine is the same roll for all, and each still
    /// picks for their own build. The game keeps its own odds: only its two random generators are set for the length of a roll.
    /// A charge shrine is the same roll on every stage, golden or not, with the luck of the whole team: when one player is offered
    /// something legendary, so are the others. Of a chest only the rarity is the same, on every stage: nobody gets a common item next to somebody's legendary one, and the
    /// items stay a surprise that is different for everyone.
    /// </summary>
    [HarmonyPatch]
    internal static class SameStartPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly ILobbySettingsService lobbySettingsService = Plugin.Services.GetService<ILobbySettingsService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly IPlayerStatsSyncService playerStatsSyncService = Plugin.Services.GetService<IPlayerStatsSyncService>();

        private static readonly SharedRoll rolls = new();

        private const int RefreshKind = 1000;
        private const int ChestKind = 2000;
        private const int GoldenKind = 3000;

        /// <summary>Instead of this player's own luck, while a charge shrine is rolled.</summary>
        internal static float? TeamLuck { get; private set; }

        /// <summary>Set while a shared roll runs.</summary>
        private static int? seed;
        private static bool isRefreshing;
        private static int lastSeed;
        private static Random.State unityBefore;
        private static Il2CppSystem.Random gameBefore;

        /// <summary>With the host's settings, so once per run on every peer.</summary>
        internal static void Reset() => rolls.Reset();

        /// <summary>What the team counts together on every stage. Whoever is one behind has their legendary at another chest than the others.</summary>
        internal static readonly int[] TeamKinds = [ChestKind, (int)EEncounter.RandomStats];

        internal static int Count(int kind) => rolls.Count(kind);

        internal static void CatchUp(int kind, int count)
        {
            if (rolls.CatchUp(kind, count))
            {
                Plugin.Log.LogInfo($"[chest] The team is at {(kind == ChestKind ? "chest" : "shrine")} {count}, this player was behind.");
            }
        }

        private static bool Begin(int kind)
        {
            var isShrine = kind == (int)EEncounter.RandomStats && IsSharing;
            if (seed.HasValue || !synchronizationService.HasNetplaySessionStarted() || (!isShrine && (!lobbySettingsService.SameStart || MapController.index != 0)))
            {
                return false;
            }

            // A refresh belongs to the offers it replaces, and must not use up the next level-up's roll.
            Start(isRefreshing ? rolls.Next(lastSeed, RefreshKind) : rolls.Next(playerManagerService.GetSeed(), kind));
            lastSeed = isRefreshing ? lastSeed : seed.Value;
            return true;
        }

        /// <summary>Rewards come to the whole team at once.</summary>
        private static bool IsSharing => synchronizationService.IsSharedExperienceEnabled() && !lobbySettingsService.OriginalGame;

        private static void Start(int with)
        {
            unityBefore = Random.state;
            gameBefore = MyRandom.random;
            seed = with;
            Seed();
        }

        private static void Seed()
        {
            Random.InitState(seed.Value);
            MyRandom.random = new Il2CppSystem.Random(seed.Value);
        }

        private static void End(bool began)
        {
            if (!began)
            {
                return;
            }

            seed = null;
            Random.state = unityBefore;
            MyRandom.random = gameBefore;
        }

        // ---------------------------------------------------------------- chests

        /// <summary>
        /// Everyone gets something from every chest, so everybody's third chest has the same rarity, with the luck of the whole team.
        /// Rolled beside the game's own roll, which has the same odds but also rules of its own: a fresh save's first chest always came out common.
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(typeof(ItemUtility), nameof(ItemUtility.GetRandomChestItem))]
        public static void Chest_Prefix(EChest chestType, float luck, out EItemRarity? __state)
        {
            __state = null;
            if (!seed.HasValue && chestType is (EChest.Normal or EChest.Free or EChest.FreeCrypt)
                && synchronizationService.HasNetplaySessionStarted() && IsSharing)
            {
                Start(rolls.Next(playerManagerService.GetSeed(), ChestKind));
                try
                {
                    __state = Rarity.GetItemRarity(playerStatsSyncService.GetTeamLuck(luck));
                }
                finally
                {
                    End(true);
                }
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ItemUtility), nameof(ItemUtility.GetRandomChestItem))]
        public static void Chest_Postfix(ref ItemData __result, EItemRarity? __state)
        {
            if (__state.HasValue && __result != null && __result.rarity <= EItemRarity.Legendary)
            {
                __result = ItemUtility.GetRandomItemFromRarity(__state.Value) ?? __result; // which one is each player's own luck
                Plugin.Log.LogInfo($"[chest] {__state.Value} for everyone: {__result.eItem}, {__result.rarity}.");
            }
        }

        // ---------------------------------------------------------------- level-ups, balance shrine

        /// <summary>Not the Shady Guy: a shop is one player's own.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(typeof(UpgradePicker), nameof(UpgradePicker.ShuffleUpgrades))]
        public static void Shuffle_Prefix(EEncounter encounterType, out bool __state) =>
            __state = encounterType != EEncounter.ShadyGuy && Begin((int)encounterType);

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(UpgradePicker), nameof(UpgradePicker.ShuffleUpgrades))]
        public static void Shuffle_Finalizer(UpgradePicker __instance, EEncounter encounterType, bool __state)
        {
            End(__state);
#if DEBUG
            Plugin.Log.LogInfo($"[same-start] {encounterType} shared={__state || seed.HasValue} luck {__instance.moaiLuckMode} {string.Join(" | ", __instance.buttons.Select(b => b.gameObject.activeSelf ? b.isItem ? $"{b.itemData?.eItem}" : $"{b.upgradable?.GetName()}@{b.upgradable?.GetLevel()} {b.rarity}" : "-"))}");
#endif
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(LevelupScreen), nameof(LevelupScreen.Refresh))]
        public static void Refresh_Prefix() => isRefreshing = true;

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(LevelupScreen), nameof(LevelupScreen.Refresh))]
        public static void Refresh_Finalizer() => isRefreshing = false;

        /// <summary>
        /// The game draws new weapons and tomes from a list without the player's own, so two characters would get different ones from
        /// the same roll. They are drawn again from the team's queue; upgrades of what a player already has stay theirs.
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(typeof(InventoryUtility), nameof(InventoryUtility.GetRandomUpgrades))]
        public static void GetRandomUpgrades_Postfix(Il2CppSystem.Collections.Generic.List<IUpgradable> __result)
        {
            if (!seed.HasValue || __result == null)
            {
                return;
            }

            var isNew = Enumerable.Range(0, __result.Count).Where(i => __result[i].GetLevel() == 0).ToList();
            if (isNew.Count > 0)
            {
                var options = NewOnes();
                var queue = SharedRoll.Queue(seed.Value, options.Keys);
                for (var i = 0; i < isNew.Count && isNew.Count <= queue.Count; i++)
                {
                    __result[isNew[i]] = options[queue[i]];
                }
            }

            // The rarities come next; they must not depend on how long the list was.
            Seed();
        }

        /// <summary>Everything this player could be offered for the first time.</summary>
        private static Dictionary<int, IUpgradable> NewOnes()
        {
            const int Tomes = 10_000;
            var found = new Dictionary<int, IUpgradable>();
            void Add(int id, UnlockableBase data)
            {
                var option = Upgradable(data);
                // CanUnlockItem only knows about slots. IsAvailable is the game's own unlock check, here with the team's unlocks.
                if (option.GetLevel() == 0 && InventoryUtility.CanUnlockItem(option) && MyAchievements.IsAvailable(data)
                    && !RunUnlockables.banishedUpgradables.Contains(data))
                {
                    found[id] = option;
                }
            }

            foreach (var weapon in DataManager.Instance.unsortedWeapons) Add((int)weapon.eWeapon, weapon);
            foreach (var tome in DataManager.Instance.unsortedTomes) Add(Tomes + (int)tome.eTome, tome);
            return found;
        }

        /// <summary>The compiler does not see these as Il2Cpp objects; at run time they are.</summary>
        private static IUpgradable Upgradable(object data) => ((Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase)data).Cast<IUpgradable>();

        // ---------------------------------------------------------------- Moai

        /// <summary>
        /// How generous the Moai is gets rolled while its window opens, before the items: so the whole opening is one roll.
        /// Last, to know whether the window opens at all (<see cref="EncounterWindowPatches.PopReward_Prefix"/>).
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Last)]
        [HarmonyPatch(typeof(EncounterWindows), nameof(EncounterWindows.PopReward))]
        public static void Moai_Prefix(EncounterWindows __instance, bool __runOriginal, out bool __state) =>
            __state = __runOriginal && __instance.rewardQueue.Count > 0 && __instance.rewardQueue.Peek() == EEncounter.Moai && Begin((int)EEncounter.Moai);

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(EncounterWindows), nameof(EncounterWindows.PopReward))]
        public static void Moai_Finalizer(bool __state) => End(__state);

        // ---------------------------------------------------------------- shrines

        [HarmonyPrefix]
        [HarmonyPatch(typeof(EncounterData), nameof(EncounterData.GetOffers))]
        public static void Offers_Prefix(EncounterData __instance, out bool __state)
        {
            __state = Begin((int)__instance.encounterType);
            if (__state && __instance.encounterType == EEncounter.RandomStats && IsSharing)
            {
                TeamLuck = playerStatsSyncService.GetTeamLuck(PlayerStats.GetStat(EStat.Luck));
            }
        }

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(EncounterData), nameof(EncounterData.GetOffers))]
        public static void Offers_Finalizer(EncounterData __instance, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<EncounterOffer> __result, bool __state)
        {
            End(__state);
#if DEBUG
            Plugin.Log.LogInfo($"[same-start] shrine {__instance.encounterType} shared={__state} golden={ChargeShrine.lastRewardShrine?.isGolden} luck {PlayerStats.GetStat(EStat.Luck)} team {TeamLuck} {string.Join(" | ", (__result ?? new EncounterOffer[0]).Select(o => $"{o.rarity} {o.GetEffectsDescription()}"))}");
#endif
            TeamLuck = null;
        }

        /// <summary>Whether a shrine is golden is rolled as it appears, by each game for itself. Where it stands is the same for all.</summary>
        internal static bool BeginGolden(Vector3 place)
        {
            if (seed.HasValue || !synchronizationService.HasNetplaySessionInitialized())
            {
                return false;
            }

            var at = SharedRoll.Mix(Mathf.RoundToInt(place.x * 4f), Mathf.RoundToInt(place.z * 4f));
            Start(SharedRoll.Mix(SharedRoll.Mix(playerManagerService.GetSeed(), GoldenKind), at));
            return true;
        }

        internal static void EndGolden(bool began) => End(began);
    }
}
