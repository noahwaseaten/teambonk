using Assets.Scripts.Inventory__Items__Pickups;
using Assets.Scripts.Saves___Serialization.Progression.Achievements;
using Assets.Scripts.Saves___Serialization.Progression.Unlocks;
using HarmonyLib;
using Microsoft.Extensions.DependencyInjection;
using System.Collections.Generic;
using TeamBonk.Common.Messages.GameNetworkMessages;
using TeamBonk.Services;

namespace TeamBonk.Patches
{
    /// <summary>
    /// Lets a run offer what any teammate has unlocked. The game asks <c>IsAvailable</c> while it fills the item pool
    /// (<c>OnNewRunStarted</c>) and while it rolls level-up options (<c>GetRandomUpgrades</c>); only those two get the wider
    /// answer, so menus, achievements and saves keep seeing the player's own unlocks.
    /// </summary>
    [HarmonyPatch]
    internal static class TeamUnlocksPatches
    {
        private static readonly ILobbySettingsService lobbySettingsService = Plugin.Services.GetService<ILobbySettingsService>();
        private static bool isRolling;
        private static int granted;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(RunUnlockables), nameof(RunUnlockables.OnNewRunStarted))]
        [HarmonyPatch(typeof(InventoryUtility), nameof(InventoryUtility.GetRandomUpgrades))]
        public static void Roll_Prefix() => isRolling = true;

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(RunUnlockables), nameof(RunUnlockables.OnNewRunStarted))]
        [HarmonyPatch(typeof(InventoryUtility), nameof(InventoryUtility.GetRandomUpgrades))]
        public static void Roll_Finalizer() => isRolling = false;

        [HarmonyPostfix]
        [HarmonyPatch(typeof(RunUnlockables), nameof(RunUnlockables.OnNewRunStarted))]
        public static void OnNewRunStarted_Postfix()
        {
            var items = 0;
            foreach (var rarity in RunUnlockables.availableItems)
            {
                items += rarity.Value.Count;
            }

            Plugin.Log.LogInfo($"[unlocks] {items} items in this run's pool, {granted} thanks to teammates.");
            granted = 0;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MyAchievements), nameof(MyAchievements.IsAvailable))]
        public static void IsAvailable_Postfix(UnlockableBase unlockable, ref bool __result)
        {
            // Bought but not available means the player switched it off themselves: respect that.
            if (!isRolling || __result || !IsInTeamPool(unlockable) || MyAchievements.IsPurchased(unlockable))
            {
                return;
            }

            __result = true;
            granted++;
        }

        private static UnlockSet poolSource;
        private static readonly HashSet<int> pool = [];

        /// <summary>By instance id: the game passes the base type, and wrappers cannot be cast down.</summary>
        private static bool IsInTeamPool(UnlockableBase unlockable)
        {
            var team = lobbySettingsService.TeamUnlocks;
            if (!ReferenceEquals(team, poolSource))
            {
                poolSource = team;
                pool.Clear();
                var data = DataManager.Instance;
                foreach (var item in data.unsortedItems)
                {
                    if (team.Items.Contains((int)item.eItem)) pool.Add(item.GetInstanceID());
                }

                foreach (var weapon in data.unsortedWeapons)
                {
                    if (team.Weapons.Contains((int)weapon.eWeapon)) pool.Add(weapon.GetInstanceID());
                }

                foreach (var tome in data.unsortedTomes)
                {
                    if (team.Tomes.Contains((int)tome.eTome)) pool.Add(tome.GetInstanceID());
                }
            }

            return pool.Contains(unlockable.GetInstanceID());
        }
    }
}
