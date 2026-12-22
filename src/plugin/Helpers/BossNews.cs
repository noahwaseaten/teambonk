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
        /// Extra health once Endless is past its first stages. At the seventh the game gave the four 30k, 67k, 164k and twice 279k, against a
        /// team that dealt 280k a second; now each takes a little longer than the one before.
        /// </summary>
        internal static float EndlessHealth(Enemy enemy) => enemy.enemyData == null ? 1f : enemy.enemyData.enemyName switch
        {
            EEnemy.GhostGrave1 => 8f,
            EEnemy.GhostGrave2 => 5f,
            EEnemy.GhostGrave3 => 3f,
            _ => 1f,
        };

        internal static void Tell(Enemy enemy, EEnemyFlag flag)
        {
            if ((flag & EEnemyFlag.Boss) == 0 || enemy.enemyData == null)
            {
                return;
            }

            ScreenTextHelper.ShowNews($"<color=#FF5A4D>{enemy.enemyData.GetName()} has appeared!</color>" + (IsFromCoffin(enemy) ? "\n<size=70%>Beat them for a crypt key</size>" : ""),
                EncounterInputGrace.TextPosition, Seconds);
        }
    }
}
