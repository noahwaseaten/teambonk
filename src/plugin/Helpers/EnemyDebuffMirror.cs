using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Actors;
using Assets.Scripts.Game.Combat.EnemyDebuffs;
using System.Collections.Generic;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// Shows the host's burning, frozen, poisoned... enemies on clients. The client's enemy gets the game's own debuff, so the
    /// tint and effects are the real ones; its damage is refused there like any other (<c>EnemyPatch</c>).
    /// </summary>
    internal static class EnemyDebuffMirror
    {
        private static readonly EDebuff[] all =
            [EDebuff.Poison, EDebuff.Freeze, EDebuff.Burn, EDebuff.Stun, EDebuff.Echo, EDebuff.Charm, EDebuff.Bloodmark];

        /// <summary>The host ends it; this only has to outlast that.</summary>
        private const float DURATION_SECONDS = 600f;

        private const int POISON_TICKS = 5;

        private static readonly HashSet<EDebuff> reported = [];

        internal static byte Read(Enemy enemy)
        {
            var debuffs = enemy.debuffs;
            if (debuffs == null || debuffs.Count == 0)
            {
                return 0;
            }

            var flags = 0;
            var left = debuffs.Count;
            foreach (var debuff in all)
            {
                if (debuffs.ContainsKey(debuff))
                {
                    flags |= (int)debuff;
                    Report("host has", debuff);
                    if (--left == 0)
                    {
                        break;
                    }
                }
            }

            return (byte)flags;
        }

        internal static void Apply(Enemy enemy, byte flags)
        {
            var debuffs = enemy.debuffs;
            if (debuffs == null || (flags == 0 && debuffs.Count == 0))
            {
                return;
            }

            foreach (var debuff in all)
            {
                var wanted = (flags & (int)debuff) != 0;
                var has = debuffs.ContainsKey(debuff);
                if (wanted && !has)
                {
                    if (enemy.debuffsToAdd == null || !enemy.debuffsToAdd.ContainsKey(debuff))
                    {
                        enemy.AddDebuff(debuff, new DamageContainer(0f, "Mirrored"), DURATION_SECONDS);
                    }
                }
                else if (!wanted && has)
                {
                    enemy.RemoveDebuff(debuff, false);
                }
                else if (wanted)
                {
                    // The boss bar paints the poison still to come in purple: a little, as on the host, not ten minutes of it.
                    if (debuff == EDebuff.Poison)
                    {
                        debuffs[debuff]._ticksLeft_k__BackingField = POISON_TICKS;
                    }

                    Report("client shows", debuff);
                }
            }
        }

        [System.Diagnostics.Conditional("DEBUG")]
        private static void Report(string what, EDebuff debuff)
        {
            if (reported.Add(debuff))
            {
                Plugin.Log.LogInfo($"[debuff] {what} {debuff}.");
            }
        }
    }
}
