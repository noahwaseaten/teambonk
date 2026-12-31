using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Assets.Scripts.Managers;
using Assets.Scripts.Utility;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Services;

namespace TeamBonk.Helpers
{
    /// <summary>The end screens of the last runs, in a file of the mod's own beside its settings. The game's saves know nothing of it.</summary>
    internal static class PastRuns
    {
        /// <param name="Stage">In Endless how far the team came, else 0.</param>
        internal sealed record Run(DateTime At, string Map, int Tier, int Stage, bool Won, float Seconds, List<TeamStats.Line> Team);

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
            current = new Run(DateTime.Now, config.mapData.GetName(), config.mapTierIndex + 1, endless.Active ? endless.Transitions + 1 : 0, won, MyTime.runTimer, []);
        }

        /// <summary>Again whenever a teammate's last numbers arrive.</summary>
        internal static void Save(IEnumerable<TeamStats.Line> team)
        {
            if (current == null)
            {
                return;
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
                Revives = (int)id, Downs = downs, BestSource = id == 0 ? "Revolver" : "Aura", BestDamage = damage / 2,
            });
            return [Line("Theo", 1, 3, 4_812_400, 6_204, 1), Line("Noa", 0, 2, 3_120_900, 5_377, 2), Line("Mia", 2, 1, 2_904_000, 4_100, 0), Line("A very long name", 3, 4, 1_800_000, 3_000, 4), Line("Sam", 4, 5, 950_000, 2_000, 1), Line("Jo", 5, 6, 400_000, 900, 3)];
        }

        internal static void TestFill()
        {
            var six = TestSix();
            var two = six.Take(2).ToList();
            var now = DateTime.Now;
            runs =
            [
                new(now, "Forest", 2, 0, true, 1_934, two), new(now.AddHours(-2), "Desert", 1, 0, false, 1_121, two), new(now.AddDays(-1), "Forest", 1, 9, false, 4_310, six),
                .. Enumerable.Range(2, 7).Select(i => new Run(now.AddDays(-i), "Forest", 1, 0, i % 3 == 0, 1_500 + (i * 37), two)),
            ];
        }
#endif
    }
}
