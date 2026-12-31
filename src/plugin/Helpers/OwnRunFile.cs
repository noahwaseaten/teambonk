using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Assets.Scripts._Data.Tomes;
using Assets.Scripts.Inventory__Items__Pickups;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Inventory__Items__Pickups.Stats;
using Assets.Scripts.Managers;
using Assets.Scripts.Menu.Shop;
using Assets.Scripts.Saves___Serialization.Progression.Stats;
using Assets.Scripts.Utility;
using MemoryPack;
using TeamBonk.Common;
using TeamBonk.Common.Messages;
using TeamBonk.Common.Messages.GameNetworkMessages;
using TeamBonk.Common.Models;
using UnityEngine;
using ModifierList = Il2CppSystem.Collections.Generic.List<Assets.Scripts.Inventory__Items__Pickups.Stats.StatModifier>;
using RunStats = Assets.Scripts.Saves___Serialization.Progression.Stats.RunStats;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// A guest's own build, in a file of the mod's own beside its settings, so that a crash does not cost it.
    /// The game's saves know nothing of it.
    /// </summary>
    internal static class OwnRunFile
    {
        private const float SaveSeconds = 4f;

        /// <summary>Nobody is still in the run they were in yesterday.</summary>
        private static readonly TimeSpan GoodFor = TimeSpan.FromHours(3);

        private static readonly string path = Path.Combine(BepInEx.Paths.ConfigPath, "TeamBonk.ownrun.bin");
        private static readonly RunLog log = new();
        private static float nextSave;
#if DEBUG
        private static string last;
#endif

        /// <summary>What this guest tells the host about their build.</summary>
        internal static void Note(IGameNetworkMessage message)
        {
            if (message is WeaponAdded or TomeAdded or WeaponToggled or ItemAdded or ItemRemoved)
            {
                log.Note(message, _ => RunLog.Use.Personal);
            }
        }

        internal static void Forget() => log.Clear();

        /// <summary>The run is over, or the player has left it on purpose.</summary>
        internal static void Delete()
        {
            Forget();
            try
            {
                File.Delete(path);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[return] The saved run stays: {ex.Message}");
            }
        }

        internal static bool Exists => File.Exists(path) && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < GoodFor;

        internal static OwnRun Read()
        {
            try
            {
                if (File.Exists(path) && MemoryPackSerializer.Deserialize<OwnRun>(File.ReadAllBytes(path)) is { } saved && DateTime.UtcNow - saved.At < GoodFor)
                {
                    return saved;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[return] The saved run cannot be read: {ex.Message}");
            }

            return null;
        }

        /// <summary>Every frame of a run, on a guest.</summary>
        internal static void Tick(int seed, string invite, string hostName, ulong place)
        {
            if (Time.unscaledTime < nextSave)
            {
                return;
            }

            nextSave = Time.unscaledTime + SaveSeconds;
            try
            {
                var inventory = GameManager.Instance.player.inventory;
                var run = Of(inventory);
                (run.Seed, run.At, run.Invite, run.HostName, run.Place) = (seed, DateTime.UtcNow, invite, hostName, place);
                var bytes = MemoryPackSerializer.Serialize(run);
#if DEBUG
                var now = $"{Describe(inventory)}; {run.Build.Count} saved, level {run.Level}, to choose {string.Join(",", run.Pending)}";
                if (now != last)
                {
                    last = now;
                    Plugin.Log.LogInfo($"[return] Saved: {now}.");
                }
#endif

                // Written elsewhere first: the game may crash in the middle of this too.
                System.Threading.Tasks.Task.Run(() =>
                {
                    try
                    {
                        File.WriteAllBytes(path + ".new", bytes);
                        File.Move(path + ".new", path, overwrite: true);
                    }
                    catch (IOException)
                    {
                        // The next one is a few seconds away.
                    }
                });
            }
            catch (Exception ex)
            {
                nextSave = Time.unscaledTime + 60f;
                Plugin.Log.LogWarning($"[return] Could not save this build: {ex}");
            }
        }

        /// <summary>For the log.</summary>
        internal static string Describe(PlayerInventory inventory)
        {
            var parts = new List<string>();
            foreach (var weapon in inventory.weaponInventory.weapons)
            {
                parts.Add($"{weapon.Key} {weapon.Value.level}");
            }

            foreach (var tome in inventory.tomeInventory.tomeLevels)
            {
                parts.Add($"{tome.Key} tome {tome.Value}");
            }

            foreach (var item in inventory.itemInventory.items)
            {
                parts.Add($"{item.Key} x{inventory.itemInventory.GetAmount(item.Key)}");
            }

            return string.Join(", ", parts);
        }

        private static OwnRun Of(PlayerInventory inventory)
        {
            var run = new OwnRun
            {
                Build = log.Builds.Where(b => b is not PlayerStatsChanged).ToList(),
                Pending = Patches.EncounterWindowPatches.Pending(),
                Level = inventory.playerXp.level,
                Xp = inventory.playerXp.xp,
                Gold = inventory.goldInt,
                Hp = inventory.playerHealth.hp,
                Banishes = inventory.banishes,
                Refreshes = inventory.refreshes,
                Skips = inventory.skips,
                Numbers = TeamStats.Mine(),
                DamageTaken = TeamStats.DamageTaken,
            };

            foreach (var entry in inventory.statInventory.permanentChanges)
            {
                foreach (var modifier in entry.Value)
                {
                    run.Permanent.Add(ToModel(modifier));
                }
            }

            foreach (var entry in inventory.statInventory.movingStats)
            {
                run.Moving[entry.Key] = ToModel(entry.Value);
            }

            foreach (var entry in inventory.itemInventory.items)
            {
                run.Items[(int)entry.Key] = ModifiersOf(entry.Value?.statModifiers);
            }

            run.Passive = ModifiersOf(inventory.passiveAbility?.statModifiers);
            foreach (var entry in RunStats.stats)
            {
                run.Counters[entry.Key] = entry.Value;
            }

            foreach (var entry in RunStats.damageSources)
            {
                run.Damage[entry.Key] = entry.Value?.damage ?? 0f;
            }

            return run;
        }

        private static List<StatModifierModel> ModifiersOf(Il2CppSystem.Collections.Generic.Dictionary<EStat, StatModifiersContainer> of)
        {
            var models = new List<StatModifierModel>();
            if (of != null)
            {
                foreach (var stat in of)
                {
                    foreach (var kind in stat.Value.statContainers)
                    {
                        models.Add(ToModel(kind.Value));
                    }
                }
            }

            return models;
        }

        private static StatModifierModel ToModel(StatModifier modifier) => new()
        {
            StatType = (int)modifier.stat, Value = modifier.modification, ModificationType = (int)modifier.modifyType,
        };

        private static StatModifier ToModifier(StatModifierModel model) => new()
        {
            stat = (EStat)model.StatType, modification = model.Value, modifyType = (EStatModifyType)model.ModificationType,
        };

        /// <summary>Through the game's own ways and not silently: this is also how the team hears of the build again.</summary>
        internal static void Restore(OwnRun run, PlayerInventory inventory)
        {
            foreach (var part in run.Build)
            {
                try
                {
                    Add(part, inventory);
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[return] {part.GetType().Name} could not be given back: {ex.Message}");
                }
            }

            // Last, because some items change these when they are picked up.
            var stats = inventory.statInventory;
            stats.permanentChanges.Clear();
            foreach (var modifier in run.Permanent)
            {
                stats.ChangeStat(ToModifier(modifier), true, 0f, false);
            }

            foreach (var (name, modifier) in run.Moving)
            {
                stats.ChangeMovingStat(name, ToModifier(modifier));
            }

            foreach (var (id, modifiers) in run.Items)
            {
                var item = inventory.itemInventory.GetItem((EItem)id);
                if (item != null)
                {
                    modifiers.ForEach(m => item.SetStat(ToModifier(m)));
                }
            }

            if (inventory.passiveAbility != null)
            {
                run.Passive.ForEach(m => inventory.passiveAbility.SetStat(ToModifier(m)));
            }

            (inventory.banishes, inventory.refreshes, inventory.skips) = (run.Banishes, run.Refreshes, run.Skips);
            foreach (var (name, value) in run.Counters)
            {
                RunStats.stats[name] = value;
            }

            foreach (var (name, damage) in run.Damage)
            {
                RunStats.damageSources[name] = new DamageSource(name, MyTime.time) { damage = damage };
            }

            TeamStats.Restore(run.Numbers, run.DamageTaken);
            inventory.playerStats.ForceUpdateStats();
        }

        private static void Add(IGameNetworkMessage part, PlayerInventory inventory)
        {
            switch (part)
            {
                case WeaponAdded m when DataManager.Instance.weapons.TryGetValue((EWeapon)m.Weapon, out var weapon):
                    inventory.weaponInventory.AddWeapon(weapon, ToList(m.Upgrades));
                    break;
                case WeaponToggled m:
                    inventory.weaponInventory.ToggleWeapon((EWeapon)m.EWeapon, m.Enabled);
                    break;
                case TomeAdded m when DataManager.Instance.tomeData.TryGetValue((ETome)m.Tome, out var tome):
                    inventory.tomeInventory.AddTome(tome, ToList(m.Upgrades), (ERarity)m.Rarity);
                    break;
                case ItemAdded m:
                    inventory.itemInventory.AddItem((EItem)m.EItem);
                    break;
            }
        }

        private static ModifierList ToList(IEnumerable<StatModifierModel> models)
        {
            var list = new ModifierList();
            foreach (var model in models ?? [])
            {
                list.Add(ToModifier(model));
            }

            return list;
        }
    }
}
