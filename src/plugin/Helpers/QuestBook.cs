using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Assets.Scripts.Inventory__Items__Pickups.Chests;
using Assets.Scripts.Inventory__Items__Pickups.Interactables;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Managers;
using Assets.Scripts.Utility;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Common;
using TeamBonk.Common.Messages.GameNetworkMessages;
using TeamBonk.Configuration;
using TeamBonk.Services;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// The player's progress in the team quests, in a file of the mod's own beside its settings. The game's save only gets the silver, and
    /// only from players who let team runs save at all.
    /// </summary>
    internal static class QuestBook
    {
        private static readonly string path = Path.Combine(BepInEx.Paths.ConfigPath, "TeamBonk.quests.json");

        private static QuestLog log;
        private static bool isUnsaved;

        // This run.
        private static readonly List<TeamQuest> finished = [];
        private static readonly HashSet<int> pointedChests = [];
        private static InteractableBossSpawner arch;
        private static float findArchAt;
        private static int stagesDone, downsBefore;
        private static bool hasCleanStage, isOver, isWon, isOriginal;
        private static float firstBossSeconds;

        private static QuestLog Progress => log ??= Read();

        /// <summary>In the order they were finished.</summary>
        internal static IReadOnlyList<TeamQuest> FinishedThisRun => finished;

        /// <summary>Without it the player's save stays as it is, silver included. The quest waits.</summary>
        internal static bool PaysSilver => ModConfig.SaveProgress.Value;

        /// <summary>Everyone's own choice. What has been done stays in the file.</summary>
        internal static bool IsOn => ModConfig.TeamQuests.Value;

        internal static int ProgressOf(TeamQuest quest) => Progress.ProgressOf(quest);
        internal static bool IsDone(TeamQuest quest) => Progress.IsDone(quest);
        internal static bool CanClaim(TeamQuest quest) => PaysSilver && Progress.CanClaim(quest);
        internal static bool HasUnclaimed => IsOn && TeamQuests.All.Any(CanClaim);

        internal static Texture IconOf(TeamQuest quest) => DataManager.Instance.GetItem(ItemOf(quest)).GetIcon();

        private static EItem ItemOf(TeamQuest quest) => quest.Id switch
        {
            "shrines" => EItem.HolyBook,
            "pointed-chests" => EItem.Key,
            "clean-stage" => EItem.Medkit,
            "fast-boss" => EItem.TimeBracelet,
            "bosses" => EItem.BossBuster,
            "kills" => EItem.Battery,
            "even" => EItem.Mirror,
            "own-weapons" => EItem.Backpack,
            "wins" => EItem.GoldenRing,
            "clean-win" => EItem.GoldenShield,
            "tier-3" => EItem.DemonicSoul,
            "full-bonk" => EItem.Bonker,
            "elites" => EItem.SoulHarvester,
            "bonks" => EItem.Anvil,
            "tier-2" => EItem.DemonicBlood,
            "big-team" => EItem.BeefyRing,
            "many-kills" => EItem.BloodyCleaver,
            "many-wins" => EItem.WizardsHat,
            _ => EItem.GymSauce,
        };

        /// <summary>Written down before it is paid: silver must never come twice.</summary>
        internal static void Claim(TeamQuest quest)
        {
            if (!PaysSilver || !Progress.Claim(quest) || !Save())
            {
                return;
            }

            SaveManager.Instance.progression.AddSilver(quest.Silver);
            SaveManager.Instance.SaveProgression();
            Plugin.Log.LogInfo($"[quests] {quest.Id}: {quest.Silver} silver.");
        }

        /// <summary>The last run is over and no other has begun.</summary>
        internal static void Reset()
        {
            if (isUnsaved)
            {
                Save();
            }

            Progress.BeginRun();
            finished.Clear();
            pointedChests.Clear();
            arch = null;
            findArchAt = 0f;
            stagesDone = downsBefore = 0;
            hasCleanStage = isOver = isWon = isOriginal = false;
            firstBossSeconds = 0f;
        }

        internal static void OnPointed(BaseInteractable thing)
        {
            if (thing.GetComponent<InteractableChest>() != null)
            {
                pointedChests.Add(thing.gameObject.GetInstanceID());
            }
        }

        /// <summary>By the local player.</summary>
        internal static void OnUsed(BaseInteractable thing)
        {
            if (pointedChests.Remove(thing.gameObject.GetInstanceID()))
            {
                TeamStats.PointedChests++;
            }
        }

        internal static void OnStageLeft()
        {
            try
            {
                var downs = Downs();
                hasCleanStage |= downs == downsBefore && Players.GetAllPlayers().All(p => p.Hp > 0);
                downsBefore = downs;
                stagesDone++;
                Update();
                if (isUnsaved)
                {
                    Save();
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[quests] {ex}"); // the next stage matters more
            }
        }

        /// <summary>The end screen has opened.</summary>
        internal static void OnRunOver(bool won)
        {
            isOver = true;
            isWon = won && !Endless.Active;
#if DEBUG
            isWon |= IsTest;
#endif
        }

        /// <summary>Whenever somebody's numbers arrive.</summary>
        internal static void Update()
        {
            try
            {
                // Kept for the end screen: the host's settings are gone before it is, and the whole run would count at once.
                isOriginal |= Plugin.Services.GetRequiredService<ILobbySettingsService>().OriginalGame;
                if (isOriginal || !IsOn)
                {
                    return;
                }

                var here = Players.GetAllPlayers().Select(p => p.ConnectionId).ToHashSet(); // the ranking keeps those who left
                var team = TeamStats.Ranking.Select(l => l.Stats).Where(s => here.Contains(s.PlayerId)).ToList();
                if (team.Count < 2)
                {
                    return;
                }

                NoteFirstBoss();
                var won = isWon && team.All(s => s.IsFinal);
                var done = Progress.Update(new RunFacts
                {
                    Team = team,
                    Won = won,
                    Tier = MapController.runConfig.mapTierIndex + 1,
                    EndlessStage = Endless.Active ? Endless.Transitions + 1 : 0,
                    HasCleanStage = hasCleanStage,
                    FirstBossSeconds = firstBossSeconds,
                    HasCommonWeapon = won && HaveCommonWeapon(team),
                    Bonks = BigBonk.Landed,
                    HasFullBonk = BigBonk.HadEveryone,
                }, out var hasChanged);
                isUnsaved |= hasChanged;
                foreach (var quest in done)
                {
                    Plugin.Log.LogInfo($"[quests] {quest.Id} finished.");
                    finished.Add(quest);
                    if (!isOver) // the end screen lists them
                    {
                        Plugin.StartNotification(("TeamBonk", "TeamQuest"), ("TeamBonk", "TeamQuest_Description"), [quest.Text], item: ItemOf(quest));
                    }
                }

                if (isUnsaved && (isOver || done.Count > 0))
                {
                    Save();
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[quests] {ex}");
            }
        }

        private static IPlayerManagerService Players => Plugin.Services.GetRequiredService<IPlayerManagerService>();
        private static IEndlessRunService Endless => Plugin.Services.GetRequiredService<IEndlessRunService>();

        private static int Downs() => TeamStats.Downs + TeamStats.Ranking.Where(l => !l.IsMe).Sum(l => l.Stats.Downs);

        /// <summary>The way on opens when the stage's last boss falls, on every computer.</summary>
        private static void NoteFirstBoss()
        {
            if (stagesDone > 0 || firstBossSeconds > 0f)
            {
                return;
            }

            if (arch == null && UnityEngine.Time.unscaledTime >= findArchAt)
            {
                findArchAt = UnityEngine.Time.unscaledTime + 10f; // not every map has one, and the search goes through all of it
                arch = UnityEngine.Object.FindObjectOfType<InteractableBossSpawner>();
            }

            if (arch != null && arch.portal != null && arch.portal.activeInHierarchy)
            {
                firstBossSeconds = MyTime.runTimer;
                Plugin.Log.LogInfo($"[quests] first boss after {firstBossSeconds:F0} s.");
            }
        }

        private static bool HaveCommonWeapon(List<PlayerRunStats> team)
        {
            var seen = new HashSet<EWeapon>();
            foreach (var player in team)
            {
                var inventory = Players.IsLocalConnectionId(player.PlayerId) ? GameManager.Instance.GetPlayerInventory() : Players.FindPlayerInventory(player.PlayerId);
                if (inventory == null)
                {
                    return true; // nobody can tell
                }

                foreach (var weapon in inventory.weaponInventory.weapons.Keys)
                {
                    if (!seen.Add(weapon))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool Save()
        {
            try
            {
                File.WriteAllText(path + ".new", JsonSerializer.Serialize(Progress));
                File.Move(path + ".new", path, true); // never half a file
                isUnsaved = false;
                return true;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[quests] Not saved: {ex.Message}");
                return false;
            }
        }

        private static QuestLog Read()
        {
            var read = new QuestLog();
            try
            {
                if (File.Exists(path) && JsonSerializer.Deserialize<QuestLog>(File.ReadAllText(path)) is { Progress: not null, Claimed: not null } saved)
                {
                    read = saved;
                }
            }
            catch (Exception ex)
            {
                // Kept: the next save would write over what may still be repaired by hand.
                Plugin.Log.LogWarning($"[quests] The progress cannot be read and starts again: {ex.Message}");
                try
                {
                    File.Copy(path, path + ".unreadable", true);
                }
                catch (Exception copy)
                {
                    Plugin.Log.LogWarning($"[quests] Not kept: {copy.Message}");
                }
            }

            read.BeginRun();
            return read;
        }

#if DEBUG
        /// <summary>TB_QUESTS=1: every kill counts a thousand times and every end is a victory.</summary>
        internal static readonly bool IsTest = Environment.GetEnvironmentVariable("TB_QUESTS") == "1";

        internal static void TestFill()
        {
            log = new QuestLog
            {
                Progress = new() { ["clean-stage"] = 1, ["shrines"] = 3, ["kills"] = 3_412, ["pointed-chests"] = 4, ["endless"] = 5, ["wins"] = 2, ["bosses"] = 15 },
                Claimed = ["shrines"],
            };
        }
#endif
    }
}
