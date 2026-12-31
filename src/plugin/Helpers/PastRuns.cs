using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Assets.Scripts._Data.Tomes;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Managers;
using Assets.Scripts.Saves___Serialization.Progression.Achievements;
using Assets.Scripts.Utility;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Common.Messages.GameNetworkMessages;
using TeamBonk.Services;

namespace TeamBonk.Helpers
{
    /// <summary>The end screens of the last runs, in a file of the mod's own beside its settings. The game's saves know nothing of it.</summary>
    internal static class PastRuns
    {
        /// <param name="Stage">In Endless how far the team came, else 0.</param>
        /// <param name="Builds">By player. Runs from before 3.0 have none.</param>
        internal sealed record Run(DateTime At, string Map, int Tier, int Stage, bool Won, float Seconds, List<TeamStats.Line> Team, Dictionary<uint, Build> Builds = null);

        internal enum Kind { Weapon, Tome, Item }

        /// <param name="Count">Its level, or how many of an item.</param>
        internal sealed record Thing(Kind Kind, int Id, int Count);

        /// <summary>What the end screen says about a player beside their numbers.</summary>
        internal sealed record Build(List<Thing> Things, PlayerDamage Damage);

        private const int Most = 10;

        private static readonly string path = Path.Combine(BepInEx.Paths.ConfigPath, "TeamBonk.runs.json");
        private static List<Run> runs;
        private static Run current;

        /// <summary>The latest first.</summary>
        internal static IReadOnlyList<Run> All => runs ??= Read();

        /// <summary>The end screen has opened.</summary>
        internal static void Begin(bool won)
        {
            var endless = Plugin.Services.GetRequiredService<IEndlessRunService>();
            var config = MapController.runConfig;
            current = new Run(DateTime.Now, config.mapData.GetName(), config.mapTierIndex + 1, endless.Active ? endless.Transitions + 1 : 0, won, MyTime.runTimer, [], []);
        }

        /// <summary>As things are now, on the end screen.</summary>
        internal static Build BuildOf(TeamStats.Line line)
        {
            var known = current?.Builds?.GetValueOrDefault(line.Stats.PlayerId);
            var inventory = line.IsMe ? GameManager.Instance?.player?.inventory
                : Plugin.Services.GetRequiredService<IPlayerManagerService>().FindPlayerInventory(line.Stats.PlayerId);
            var things = inventory != null ? ThingsOf(inventory) : known is { Things.Count: > 0 } ? known.Things : left.GetValueOrDefault(line.Stats.PlayerId) ?? [];
            return new Build(things, TeamStats.DamageOf(line.Stats.PlayerId) ?? known?.Damage);
        }

        /// <summary>What players who left had with them. Their inventories are gone.</summary>
        private static readonly Dictionary<uint, List<Thing>> left = [];

        internal static void Remember(uint player, PlayerInventory inventory)
        {
            try
            {
                left[player] = ThingsOf(inventory);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[runs] No build of {player}: {ex.Message}"); // the rest of their leaving matters more
            }
        }

        internal static void Forget() => left.Clear();

        private static List<Thing> ThingsOf(PlayerInventory inventory)
        {
            List<Thing> things = [];
            foreach (var weapon in inventory.weaponInventory.weapons.Keys)
            {
                things.Add(new(Kind.Weapon, (int)weapon, inventory.weaponInventory.weapons[weapon].level));
            }

            foreach (var tome in inventory.tomeInventory.tomeLevels.Keys)
            {
                things.Add(new(Kind.Tome, (int)tome, inventory.tomeInventory.tomeLevels[tome]));
            }

            things.AddRange(Scripts.Modal.TeamBuilds.Items(inventory).Select(i => new Thing(Kind.Item, (int)i.Item.eItem, i.Amount)));
            return things;
        }

