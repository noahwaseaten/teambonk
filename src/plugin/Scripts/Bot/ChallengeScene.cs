// Debug-only test tooling. See docs/netplay/05-local-testing.md.
#if DEBUG
using System.Linq;
using Assets.Scripts.Game.Other;
using Assets.Scripts.Inventory__Items__Pickups;
using Assets.Scripts.Menu.Shop;
using Assets.Scripts.Saves___Serialization.Progression.Challenges;
using HarmonyLib;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>TB_CHALLENGE=part of a name: the host plays this challenge. Every machine says what it has of it.</summary>
    [HarmonyPatch]
    internal static class ChallengeScene
    {
        private static readonly string wanted = System.Environment.GetEnvironmentVariable("TB_CHALLENGE");
        private static float nextAt;
        private static readonly EStat[] shown = [EStat.Difficulty, EStat.EnemyAmountMultiplier, EStat.EnemySizeMultiplier, EStat.EnemySpeedMultiplier, EStat.EnemyHpMultiplier, EStat.EnemyDamageMultiplier, EStat.EnemyScalingMultiplier, EStat.DamageMultiplier, EStat.XpIncreaseMultiplier];

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ChallengesTracker), nameof(ChallengesTracker.OnInventoryInitialized))]
        public static void OnInventoryInitialized_Postfix(PlayerInventory pinv)
        {
            var amount = pinv?.playerStats?.GetStat(EStat.EnemyAmountMultiplier) ?? 0f;
            Plugin.Log.LogInfo($"[challenge-test] modifiers go to an inventory of character {pinv?.characterData?.eCharacter}: {ChallengesTracker.challengeModifiers?.Length} of them, enemy amount now {amount:F2}.");
        }

        internal static void Choose(RunConfig run)
        {
            if (string.IsNullOrEmpty(wanted))
            {
                return;
            }

            foreach (var map in DataManager.Instance.maps)
            {
                foreach (var stage in map.stages)
                {
                    foreach (var challenge in stage.challenges)
                    {
                        Plugin.Log.LogInfo($"[challenge-test] {map.eMap} tier {challenge.tier} {challenge.name}: {string.Join(", ", challenge.challengeModifiers.Select(m => $"{m.internalName} [{string.Join(" ", (m.statModifiers ?? new(0)).Select(s => $"{s.stat} {s.modifyType} {s.modification}"))}]"))}; won by {challenge.winCondition?.name}");
                    }
                }
            }

            run.stageData = run.mapData.stages[run.mapTierIndex];
            run.challenge = run.stageData.challenges.FirstOrDefault(c => c.name.Contains(wanted));
            Plugin.Log.LogInfo($"[challenge-test] chosen: {run.challenge?.name}.");
        }

        internal static void Tick()
        {
            if (string.IsNullOrEmpty(wanted) || UnityEngine.Time.unscaledTime < nextAt || GameManager.Instance?.player == null)
            {
                return;
            }

            nextAt = UnityEngine.Time.unscaledTime + 10f;
            var size = GameManager.Instance.player.transform.localScale.y;
            var left = Patches.RunEvents.Speedruns().Select(s => s.timeLeftOnStage).DefaultIfEmpty(-1f).First();
            var modifiers = ChallengesTracker.challengeModifiers;
            Plugin.Log.LogInfo($"[challenge-test] {ChallengesTracker.GetCurrentChallenge()?.name}, modifiers {modifiers?.Length}, won {ChallengesTracker.winCondition?.completed}, size {size:F2}, time left {left:F0}; "
                + $"{string.Join(", ", shown.Select(s => $"{s} {Assets.Scripts.Inventory.Stats.PlayerStats.GetStat(s):F2}"))}; {Assets.Scripts.Managers.EnemyManager.Instance.numEnemies} enemies.");
        }
    }
}
#endif
