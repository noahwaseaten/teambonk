using HarmonyLib;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches.Inventories
{
    [HarmonyPatch(typeof(PlayerInventory))]
    internal static class PlayerInventoryPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();

        /// <summary>No inventory tick (projectiles) when dead; status effects only.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerInventory.PhysicsTick))]
        public static bool PhysicsTick_Prefix(PlayerInventory __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            var player = GameManager.Instance.player;
            if (player != null && player.inventory is { } mine && mine.Pointer == __instance.Pointer && player.IsDead())
            {
                __instance.statusEffects.Tick();
                return false;
            }

            return true;
        }

        private static int found, fromTeam, everyoneForThemselves, spent;

        /// <summary>For the log: two players whose gold differs can be compared line by line.</summary>
        private static void Note(int change)
        {
            if (SynchronizationService.IsTeamGold)
            {
                fromTeam += change;
            }
            else if (change >= 0)
            {
                found += Plugin.CAN_SEND_MESSAGES ? change : 0;
                everyoneForThemselves += Plugin.CAN_SEND_MESSAGES ? 0 : change;
            }
            else
            {
                spent -= change;
                Plugin.Log.LogInfo($"[gold] Paid {-change}. Since the start of the game: found {found}, from the team {fromTeam}, other {everyoneForThemselves}, spent {spent}.");
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerInventory.ChangeGold))]
        public static void ChangeGold_Prefix(PlayerInventory __instance, out int __state)
        {
            __state = __instance.goldInt;
        }

        /// <summary>Shared XP: gold gains only, as what was really gained: the game adds this player's own gold bonus to the amount.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(PlayerInventory.ChangeGold))]
        public static void ChangeGold_Postfix(PlayerInventory __instance, int amount, int __state)
        {
            // Initialized, not Started: gold gained during a transition barrier is shared too, like XP.
            if (!synchronizationService.HasNetplaySessionInitialized())
            {
                return;
            }

            if (!synchronizationService.IsSharedExperienceEnabled())
            {
                return;
            }

#if DEBUG
            if (Configuration.ModConfig.TestSpawnEnemies.Value == 0) // thousands of lines cost a measurement more than the game does
                Plugin.Log.LogInfo($"[gold] {amount:+#;-#;0} -> {__instance.goldInt}{(Plugin.CAN_SEND_MESSAGES ? "" : " (applied from the network)")}");
#endif

            var gained = __instance.goldInt - __state;
            Note(gained);
            if (!Plugin.CAN_SEND_MESSAGES)
            {
                return;
            }

            if (amount < 0 || gained <= 0)
            {
                return;
            }

            synchronizationService.OnChangeGold(gained);
        }
    }
}