        /// <summary>Null if this game does not have it, for example because a mod is gone.</summary>
        internal static UnlockableBase Find(Thing thing)
        {
            var data = DataManager.Instance;
            return thing.Kind switch
            {
                Kind.Weapon => data.weapons.ContainsKey((EWeapon)thing.Id) ? data.GetWeapon((EWeapon)thing.Id) : null,
                Kind.Tome => data.tomeData.ContainsKey((ETome)thing.Id) ? data.GetTome((ETome)thing.Id) : null,
                _ => data.itemData.ContainsKey((EItem)thing.Id) ? data.GetItem((EItem)thing.Id) : null,
            };
        }

        /// <summary>Again whenever a teammate's last numbers arrive.</summary>
        internal static void Save(IEnumerable<TeamStats.Line> team)
        {
            if (current == null)
            {
                return;
            }

            foreach (var line in team)
            {
                current.Builds[line.Stats.PlayerId] = BuildOf(line);
            }

            var next = current with { Team = team.ToList() };
            runs = All.Where(r => r.At != next.At).Prepend(next).Take(Most).ToList();
            try
            {
                File.WriteAllText(path + ".new", JsonSerializer.Serialize(runs));
                File.Move(path + ".new", path, true); // never half a file
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[runs] Not saved: {ex.Message}");
            }
        }

        private static List<Run> Read()
        {
            try
            {
                return File.Exists(path) ? JsonSerializer.Deserialize<List<Run>>(File.ReadAllText(path)).Where(r => r?.Team is { Count: > 0 }).ToList() : [];
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[runs] The list of past runs cannot be read and starts again: {ex.Message}");
                return [];
            }
        }

#if DEBUG
        internal static List<TeamStats.Line> TestSix()
        {
            TeamStats.Line Line(string name, uint id, uint character, double damage, int kills, int downs) => new(name, character, id == 0, new()
            {
                PlayerId = id, Damage = damage, Kills = kills, Elites = kills / 40, Bosses = 7, BossDamage = damage / 5, BiggestHit = damage / 300, Crits = kills / 2,
                Revives = (int)id, Downs = downs, BestSource = id == 0 ? "Revolver" : "Aura", BestDamage = damage / 2, DamageTaken = damage / 900,
            });
            return [Line("Theo", 1, 3, 4_812_400, 6_204, 1), Line("Noa", 0, 2, 3_120_900, 5_377, 2), Line("Mia", 2, 1, 2_904_000, 4_100, 0), Line("A very long name", 3, 4, 1_800_000, 3_000, 4), Line("Sam", 4, 5, 950_000, 2_000, 1), Line("Jo", 5, 6, 400_000, 900, 3)];
        }

        internal static void TestFill()
        {
            var six = TestSix();
            var two = six.Take(2).ToList();
            var now = DateTime.Now;
            var builds = six.ToDictionary(l => l.Stats.PlayerId, l => new Build(
                [
                    new(Kind.Weapon, 3, 12), new(Kind.Weapon, 4, 9), new(Kind.Weapon, 1, 7), new(Kind.Weapon, 16, 3), new(Kind.Tome, 0, 14), new(Kind.Tome, 1, 8), new(Kind.Tome, 2, 5),
                    .. Enumerable.Range(3, 12 + ((int)l.Stats.PlayerId * 4)).Select(i => new Thing(Kind.Item, i, 1 + (i % 4))),
                ],
                new PlayerDamage { Sources = ["Revolver", "Aura", "Bone", "Team Bonk", "Burn"], Damage = [2_100_000, 900_000, 410_000, 220_000, 90_000], Levels = [12, 9, 7, 0, 0] }));
            runs =
            [
                new(now, "Forest", 2, 0, true, 1_934, two, builds), new(now.AddHours(-2), "Desert", 1, 0, false, 1_121, two), new(now.AddDays(-1), "Forest", 1, 9, false, 4_310, six, builds),
                .. Enumerable.Range(2, 7).Select(i => new Run(now.AddDays(-i), "Forest", 1, 0, i % 3 == 0, 1_500 + (i * 37), two)),
            ];
        }
#endif
    }
}
