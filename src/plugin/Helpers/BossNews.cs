using Actors.Enemies;
using Assets.Scripts.Actors.Enemies;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>A boss that somebody woke on their own (a coffin, a challenger) shows up for the whole team without a word from the game.</summary>
    internal static class BossNews
    {
        private const float Seconds = 3.5f;

        /// <summary>The four that lie in the graveyard's coffins and guard its keys.</summary>
        internal static bool IsFromCoffin(Enemy enemy) => enemy.enemyData != null
            && enemy.enemyData.enemyName is EEnemy.GhostGrave1 or EEnemy.GhostGrave2 or EEnemy.GhostGrave3 or EEnemy.GhostGrave4;

        /// <summary>
        /// Extra health in Endless. The game gives the four 13k, 30k, 73k and twice 124k late in a run, so the first was gone before anyone saw
        /// it when the fourth was a fight; now each takes a little longer than the one before.
        /// </summary>
        internal static float EndlessHealth(Enemy enemy) => enemy.enemyData == null ? 1f : enemy.enemyData.enemyName switch
        {
            EEnemy.GhostGrave1 => 4f,
            EEnemy.GhostGrave2 => 2f,
            _ => 1f,
        };

        internal static void Tell(Enemy enemy, EEnemyFlag flag)
        {
            if ((flag & EEnemyFlag.Boss) == 0 || enemy.enemyData == null)
            {
                return;
            }

            Banner.ShowNews(new Banner.Message
            {
                Title = $"{enemy.enemyData.GetName()} has appeared!",
                Colour = Scripts.Modal.MenuKit.Red,
                Detail = IsFromCoffin(enemy) ? "Beat them for a crypt key" : "",
            }, Seconds);
        }
    }
}
