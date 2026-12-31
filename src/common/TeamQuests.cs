using System;
using System.Collections.Generic;
using System.Linq;
using TeamBonk.Common.Messages.GameNetworkMessages;

namespace TeamBonk.Common
{
    /// <summary>What the team has done in this run up to now. Every computer looks at it for itself.</summary>
    public sealed class RunFacts
    {
        /// <summary>Of everyone who is still here.</summary>
        public IReadOnlyList<PlayerRunStats> Team { get; set; } = Array.Empty<PlayerRunStats>();

        /// <summary>The end screen after a victory, never in Endless.</summary>
        public bool Won { get; set; }

        /// <summary>From 1 to 3.</summary>
        public int Tier { get; set; }

        /// <summary>In Endless how far the team came, else 0.</summary>
        public int EndlessStage { get; set; }

        public bool HasCleanStage { get; set; }

        /// <summary>When the first stage's boss fell, 0 before.</summary>
        public float FirstBossSeconds { get; set; }

        public bool HasCommonWeapon { get; set; }

        /// <summary>Team Bonks in this run.</summary>
        public int Bonks { get; set; }

        /// <summary>One of them with everybody in it.</summary>
        public bool HasFullBonk { get; set; }
    }

    /// <param name="Id">In the player's file. Never change one.</param>
    /// <param name="AddsUp">Counts on from run to run. The others show the best run.</param>
    /// <param name="Silver">1, 2, 4 or 8, the game's own steps from easy to very hard.</param>
    public sealed record TeamQuest(string Id, string Text, int Silver, int Target, bool AddsUp, Func<RunFacts, double> Value);

    public static class TeamQuests
    {
        /// <summary>No quest asks for a run that goes badly.</summary>
        public static readonly IReadOnlyList<TeamQuest> All = new TeamQuest[]
        {
            new("shrines", "Charge 3 shrines side by side in one run", 1, 3, false, r => r.Team.Max(p => p.SharedShrines)),
            new("pointed-chests", "Open 10 chests that a teammate pointed at", 1, 10, true, r => r.Team.Sum(p => p.PointedChests)),
            new("full-bonk", "Land a Team Bonk with everyone in it", 1, 1, false, r => r.HasFullBonk ? 1 : 0),
            new("clean-stage", "Finish a stage without anybody going down", 2, 1, false, r => r.HasCleanStage || IsCleanWin(r) ? 1 : 0),
            new("fast-boss", "Defeat the first boss within 6 minutes", 2, 1, false, r => r.FirstBossSeconds is > 0f and <= 360f ? 1 : 0),
            new("bosses", "Defeat 15 bosses and minibosses together in one run", 2, 15, false, r => r.Team.Sum(p => (double)p.Bosses)),
            new("kills", "Kill 5,000 enemies together in one run", 2, 5_000, false, r => r.Team.Sum(p => (double)p.Kills)),
            new("elites", "Kill 400 elites together in one run", 2, 400, false, r => r.Team.Sum(p => (double)p.Elites)),
            new("bonks", "Land 25 Team Bonks", 2, 25, true, r => r.Bonks),
            new("even", "Win a run with less than 10% damage between you", 4, 1, false, r => r.Won && AreEven(r.Team) ? 1 : 0),
            new("own-weapons", "Win a run without a weapon in common", 4, 1, false, r => r.Won && !r.HasCommonWeapon ? 1 : 0),
            new("wins", "Win 5 runs together", 4, 5, true, r => r.Won ? 1 : 0),
            new("tier-2", "Win a run on tier 2 together", 4, 1, false, r => r.Won && r.Tier >= 2 ? 1 : 0),
            new("big-team", "Win a run with four or more of you", 4, 1, false, r => r.Won && r.Team.Count >= 4 ? 1 : 0),
            new("many-kills", "Kill 20,000 enemies together in one run", 4, 20_000, false, r => r.Team.Sum(p => (double)p.Kills)),
            new("clean-win", "Win a run without anybody going down", 4, 1, false, r => IsCleanWin(r) ? 1 : 0),
            new("tier-3", "Win a run on tier 3 together", 8, 1, false, r => r.Won && r.Tier >= 3 ? 1 : 0),
            new("many-wins", "Win 25 runs together", 8, 25, true, r => r.Won ? 1 : 0),
            new("endless", "Reach stage 8 in Endless together", 8, 8, false, r => r.EndlessStage),
        };

        private static bool IsCleanWin(RunFacts run) => run.Won && run.Team.All(p => p.Downs == 0);

        private static bool AreEven(IReadOnlyList<PlayerRunStats> team)
        {
            var total = team.Sum(p => p.Damage);
            return total > 0d && (team.Max(p => p.Damage) - team.Min(p => p.Damage)) / total < 0.1d;
        }
    }

    /// <summary>One player's progress. The properties are what the file holds.</summary>
    public sealed class QuestLog
    {
        public Dictionary<string, int> Progress { get; set; } = new();
        public HashSet<string> Claimed { get; set; } = new();

        private Dictionary<string, int> before = new();

        public int ProgressOf(TeamQuest quest) => Progress.TryGetValue(quest.Id, out var value) ? Math.Clamp(value, 0, quest.Target) : 0;

        public bool IsDone(TeamQuest quest) => ProgressOf(quest) >= quest.Target;

        public bool IsClaimed(TeamQuest quest) => Claimed.Contains(quest.Id);

        public bool CanClaim(TeamQuest quest) => IsDone(quest) && !IsClaimed(quest);

        public void BeginRun() => before = new(Progress);

        /// <summary>Any number of times per run, always with the numbers of the whole run. Gives back what was finished just now.</summary>
        public List<TeamQuest> Update(RunFacts run, out bool hasChanged)
        {
            hasChanged = false;
            var finished = new List<TeamQuest>();
            if (run.Team.Count < 2)
            {
                return finished;
            }

            foreach (var quest in TeamQuests.All)
            {
                var start = quest.AddsUp && before.TryGetValue(quest.Id, out var earlier) ? earlier : 0;
                var value = (int)Math.Clamp(start + quest.Value(run), 0d, quest.Target);
                if (value <= ProgressOf(quest))
                {
                    continue;
                }

                Progress[quest.Id] = value;
                hasChanged = true;
                if (value == quest.Target)
                {
                    finished.Add(quest);
                }
            }

            return finished;
        }

        /// <summary>True once per quest.</summary>
        public bool Claim(TeamQuest quest) => CanClaim(quest) && Claimed.Add(quest.Id);
    }
}
