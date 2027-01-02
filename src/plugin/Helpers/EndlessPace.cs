using System;
using System.Collections.Generic;
using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Utility;
using TeamBonk.Common;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// Endless follows the team. Every machine times the fights, which puts them into everybody's log; only the host's numbers count, since
    /// enemies get their health there. See <see cref="EndlessScaling.KeepUp"/>.
    /// </summary>
    internal static class EndlessPace
    {
        private const float LookSeconds = 0.25f;

        private static float stageBoss = 1f, bigBoss = 1f;
        private static float nextLook, lastLook, seconds;
        private static double health;
        private static int downsBefore, bosses;
        private static double takenBefore;
        private static bool isFighting, isBig;
        private static readonly HashSet<uint> seen = [];

        /// <summary>The boss at the portal and the big boss get all of it. Everything else gets less: there is far more of it.</summary>
        internal static float Health(EEnemyFlag flag, bool isBigBossRoom) =>
            isBigBossRoom && (flag & EEnemyFlag.StageBoss) != 0 ? bigBoss
            : (flag & EEnemyFlag.StageBoss) != 0 ? stageBoss
            : Mathf.Sqrt(stageBoss);

        /// <summary>Per frame, during a run.</summary>
        internal static void Tick(IEnumerable<KeyValuePair<uint, Enemy>> enemies)
        {
            if (Time.unscaledTime < nextLook)
            {
                return;
            }

            nextLook = Time.unscaledTime + LookSeconds;
            // The game's own clock: it stands still while the team picks.
            var passed = Mathf.Clamp(Time.time - lastLook, 0f, 1f);
            lastLook = Time.time;

            var endless = Plugin.Services.GetRequiredService<IEndlessRunService>();
            if (!endless.Active || MyTime.paused)
            {
                return;
            }

            bool isAnyAlive = false, isAnyHurt = false;
            foreach (var pair in enemies)
            {
                var enemy = pair.Value;
                if (enemy == null || (enemy.enemyFlag & EEnemyFlag.StageBoss) == 0 || enemy.IsDead())
                {
                    continue;
                }

                isAnyAlive = true;
                isAnyHurt |= enemy.hp < enemy.maxHp;
                if (seen.Add(pair.Key))
                {
                    health += enemy.maxHp;
                    bosses++;
                }
            }

            if (isAnyAlive)
            {
                if (!isFighting && isAnyHurt)
                {
                    isFighting = true;
                    isBig = EndlessRooms.IsBoss(endless.CurrentRoom);
                    seconds = 0f;
                    (downsBefore, takenBefore) = (TeamStats.Downs, TeamStats.DamageTaken);
                }

                seconds += isFighting ? passed : 0f;
                return;
            }

            if (seen.Count == 0)
            {
                return;
            }

            // Gone within one look, without ever being seen hurt: that is a fight of no time at all.
            Learn(endless, isFighting ? seconds : 0f, isFighting ? isBig : EndlessRooms.IsBoss(endless.CurrentRoom));
            Forget();
        }

        private static void Learn(IEndlessRunService endless, float took, bool big)
        {
            var stage = endless.Transitions + 1;
            if (stage > EndlessScaling.LastOfFirstMap)
            {
                if (big)
                {
                    bigBoss = EndlessScaling.KeepUp(bigBoss, took, true);
                }
                else
                {
                    stageBoss = EndlessScaling.KeepUp(stageBoss, took, false);
                }
            }

            Plugin.Log.LogInfo(FormattableString.Invariant($"[pace] stage {stage}, {(big ? "big boss" : "portal boss")}: {bosses} with {health:F0} health in {took:F0} s; here {(isFighting ? TeamStats.Downs - downsBefore : 0)} down and {(isFighting ? TeamStats.DamageTaken - takenBefore : 0d):F0} damage taken. From now on portal bosses x{stageBoss:F2}, big bosses x{bigBoss:F2}."));
        }

        private static void Forget()
        {
            seen.Clear();
            (health, bosses, seconds, isFighting) = (0d, 0, 0f, false);
        }

        /// <summary>For a new run.</summary>
        internal static void Reset()
        {
            Forget();
            stageBoss = bigBoss = 1f;
        }

        /// <summary>A boss that is still there when the team leaves was not beaten.</summary>
        internal static void OnStageChange() => Forget();
    }
}
