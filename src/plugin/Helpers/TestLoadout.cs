// Debug builds only. See docs/netplay/05-local-testing.md.
#if DEBUG
using Assets.Scripts.Inventory__Items__Pickups.Items;
using TeamBonk.Configuration;
using System;
using System.Collections;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// OB-45: grants test items and weapons through the normal inventory paths so they replicate. Delayed:
    /// a grant at run start reached a client before it had spawned the host's player and was dropped.
    /// </summary>
    internal static class TestLoadout
    {
        private static bool granted;

        private const float GRANT_DELAY_SECONDS = 5f;

        internal static void Reset()
        {
            granted = false;
            spawnedEnemies = false;
        }

        internal static void GrantOnce()
        {
            SpawnTestEnemiesOnce();

            var spec = ModConfig.TestItems?.Value ?? "";
            if (granted || Environment.GetEnvironmentVariable("TB_REJOIN") == "1" || (string.IsNullOrWhiteSpace(spec) && string.IsNullOrWhiteSpace(ModConfig.TestWeapons?.Value)))
            {
                return;
            }

            granted = true;
            CoroutineRunner.Instance.Run(GrantAfterPeersSpawn(spec));
        }

        private static bool spawnedEnemies;

        /// <summary>Host: uses the summoner overload of <c>SpawnEnemy</c>, the one both caps apply to.</summary>
        private static void SpawnTestEnemiesOnce()
        {
            var count = ModConfig.TestSpawnEnemies?.Value ?? 0;
            var sync = Plugin.Services.GetService(typeof(Services.ISynchronizationService)) as Services.ISynchronizationService;
            if (spawnedEnemies || count <= 0 || sync?.IsServerMode() != true)
            {
                return;
            }

            spawnedEnemies = true;
            CoroutineRunner.Instance.Run(SpawnTestEnemies(count));
        }

        private static IEnumerator SpawnTestEnemies(int count)
        {
            yield return new UnityEngine.WaitForSecondsRealtime(Environment.GetEnvironmentVariable("TB_CROWD") == "1" ? 12f : 30f);

            var manager = Assets.Scripts.Managers.EnemyManager.Instance;
            var data = DataManager.Instance?.GetEnemyData(Actors.Enemies.EEnemy.Skeleton);
            if (manager == null || data == null)
            {
                Plugin.Log.LogWarning("[enemy-cap] test spawn skipped: no EnemyManager or skeleton data.");
                yield break;
            }

            var spawned = 0;
            var peak = manager.numEnemies;
            for (var i = 0; i < count; i++)
            {
                if (manager.SpawnEnemy(data, 0, false, 0, true) != null)
                {
                    spawned++;
                }

                if (manager.numEnemies > peak)
                {
                    peak = manager.numEnemies;
                }

                if (i % 20 == 19)
                {
                    yield return null;
                }
            }

            Plugin.Log.LogInfo($"[enemy-cap] test spawn: requested {count}, spawned {spawned}, peak alive {peak}, max reported {manager.GetNumMaxEnemies()}.");

            // TB_CROWD=1: new ones for the dead, so that a crowd can be measured for as long as it takes.
            while (Environment.GetEnvironmentVariable("TB_CROWD") == "1" && manager != null)
            {
                for (var i = 0; i < 15 && manager.numEnemies < count; i++)
                {
                    manager.SpawnEnemy(data, 0, false, 0, true);
                }

                yield return new UnityEngine.WaitForSeconds(0.1f);
            }
        }

        private static IEnumerator GrantAfterPeersSpawn(string spec)
        {
            yield return new UnityEngine.WaitForSecondsRealtime(GRANT_DELAY_SECONDS);

            var inventory = GameManager.Instance?.player?.inventory?.itemInventory;
            if (inventory == null)
            {
                Plugin.Log.LogWarning("[test] OB-45: no local item inventory; TestItems and TestWeapons not granted.");
                yield break;
            }

            foreach (var raw in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var name = raw;
                var count = 1;
                var star = raw.IndexOf('*');
                if (star > 0)
                {
                    name = raw[..star].Trim();
                    if (!int.TryParse(raw[(star + 1)..].Trim(), out count) || count < 1)
                    {
                        count = 1;
                    }
                }

                if (!Enum.TryParse(name, true, out EItem item))
                {
                    Plugin.Log.LogWarning($"[test] OB-45: '{name}' is not an item name; skipped.");
                    continue;
                }

                inventory.AddItem(item); // the first alone, the rest with a count: both ways have to reach the others
                if (count > 1)
                {
                    inventory.AddItem(item, count - 1);
                }

                Plugin.Log.LogInfo($"[test] OB-45: granted {item} x{count}.");
            }

            GrantWeapons();
        }

        private static void GrantWeapons()
        {
            var spec = ModConfig.TestWeapons?.Value;
            var weapons = GameManager.Instance?.player?.inventory?.weaponInventory;
            if (string.IsNullOrWhiteSpace(spec) || weapons == null)
            {
                return;
            }

            foreach (var entry in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var name = entry.Split('*')[0];
                var level = entry.Contains('*') && int.TryParse(entry.Split('*')[1], out var wanted) ? wanted : 1;
                if (!Enum.TryParse(name, true, out EWeapon weapon)
                    || DataManager.Instance == null
                    || !DataManager.Instance.weapons.TryGetValue(weapon, out var data))
                {
                    Plugin.Log.LogWarning($"[test] '{name}' is not a weapon name; skipped.");
                    continue;
                }

                if (!weapons.weapons.ContainsKey(weapon))
                {
                    weapons.AddWeapon(data, new Il2CppSystem.Collections.Generic.List<Assets.Scripts.Inventory__Items__Pickups.Stats.StatModifier>());
                }

                for (var i = 1; i < level; i++)
                {
                    weapons.AddWeapon(data, data.GetUpgradeOffer(default));
                }

                Plugin.Log.LogInfo($"[test] granted weapon {weapon}, level {level}.");
            }
        }
    }
}
#endif
