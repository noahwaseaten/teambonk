using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Inventory__Items__Pickups;
using Assets.Scripts.Inventory__Items__Pickups.GoldAndMoney;
using Assets.Scripts.Inventory__Items__Pickups.Interactables;
using Assets.Scripts.Managers;
using Assets.Scripts.UI.InGame.Rewards;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Common;
using TeamBonk.Common.Messages;
using TeamBonk.Common.Messages.GameNetworkMessages;
using TeamBonk.Common.Net;
using TeamBonk.Extensions;
using TeamBonk.Services;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// Back into a run that goes on, after a crash. To the game of whoever comes back it is a stage that took very long to load: the host
    /// sends what it told the team in the meantime (<see cref="RunLog"/>). Until then nobody in the team knows of them, so nobody waits.
    /// Their build comes from their own computer (<see cref="OwnRunFile"/>).
    /// </summary>
    internal static class RunReturn
    {
        /// <summary>They stand in the middle of it, and choose for every level they missed.</summary>
        private const float ProtectedSeconds = 10f;

        private const string Notice = "return";

        private static readonly Lazy<INetTransport> transport = new(Plugin.Services.GetRequiredService<INetTransport>);
        private static readonly Lazy<IPlayerManagerService> players = new(Plugin.Services.GetRequiredService<IPlayerManagerService>);
        private static readonly Lazy<ISynchronizationService> session = new(Plugin.Services.GetRequiredService<ISynchronizationService>);
        private static readonly Lazy<IEndlessRunService> endless = new(Plugin.Services.GetRequiredService<IEndlessRunService>);

        // ---------------------------------------------------------------- host

        private static readonly RunLog log = new();
        private static RunStarted started;
        private static int visit;

        /// <summary>Connected, but not on the map yet.</summary>
        private static readonly Dictionary<uint, string> waiting = [];

        /// <summary>As whom they played, for when they come back.</summary>
        private static readonly Dictionary<uint, (uint Character, string Skin, uint Hat, UnlockSet Unlocks)> looks = [];

        /// <summary>Their build is on its way to the others again; it is no news.</summary>
        private static readonly Dictionary<uint, float> justBack = [];

        /// <summary>Host: the team's messages are not for them yet.</summary>
        internal static bool IsWaiting(uint id) => waiting.ContainsKey(id);

        internal static bool IsJustBack(uint id) => justBack.TryGetValue(id, out var until) && Time.unscaledTime < until;

        /// <summary>Host: everything that is said to the whole team.</summary>
        internal static void Note(IGameNetworkMessage message)
        {
            if (message is RunStarted run)
            {
                Reset();
                started = run;
            }

            if (started != null)
            {
                log.Note(message, WhatIsLeftOf);
            }
        }

        /// <summary>Host: the team leaves the stage.</summary>
        internal static void OnStageLeft()
        {
            visit++;
            log.NewStage();
        }

        /// <summary>Host: whoever waits for the next stage waits for nothing.</summary>
        internal static void OnRunOver()
        {
            foreach (var id in waiting.Keys.ToList())
            {
                transport.Value.SendToClient(id, new RunResumed { Visit = RunResumed.IsOver });
            }
        }

        internal static void Reset()
        {
            OnRunOver();
            log.Clear();
            looks.Clear();
            waiting.Clear();
            justBack.Clear();
            started = null;
            IsReturning = GoesToLobby && !isOver;
            GoesToLobby = isOver = false;
            resume = null;
            OwnRunFile.Forget();
        }

        private static RunLog.Use WhatIsLeftOf(InteractableUsed used)
        {
            var thing = Plugin.Services.GetRequiredService<ISpawnedObjectManagerService>().GetSpawnedObject(used.NetplayId);
            if (thing == null)
            {
                return RunLog.Use.Gone;
            }

            return Has<InteractableShadyGuy>() || Has<InteractableMicrowave>() ? RunLog.Use.Personal
                : Has<InteractableBossSpawner>() || Has<InteractableSkeletonKingStatue>() || Has<InteractableDesertGrave>()
                    || Has<InteractableCoffin>() || Has<InteractableCrypt>() || Has<InteractableBoombox>() ? RunLog.Use.Changed
                : RunLog.Use.Gone;

            bool Has<T>() where T : Component => thing.GetComponentInChildren<T>() != null;
        }

        /// <summary>Host: a player's connection is given up.</summary>
        /// <returns>False if the team had not heard of them yet.</returns>
        internal static bool OnLeft(uint id)
        {
            log.Forget(id);
            if (players.Value.GetPlayer(id) is { } player)
            {
                looks[id] = (player.Character, player.Skin, player.Hat, player.Unlocks);
            }

            return !waiting.Remove(id);
        }

        internal static void OnReturned(uint id, string name)
        {
            waiting[id] = name;
            Plugin.Log.LogInfo($"[return] {id} wants back into the run.");
            Invite(id);
        }

        /// <summary>A big boss is a scene of its own with a fight that is under way.</summary>
        private static bool CanLetIn => started != null && session.Value.HasNetplaySessionStarted() && !MapController.isFinalBossStage;

        /// <summary>Host: a stage has begun.</summary>
        internal static void OnStageStarted()
        {
            foreach (var id in waiting.Keys.ToList())
            {
                Invite(id);
            }
        }

        private static void Invite(uint id)
        {
            if (!CanLetIn || !looks.TryGetValue(id, out var look))
            {
                transport.Value.SendToClient(id, new RunResumed { Visit = session.Value.HasRunEnded() ? RunResumed.IsOver : RunResumed.NotNow });
                return;
            }

            transport.Value.SendToClient(id, Plugin.Services.GetRequiredService<ILobbySettingsService>().Current);
            transport.Value.SendToClient(id, Plugin.Services.GetRequiredService<ILobbySettingsService>().Extras);
            TellWhoIsHere(id);
            var config = MapController.runConfig;
            transport.Value.SendToClient(id, new RunResumed
            {
                Run = new RunStarted
                {
                    MapData = (int)MapController.currentMap.eMap,
                    StageData = (endless.Value.Active ? MapController.currentStage : config.stageData).name,
                    MapTierIndex = started.MapTierIndex,
                    MusicTrackIndex = started.MusicTrackIndex,
                    ChallengeName = started.ChallengeName,
                    Seed = players.Value.GetSeed(),
                },
                Stage = MapController.index,
                Visit = visit,
                Character = look.Character,
                Skin = look.Skin,
                Transitions = endless.Value.Transitions,
                Room = (int)endless.Value.CurrentRoom,
                NextRoom = (int)endless.Value.NextRoom,
                Loops = endless.Value.CompletedLoops,
            });
        }

        private static void TellWhoIsHere(uint id)
        {
            var team = players.Value.GetAllPlayers().Where(p => p.ConnectionId != id).ToList();
            transport.Value.SendToClient(id, new LobbyRoster { Entries = team.Select(p => new LobbyRosterEntry { ConnectionId = p.ConnectionId, Name = p.Name }).ToList() });
            foreach (var other in team)
            {
                transport.Value.SendToClient(id, new SelectedCharacter { ConnectionId = other.ConnectionId, Character = other.Character, Skin = other.Skin, Unlocks = other.Unlocks });
            }
        }

        /// <summary>Host: their map has loaded.</summary>
        internal static void OnReceived(BackInRun back)
        {
            var id = back.PlayerId;
            if (!waiting.TryGetValue(id, out var name) || !looks.TryGetValue(id, out var look))
            {
                return;
            }

            if (!CanLetIn || back.Visit != visit)
            {
                Invite(id); // the team has moved on in the meantime
                return;
            }

            players.Value.AddPlayer(id, isHost: false, isSelf: false, name);
            var player = players.Value.GetPlayer(id);
            (player.Character, player.Skin, player.Hat, player.Unlocks) = look;
            players.Value.UpdatePlayer(player);
            justBack[id] = Time.unscaledTime + ProtectedSeconds;

            // The others first, so that they know who is meant by everything that follows.
            transport.Value.SendToAllClients(new LobbyRoster
            {
                Entries = players.Value.GetAllPlayers().Select(p => new LobbyRosterEntry { ConnectionId = p.ConnectionId, Name = p.Name }).ToList(),
            }, NetDelivery.ReliableOrdered);
            transport.Value.SendToAllClients(new SelectedCharacter { ConnectionId = id, Character = look.Character, Skin = look.Skin, Unlocks = look.Unlocks }, NetDelivery.ReliableOrdered);
            transport.Value.SendToAllClients(new PlayerBack { ConnectionId = id }, NetDelivery.ReliableOrdered);
            session.Value.ShowReturned(id);

            TellWhoIsHere(id);
            var told = 0;
            foreach (var message in log.Builds.Where(m => OwnerOf(m) != id).Concat(log.Stage).Select(AsItIsNow).Where(m => m != null))
            {
                transport.Value.SendToClient(id, message);
                told++;
            }

            // If the team is choosing right now, nobody waits for this player: they get the same choice on their own time.
            var choices = Plugin.Services.GetRequiredService<IEncounterService>();
            choices.EnsureSession();
            if (Patches.EncounterWindowPatches.IsInRound)
            {
                choices.AddClosedEncounterForPlayer(id);
            }

            var inventory = GameManager.Instance.player.inventory;
            var altar = Plugin.Services.GetRequiredService<ISpawnedObjectManagerService>().GetSpecific<InteractableBossSpawner>();
            transport.Value.SendToClient(id, new CaughtUp
            {
                Xp = inventory.playerXp.xp,
                Level = inventory.playerXp.level,
                Gold = inventory.goldInt,
                ChestsBought = MoneyUtility.chestsPurchased,
                IsPortalOpen = altar != null && altar.portal != null && altar.portal.activeSelf,
                ChoiceSession = choices.SessionId,
                ChoiceRound = choices.RoundId,
                Counters = Counters(),
            });
            waiting.Remove(id);
            Plugin.Log.LogInfo($"[return] {id} is back in the run, told of {told} things.");
        }

        private static Dictionary<string, (int, int)> Counters()
        {
            var counters = new Dictionary<string, (int, int)>();
            foreach (var entry in InteractablesStatus.interactablesByName)
            {
                if (!DesyncDetectorService.IsPerPlayerCounter(entry.Key))
                {
                    counters[entry.Key] = (entry.Value.numTotal, entry.Value.numUsed);
                }
            }

            return counters;
        }

        private static uint OwnerOf(IGameNetworkMessage message) => message switch
        {
            WeaponAdded m => m.OwnerId,
            TomeAdded m => m.OwnerId,
            ItemAdded m => m.OwnerId,
            WeaponToggled m => m.OwnerId,
            HatChanged m => m.OwnerId,
            PlayerStatsChanged m => m.OwnerId,
            _ => 0,
        };

        /// <summary>Enemies have moved since. Null if this one is not there any more.</summary>
        private static IGameNetworkMessage AsItIsNow(IGameNetworkMessage message)
        {
            if (message is not SpawnedEnemy enemy)
            {
                return message;
            }

            var body = Plugin.Services.GetRequiredService<IEnemyManagerService>().GetEnemyById(enemy.Id);
            return body == null || body.IsDead() ? null : new SpawnedEnemy
            {
                Id = enemy.Id,
                Name = enemy.Name,
                ShouldForce = true, // however many there are
                Flag = enemy.Flag,
                Position = body.transform.position.ToNumericsVector3(),
                Wave = enemy.Wave,
                CanBeElite = enemy.CanBeElite,
                TargetId = enemy.TargetId,
                Hp = body.maxHp,
                ExtraSizeMultiplier = enemy.ExtraSizeMultiplier,
            };
        }

        // ---------------------------------------------------------------- the player who comes back

        /// <summary>From the host's word that there is a run to come back to, until everything is as it was.</summary>
        internal static bool IsReturning { get; private set; }

        private static RunResumed resume;
        private static bool isOver;

        /// <summary>Out of the run, but not out of the team.</summary>
        internal static bool GoesToLobby { get; private set; }

        internal static bool IsLoading => IsReturning && resume != null;

        /// <summary>In the lobby: the host lets nobody in at the moment.</summary>
        internal static bool HasToWait => IsReturning && resume == null && !session.Value.HasNetplaySessionStarted();

        internal static void OnReceived(RunResumed message)
        {
            IsReturning = true;
            if (message.Visit < 0)
            {
                isOver = message.Visit == RunResumed.IsOver;
                Plugin.Log.LogInfo(isOver ? "[return] That run is over." : "[return] The team is between stages or at a big boss; waiting for the next one.");
                if (isOver)
                {
                    OwnRunFile.Delete();
                }

                if (session.Value.IsInLobby)
                {
                    IsReturning = !isOver;
                    isOver = false;
                }
                else
                {
                    GoesToLobby = true; // the team has left the map that this player has just loaded, or is still loading
                    if (session.Value.HasNetplaySessionStarted())
                    {
                        Plugin.GoToMainMenu();
                    }
                }

                return;
            }

            Plugin.Log.LogInfo($"[return] Back to stage {message.Stage}, visit {message.Visit}.");
            resume = message;
            CharacterMenu.selectedCharacter = (ECharacter)message.Character;
            Skins.ChooseAgain((ECharacter)message.Character, message.Skin);
            session.Value.ResumeRun(message.Run);
        }

        /// <summary>One that starts for everybody is nothing to come back to.</summary>
        internal static void OnRunStarting(RunStarted run)
        {
            if (run != resume?.Run)
            {
                IsReturning = false;
                resume = null;
            }
        }

        /// <summary>The game is about to load the first stage of a run, and goes one further than this.</summary>
        internal static void BeforeFirstStage()
        {
            if (IsReturning && resume != null)
            {
                MapController.index = resume.Stage - 1;
            }
        }

        internal static void AfterRunStart()
        {
            if (IsReturning && resume != null && endless.Value.Active)
            {
                endless.Value.Resume(resume.Transitions, (EndlessRoom)resume.Room, (EndlessRoom)resume.NextRoom, resume.Loops);
            }
        }

        /// <summary>The stage stands, without anything on it.</summary>
        internal static void OnMapLoaded()
        {
            if (GoesToLobby)
            {
                Plugin.GoToMainMenu();
            }
            else if (resume != null)
            {
                Protection.Restart(ProtectedSeconds);
                transport.Value.SendToHost(new BackInRun { Visit = resume.Visit }, NetDelivery.ReliableOrdered);
            }
        }

        internal static void OnReceived(CaughtUp now)
        {
            if (!IsReturning)
            {
                return;
            }

            resume = null;
            if (now.ChoiceRound > 0)
            {
                Plugin.Services.GetRequiredService<IEncounterService>().TryApplyRelease(now.ChoiceSession, now.ChoiceRound - 1);
            }

            CoroutineRunner.Instance.Run(CatchUp(now));
        }

        /// <summary>The others: a teammate is there again.</summary>
        internal static void OnReceived(PlayerBack back)
        {
            justBack[back.ConnectionId] = Time.unscaledTime + ProtectedSeconds;
            session.Value.ShowReturned(back.ConnectionId);
        }

        private static IEnumerator CatchUp(CaughtUp now)
        {
            yield return null; // the avatars of the others are there now

            var saved = OwnRunFile.Read();
            if (saved != null && saved.Seed != players.Value.GetSeed())
            {
                saved = null;
            }

            var inventory = GameManager.Instance.player.inventory;
            var isShared = Plugin.Instance.Mode.EnabledSharedExperience ?? false;
            Protection.Restart(ProtectedSeconds);
            StandNextToSomebody();
            if (saved != null)
            {
                try
                {
                    OwnRunFile.Restore(saved, inventory);
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogError($"[return] Not everything of the build is back: {ex}");
                }
            }

            using (Plugin.SuppressOutbound())
            {
                var gold = isShared ? now.Gold : saved?.Gold ?? 0;
                inventory.ChangeGold(gold - inventory.goldInt);
                for (var i = MoneyUtility.chestsPurchased; i < Math.Min(now.ChestsBought, 1000); i++)
                {
                    MoneyUtility.IncreaseChestPrice();
                }

                // The team's XP has already reached this player while the map was loading.
                UiManager.Instance.encounterWindows.rewardQueue = new Il2CppSystem.Collections.Generic.Queue<EEncounter>();

                // The game then hands out every level up between the two.
                var xp = inventory.playerXp;
                xp.level = saved?.Level ?? 0;
                xp.xp = Math.Max(xp.xp, Math.Max(saved?.Xp ?? 0, isShared ? now.Xp : 0));
                Plugin.Log.LogDebug($"[return] Own level {saved?.Level}, xp {saved?.Xp}, still to choose {string.Join(",", saved?.Pending ?? [])}; the team's level {now.Level}, xp {now.Xp}; here level {xp.level}, xp {xp.xp}.");
                // The window counts for itself and starts at 0 on a new map: the next level up would hand out all of them again.
                Plugin.Log.LogDebug($"[return] The window was at level {UiManager.Instance.encounterWindows.currentLevel}.");
                UiManager.Instance.encounterWindows.currentLevel = xp.level;
                xp.AddXp(0);
                Plugin.Log.LogDebug($"[return] Then level {xp.level}, {UiManager.Instance.encounterWindows.rewardQueue.Count} to choose.");
            }

            IsReturning = false; // from here on this build is saved again
            Patches.EncounterWindowPatches.OweEverything(); // on their own time, the team goes on
            saved?.Pending.ForEach(p => Patches.EncounterWindowPatches.Owe((EEncounter)p));

            var health = inventory.playerHealth;
            health.hp = Mathf.Clamp(saved?.Hp ?? health.maxHp, health.maxHp / 2, health.maxHp);
            PlayerHealth.A_MaxValuesChanged?.Invoke(health);
            Plugin.Log.LogInfo($"[return] Everything is back: level {inventory.playerXp.level}, {inventory.goldInt} gold, {saved?.Build.Count ?? 0} upgrades{(saved == null ? " (nothing was saved here)" : "")}: {OwnRunFile.Describe(inventory)}.");
            Plugin.StartNotification(("TeamBonk", "BackInRun"), ("TeamBonk", "BackInRun_Description"), []);

#if DEBUG
            Scripts.Bot.OwnShot.Take($"back-visit{visit}");
#endif

            // What is used up was not sent, but the game's list still counts it. The things themselves take a moment to appear.
            yield return new WaitForSeconds(3f);
#if DEBUG
            Scripts.Bot.OwnShot.Take($"back-soon{Time.frameCount}");
#endif
            foreach (var (name, (total, used)) in now.Counters)
            {
                if (!InteractablesStatus.interactablesByName.ContainsKey(name))
                {
                    InteractablesStatus.OnInteractableSpawn(name);
                }

                if (InteractablesStatus.interactablesByName.TryGetValue(name, out var counter))
                {
                    (counter.numTotal, counter.numUsed) = (total, Math.Max(counter.numUsed, used));
                }
            }

            for (var wait = 0f; now.IsPortalOpen && wait < 15f; wait += 0.5f)
            {
                yield return new WaitForSeconds(0.5f);
                var altar = Plugin.Services.GetRequiredService<ISpawnedObjectManagerService>().GetSpecific<InteractableBossSpawner>();
                if (altar != null && altar.portal != null)
                {
                    altar.portal.SetActive(true);
                    yield break;
                }
            }
        }

        private static void StandNextToSomebody()
        {
            var friend = players.Value.GetAllSpawnedNetPlayers().FirstOrDefault(p => p != null && p.Model != null && players.Value.GetPlayer(p.ConnectionId)?.Hp > 0);
            if (friend == null)
            {
                return;
            }

            var place = friend.Model.transform.position + Vector3.up * 2f;
            var player = GameManager.Instance.player;
            player.transform.position = place;
            var body = player.playerMovement?.rb;
            if (body != null)
            {
                body.position = place; // or the next physics step puts the player back
                body.velocity = Vector3.zero;
            }
        }

        /// <summary>Every frame of a run, on a guest.</summary>
        internal static void Tick()
        {
            if (!IsReturning && transport.Value.IsHost() == false)
            {
                OwnRunFile.Tick(players.Value.GetSeed(), LastInvite, players.Value.GetHost()?.Name ?? "", Plugin.Services.GetRequiredService<NetTransportService>().Session.Place);
            }
        }

        /// <summary>What this player joined with.</summary>
        internal static string LastInvite = "";
    }
}
