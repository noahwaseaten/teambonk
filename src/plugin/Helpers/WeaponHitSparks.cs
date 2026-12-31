using Assets.Scripts.Inventory__Items__Pickups.Weapons.Attacks;
using TeamBonk.Common.Messages.GameNetworkMessages;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using System.Collections.Generic;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// OB-60: weapon hit sparks come from the host. All go through <c>EnemyHitEffect(EWeapon)</c> (0x1804FC150)
    /// to the string overload (0x1804FBE40), which takes a pooled hit from <c>PoolManager.GetProjectileHit</c> (0x18040A700),
    /// keyed by source; the prefab only seeds a new pool.
    /// A client refuses its own sparks except inside an attack its owner runs locally. Main thread only.
    /// </summary>
    internal static class WeaponHitSparks
    {
        /// <summary>Entries per message: about 12 B each, so one batch fits into one packet and may get lost.</summary>
        private const int MAX_ENTRIES = 60;
        /// <summary>Per tick. Nobody can tell more sparks apart, and in a huge volley they took the line from everything else.</summary>
        private const int MAX_MESSAGES = 1;
        private static int sentThisTick;

        private static readonly INetTransport transport = Plugin.Services.GetService<INetTransport>();

        private static readonly EnemyHitEffects pending = new();
        private static readonly Dictionary<EWeapon, GameObject> prefabHits = new();

        private static bool replaying;
        private static int ownerRunDepth;

        private static int hostQueued;
        private static int drawn;
        private static int refusedLocal;
        private static int keptOwnerRun;
        private static float nextLogTime;

        internal static bool IsReplaying => replaying;

        internal static void EnterOwnerRun() => ownerRunDepth++;

        internal static void ExitOwnerRun()
        {
            if (ownerRunDepth > 0)
            {
                ownerRunDepth--;
            }
        }

        /// <summary><paramref name="ownerRun"/>: the local player's own Aegis or laser, which only this machine draws.</summary>
        internal static bool AllowLocal(out bool ownerRun)
        {
            ownerRun = false;
            if (replaying)
            {
                return true;
            }

            if (ownerRunDepth > 0)
            {
                ownerRun = true;
                Bump(ref keptOwnerRun);
                return true;
            }

            Bump(ref refusedLocal);
            return false;
        }

        internal static void Queue(Vector3 hitPos, Vector3 moveDir, EWeapon weapon, bool withWeaponPrefab, bool useSfx)
        {
            if (sentThisTick >= MAX_MESSAGES)
            {
                return;
            }

            pending.Weapons.Add((short)weapon);
            pending.Flags.Add((byte)((withWeaponPrefab ? EnemyHitEffects.WEAPON_PREFAB : 0) | (useSfx ? EnemyHitEffects.USE_SFX : 0)));
            pending.Positions.Add(Quantizer.Quantize(hitPos.x));
            pending.Positions.Add(Quantizer.Quantize(hitPos.y));
            pending.Positions.Add(Quantizer.Quantize(hitPos.z));
            pending.Directions.Add(ToSByte(moveDir.x));
            pending.Directions.Add(ToSByte(moveDir.y));
            pending.Directions.Add(ToSByte(moveDir.z));
            Bump(ref hostQueued);

            if (pending.Weapons.Count >= MAX_ENTRIES)
            {
                Send();
            }
        }

        /// <summary>Once per tick.</summary>
        internal static void Flush()
        {
            Send();
            sentThisTick = 0;
        }

        private static void Send()
        {
            if (pending.Weapons.Count == 0)
            {
                return;
            }

            transport.SendToAllClients(pending, NetDelivery.Unreliable); // sent again, late sparks would only hold up the enemies
            pending.Clear();
            sentThisTick++;
        }

        internal static void OnReceived(EnemyHitEffects effects)
        {
            var effectManager = EffectManager.Instance;
            if (effectManager == null || !effects.IsWellFormed())
            {
                return;
            }

            replaying = true;
            try
            {
                for (var i = 0; i < effects.Weapons.Count; i++)
                {
                    var weapon = (EWeapon)effects.Weapons[i];
                    var flags = effects.Flags[i];
                    var p = i * 3;
                    var hitPos = new Vector3(
                        Quantizer.Dequantize(effects.Positions[p]),
                        Quantizer.Dequantize(effects.Positions[p + 1]),
                        Quantizer.Dequantize(effects.Positions[p + 2]));
                    if (Plugin.GetDistanceToPlayer(hitPos) == DistanceToPlayer.Far)
                    {
                        continue;
                    }

                    var moveDir = new Vector3(
                        effects.Directions[p] / 127f,
                        effects.Directions[p + 1] / 127f,
                        effects.Directions[p + 2] / 127f);
                    var prefab = (flags & EnemyHitEffects.WEAPON_PREFAB) != 0 ? GetPrefabHit(weapon) : null;

                    effectManager.EnemyHitEffect(hitPos, moveDir, true, weapon, prefab, (flags & EnemyHitEffects.USE_SFX) != 0);
                    Bump(ref drawn);
                }
            }
            finally
            {
                replaying = false;
            }
        }

        internal static void Reset()
        {
            if (hostQueued + drawn + refusedLocal + keptOwnerRun > 0)
            {
                Log();
            }

            pending.Clear();
            prefabHits.Clear();
            replaying = false;
            ownerRunDepth = 0;
            hostQueued = drawn = refusedLocal = keptOwnerRun = 0;
        }

        private static GameObject GetPrefabHit(EWeapon weapon)
        {
            if (prefabHits.TryGetValue(weapon, out var cached))
            {
                return cached;
            }

            GameObject prefab = null;
            var weapons = DataManager.Instance?.weapons;
            if (weapons != null && weapons.TryGetValue(weapon, out var data) && data != null && data.attack != null)
            {
                var attack = data.attack.GetComponent<WeaponAttack>();
                prefab = attack != null ? attack.prefabHit : null;
            }

            prefabHits[weapon] = prefab;
            return prefab;
        }

        private static sbyte ToSByte(float value) => (sbyte)Mathf.Clamp(Mathf.RoundToInt(value * 127f), -127, 127);

        private static void Bump(ref int counter)
        {
            counter++;

            var now = Time.realtimeSinceStartup;
            if (now < nextLogTime)
            {
                return;
            }

            nextLogTime = now + 30f;
            Log();
        }

        private static void Log()
        {
            Plugin.Log.LogDebug(
                $"[hit-fx] session so far: host sent {hostQueued} weapon hit spark(s); drew {drawn} from the host, " +
                $"refused {refusedLocal} local, kept {keptOwnerRun} from own Aegis/laser.");
        }
    }
}
