using System.Collections;
using Assets.Scripts.Inventory__Items__Pickups.Stats;
using Assets.Scripts.Saves___Serialization.Progression.Challenges;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// A challenge changes stats, such as twice the enemies in Hyper, and hands them to the player once, when the game makes them.
    /// Looks at the start of every map whether they arrived, and adds what is missing.
    /// </summary>
    internal static class ChallengeStats
    {
        internal static void Check()
        {
            if (ChallengesTracker.GetCurrentChallenge() != null)
            {
                CoroutineRunner.Instance.Run(CheckSoon());
            }
        }

        private static IEnumerator CheckSoon()
        {
            yield return new WaitForSecondsRealtime(1f);
            var inventory = GameManager.Instance?.player?.inventory;
            var challenge = ChallengesTracker.GetCurrentChallenge();
            if (inventory == null || challenge == null)
            {
                yield break;
            }

            inventory.playerStats.ForceUpdateStats();
            foreach (var modifier in challenge.challengeModifiers)
            {
                var stats = modifier == null ? null : modifier.statModifiers;
                for (var i = 0; stats != null && i < stats.Length; i++)
                {
                    var (stat, before) = (stats[i].stat, inventory.playerStats.GetStat(stats[i].stat));
                    if (Mathf.Approximately(before, PlayerStatsNew.GetBaseValue(stat)))
                    {
                        inventory.statInventory.ChangeStat(stats[i], true, 0f, false);
                        inventory.playerStats.ForceUpdateStats();
                    }

                    Plugin.Log.LogInfo($"[challenge-stats] {challenge.name}, {modifier.internalName}: {stat} {stats[i].modifyType} {stats[i].modification:F2}. Was {before:F2}, is {inventory.playerStats.GetStat(stat):F2}.");
                }
            }
        }
    }
}
