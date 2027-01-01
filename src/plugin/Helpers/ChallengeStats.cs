using System.Collections;
using Assets.Scripts.Inventory__Items__Pickups.Stats;
using Assets.Scripts.Saves___Serialization.Progression.Challenges;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// A challenge changes stats, such as twice the enemies in Hyper. The game hands them to the player once, when it makes them, and
    /// works them into the numbers later. Looks on every map whether both happened. Never adds a change that is already there: the
    /// numbers alone do not tell, they still read as before when the map begins, and 3.2.0 added everything twice.
    /// </summary>
    internal static class ChallengeStats
    {
        /// <summary>Of the game's own time, which stands still until everybody is there.</summary>
        private const float WaitSeconds = 3f;

        internal static void Check()
        {
            if (ChallengesTracker.GetCurrentChallenge() != null)
            {
                CoroutineRunner.Instance.Run(CheckSoon());
            }
        }

        private static IEnumerator CheckSoon()
        {
            yield return new WaitForSeconds(WaitSeconds);
            var inventory = GameManager.Instance?.player?.inventory;
            var challenge = ChallengesTracker.GetCurrentChallenge();
            if (inventory == null || challenge == null)
            {
                yield break;
            }

            foreach (var modifier in challenge.challengeModifiers)
            {
                var stats = modifier == null ? null : modifier.statModifiers;
                for (var i = 0; stats != null && i < stats.Length; i++)
                {
                    var (change, before, times) = (stats[i], inventory.playerStats.GetStat(stats[i].stat), TimesAdded(inventory.statInventory, stats[i]));
                    if (times == 0)
                    {
                        inventory.statInventory.ChangeStat(change, true, 0f, false);
                    }

                    inventory.playerStats.UpdateStat(change.stat); // only works it out again
                    Plugin.Log.LogInfo($"[challenge-stats] {challenge.name}: {change.stat} {change.modifyType} {change.modification:F2}, there {times} time(s). Was {before:F2}, is {inventory.playerStats.GetStat(change.stat):F2}.");
                }
            }
        }

        private static int TimesAdded(StatInventory inventory, StatModifier change)
        {
            if (!inventory.permanentChanges.ContainsKey(change.stat))
            {
                return 0;
            }

            var (times, added) = (0, inventory.permanentChanges[change.stat]);
            for (var i = 0; i < added.Count; i++)
            {
                if (added[i].modifyType == change.modifyType && Mathf.Approximately(added[i].modification, change.modification))
                {
                    times++;
                }
            }

            return times;
        }
    }
}
