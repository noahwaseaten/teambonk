// Debug-only test tooling. See docs/netplay/05-local-testing.md.
#if DEBUG
using System.Linq;
using Assets.Scripts._Data.MapsAndStages;
using Assets.Scripts.Actors.Player;
using Assets.Scripts.Inventory__Items__Pickups.Interactables;
using TeamBonk.Configuration;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>Auto-host: uses the same paths as a player's clicks and keys, so the session replicates as by hand.</summary>
    public partial class BotController
    {
        private static bool IsAutoHost => ModConfig.AutoHost.Value;

        /// <summary>A wander point this far from the host's current position, re-picked on arrival.</summary>
        private const float WANDER_MIN_DISTANCE = 12f;
        private const float WANDER_MAX_DISTANCE = 30f;

        /// <summary>A wander point not reached in this time is abandoned for a new one.</summary>
        private const float WANDER_POINT_SECONDS = 10f;

        /// <summary>Seconds without getting closer before a new point is picked, ahead of the bot's stuck teleport.</summary>
        private const float WANDER_STALL_SECONDS = 3f;

        private float nextStartRequestTime;
        private float nextMapConfirmTime;
        private Vector3? wanderPoint;
        private float wanderPointTime;
        private float stageStartTime = -1f;
        private int stagesAdvanced;
        private BaseInteractable leavingThrough;
        private float nextPortalPress;
        private bool summonedBoss;
        private bool loggedNoPortal;
        private bool mapChosen;
        private int mapSelectTries;

        private void ResetAutoHost()
        {
            mapChosen = false;
            mapSelectTries = 0;
            wanderPoint = null;
            stageStartTime = -1f;
            stagesAdvanced = 0;
            leavingThrough = null;
            nextPortalPress = 0f;
            summonedBoss = false;
            loggedNoPortal = false;
        }

        /// <summary>Between stages: the next stage's clock starts when the host has a player again.</summary>
        private void OnStageGone()
        {
            if (stageStartTime >= 0f)
            {
                stagesAdvanced++;
            }

            wanderPoint = null;
            stageStartTime = -1f;
            leavingThrough = null;
            nextPortalPress = 0f;
            summonedBoss = false;
            loggedNoPortal = false;
        }

        /// <summary>From a settled main menu, opens a lobby. The matchmaker's room code reaches BotMode copies through the room-code file.</summary>
        private void TryHost()
        {
            if (Time.unscaledTime < nextJoinCheckTime)
            {
                return;
            }

            nextJoinCheckTime = Time.unscaledTime + 1f;

            if (WindowManager.activeWindow == null || WindowManager.activeWindow.name != "Menu")
            {
                menuSince = -1f;
                return;
            }

            if (menuSince < 0f)
            {
                menuSince = Time.unscaledTime;
            }

            if (Time.unscaledTime - menuSince < MENU_SETTLE_SECONDS
                || netplaySessionService.IsBusy
                || synchronizationService.HasNetplaySessionInitialized())
            {
                return;
            }

            var playTogether = Plugin.Instance.PlayTogetherButton;
            if (playTogether == null || Modal.LobbyPanel.Current != null)
            {
                return;
            }

            State = BotState.Joining;
            joinStartTime = Time.unscaledTime;
            wroteInvite = false;
            Plugin.Log.LogInfo($"[bot] hosting a lobby for {ModConfig.AutoHostPlayers.Value} player(s).");
            playTogether.OnClick();
            netplaySessionService.Host();
        }

        private bool wroteInvite;

        /// <summary>Start and the map confirm. True when it acted, so the shared ready and character steps wait.</summary>
        private int exitStep;
        private float exitStepAt;

        /// <summary>Test only (TestLobbyExits): guests go back to the character screen; the host removes the last player, then leaves.</summary>
        private bool TickLobbyExits()
        {
            var panel = Modal.LobbyPanel.Current;
            if (!ModConfig.TestLobbyExits.Value || panel == null)
            {
                return false;
            }

            if (!IsAutoHost)
            {
                if (exitStep == 0 && lobbyViewService.IsLocalPlayerReady && !panel.IsAway)
                {
                    exitStep = 1;
                    Plugin.Log.LogInfo("[bot] exits: choosing a character again.");
                    panel.ChooseCharacter();
                }

                return exitStep > 0;
            }

            var players = playerManagerService.GetAllPlayers().Select(p => p.ConnectionId).ToList();
            if (exitStep == 0 && !panel.IsAway && characterChosen && players.Count >= ModConfig.AutoHostPlayers.Value)
            {
                exitStep = 1;
                exitStepAt = Time.unscaledTime + 15f;
            }
            else if (exitStep == 1 && Time.unscaledTime >= exitStepAt)
            {
                exitStep = 2;
                exitStepAt = Time.unscaledTime + 15f;
                Plugin.Log.LogInfo($"[bot] exits: removing {players.Max()}.");
                panel.TestRemove(players.Max());
            }
            else if (exitStep == 2 && Time.unscaledTime >= exitStepAt)
            {
                exitStep = 3;
                Plugin.Log.LogInfo($"[bot] exits: leaving with {players.Count} players.");
                panel.TestLeave();
            }

            return exitStep > 0;
        }

        private float nextReplyPaste;

        private bool TickHostLobby()
        {
            var now = Time.unscaledTime;

            // With a server configured, wait for the code so the bots join through it.
            if (!wroteInvite && Modal.LobbyPanel.Current != null && lobbyViewService.IsInLobby
                && (ModConfig.ServerAddress.Value.Length > 0 ? lobbyViewService.LobbyCode.Length > 0
                    : ModConfig.InviteServers.Value.Length == 0 || lobbyViewService.Invite.StartsWith("TB-")))
            {
                wroteInvite = true;
                Helpers.BotRoomCodeFile.Write(lobbyViewService.Invite);
                Modal.LobbyPanel.Current.TestClipboardRoundTrip();
            }

            if (wroteInvite && lobbyViewService.Invite.StartsWith("TB-") && Modal.LobbyPanel.Current != null && now >= nextReplyPaste)
            {
                nextReplyPaste = now + 5f;
                Modal.LobbyPanel.Current.TestPasteReply();
            }

            if (Modal.LobbyPanel.Current != null
                && !Modal.LobbyPanel.Current.IsAway
                && lobbyViewService.AreGuestsReady
                && playerManagerService.GetAllPlayers().Count() >= ModConfig.AutoHostPlayers.Value)
            {
                if (TickShowLobbyOptions(now))
                {
                    return true;
                }

                if (now >= nextStartRequestTime)
                {
                    nextStartRequestTime = now + 3f;
                    Plugin.Log.LogInfo("[bot] everyone is ready; choosing the map.");
                    Modal.LobbyPanel.Current.ChooseMap();
                }

                return true;
            }

            // Its confirm stays inactive until every peer is ready (WindowManagerPatches); press until it takes.
            if (WindowManager.activeWindow != null && WindowManager.activeWindow.name == "Maps And Stats")
            {
                var mapSelection = Plugin.Instance.GetMainMenu()?.mapSelectionUi;
                if (!mapChosen && mapSelection != null)
                {
                    mapChosen = TrySelectMap(mapSelection, ++mapSelectTries >= 10);
                    nextMapConfirmTime = now + 2f; // let the selection settle before confirming
                    return true;
                }

                var confirm = mapSelection?.btnConfirm;
                if (confirm != null && confirm.button != null && now >= nextMapConfirmTime)
                {
                    nextMapConfirmTime = now + 2f;
                    if (ModConfig.TestMapTier.Value > 0)
                    {
                        mapSelection.runConfig.mapTierIndex = ModConfig.TestMapTier.Value - 1;
                    }

                    ChallengeScene.Choose(mapSelection.runConfig);
                    confirm.button.onClick.Invoke();
                    Plugin.Log.LogInfo("[bot] confirmed the map.");
                }

                return true;
            }

            return false;
        }

        /// <summary>False to retry while the entries build.</summary>
        private static bool TrySelectMap(MapSelectionUi mapSelection, bool lastTry)
        {
            var wanted = ModConfig.AutoHostMap.Value;
            if (string.IsNullOrWhiteSpace(wanted))
            {
                return true;
            }

            if (!System.Enum.TryParse<EMap>(wanted.Trim(), true, out var map))
            {
                Plugin.Log.LogWarning($"[bot] AutoHostMap '{wanted}' is not a map name; keeping the selected map.");
                return true;
            }

            // Decompiled OnMapSelected (0x180570590) reads the button's MapEntry. Generic GetComponentsInChildren<T>(bool) does not bind under IL2CPP.
            var entries = Helpers.Il2CppFindHelper.RuntimeGetComponentsInChildren<MapEntry>(mapSelection.gameObject, true);
            var seen = new System.Collections.Generic.List<string>();
            foreach (var entry in entries)
            {
                var entryMap = entry != null && entry.mapData != null ? entry.mapData.eMap : EMap.None;
                seen.Add(entryMap.ToString());
                if (entryMap != map)
                {
                    continue;
                }

                var button = entry.buttonScript;
                if (button == null || button.button == null)
                {
                    Plugin.Log.LogWarning($"[bot] map {map} cannot be selected; keeping the selected map.");
                    return true;
                }

                button.canSelect = true; // a test save has hardly any maps

                button.button.onClick.Invoke();
                Plugin.Log.LogInfo($"[bot] selected the {map} map.");
                return true;
            }

            if (lastTry)
            {
                Plugin.Log.LogWarning($"[bot] no {map} entry on the map screen (saw: {(seen.Count == 0 ? "none" : string.Join(", ", seen))}); keeping the selected map.");
            }

            return lastTry;
        }

        private const float SHOW_LOBBY_OPTIONS_SECONDS = 8f;
        private float lobbyOptionsShownAt = -1f;
        private bool lobbyOptionsShown;

        /// <summary>Test only (TestShowLobbyOptions): true while it holds the options view open, so Start waits.</summary>
        private bool TickShowLobbyOptions(float now)
        {
            if (!ModConfig.TestShowLobbyOptions.Value || lobbyOptionsShown)
            {
                return false;
            }

            var panel = Modal.LobbyPanel.Current;
            if (lobbyOptionsShownAt < 0f)
            {
                lobbyOptionsShownAt = now;
                panel.SetOptions(true);
                Plugin.Log.LogInfo($"[bot] showing the lobby options for {SHOW_LOBBY_OPTIONS_SECONDS:F0} s.");
                return true;
            }

            if (now - lobbyOptionsShownAt < SHOW_LOBBY_OPTIONS_SECONDS)
            {
                return true;
            }

            panel.SetOptions(false);
            lobbyOptionsShown = true;
            Plugin.Log.LogInfo("[bot] closed the lobby options.");
            return false;
        }

        /// <summary>In a run: leave through the portal once the stage time is up, otherwise wander and use what is near.</summary>
        private static readonly int extraXp = int.TryParse(System.Environment.GetEnvironmentVariable("TB_XP"), out var xp) ? xp : 0;
        private float nextExtraXp;
        /// <summary>TB_REVIVEUP=1: the host gets a shrine's choice at once, with revive speed among it.</summary>
        internal static readonly bool ReviveUpgradeTour = System.Environment.GetEnvironmentVariable("TB_REVIVEUP") == "1";
        private bool tourStarted;

        private void TickHostRun(MyPlayer me)
        {
            TickShrines();
            TickTeleports();
            TickPickups(me);
            // As late in a run: levels in quick succession.
            if (extraXp > 0 && Time.time >= nextExtraXp && Time.time - stageStartTime > 15f)
            {
                nextExtraXp = Time.time + 2f;
                me.inventory.playerXp.AddXp(extraXp);
            }

            if (ReviveUpgradeTour && !tourStarted && stageStartTime > 0f && Time.time - stageStartTime > 1f)
            {
                tourStarted = true;
                UnityEngine.Object.FindObjectOfType<ChargeShrine>()?.Complete();
            }

            var position = me.transform.position;
            OwnerPosition = position;

            if (stageStartTime < 0f)
            {
                stageStartTime = Time.time;
                Plugin.Log.LogInfo($"[bot] on stage {stagesAdvanced + 1}. Charge shrines {Helpers.Il2CppFindHelper.FindAll<ChargeShrine>().Count()}, "
                    + $"pots {Helpers.Il2CppFindHelper.FindAll<Assets.Scripts.Inventory__Items__Pickups.Interactables.InteractablePot>().Count()}, "
                    + $"chests {Helpers.Il2CppFindHelper.FindAll<Assets.Scripts.Inventory__Items__Pickups.Chests.InteractableChest>().Count()}, elites x{Assets.Scripts.Inventory.Stats.PlayerStats.GetStat(Assets.Scripts.Menu.Shop.EStat.EliteSpawnIncrease)}.");
            }

            var stageMinutes = ModConfig.AutoHostStageMinutes.Value;
            if (stageMinutes > 0f && Time.time - stageStartTime >= stageMinutes * 60f && TickLeaveStage(me))
            {
                return;
            }

            if (TryStartRevive())
            {
                return;
            }

            if (TickPylons(me) || TickShareShrine(me, position))
            {
                return;
            }

            var detour = FindDetourSafely(position, position);
            if (detour != null)
            {
                TeleportToShadyGuy(me, detour);
                detourTarget = detour;
                detourStartTime = Time.time;
                State = BotState.Detouring;
                DropTarget();
                return;
            }

            if (!wanderPoint.HasValue
                || Vector3.Distance(position, wanderPoint.Value) < 2f
                || Time.time - wanderPointTime > WANDER_POINT_SECONDS
                || Time.time - lastProgressTime > WANDER_STALL_SECONDS)
            {
                wanderPoint = PickWanderPoint(position);
                wanderPointTime = Time.time;
                DropTarget();
            }

            SteerTo(me, wanderPoint.Value, position);
        }

        /// <summary>Each try is cut short of the first wall a ray hits, so the host does not walk into one.</summary>
        private static Vector3 PickWanderPoint(Vector3 position)
        {
            var origin = position + Vector3.up;
            var best = position;
            var bestDistance = 0f;
            for (var i = 0; i < 8; i++)
            {
                var flat = Random.insideUnitCircle.normalized;
                var direction = new Vector3(flat.x, 0f, flat.y);
                var distance = Random.Range(WANDER_MIN_DISTANCE, WANDER_MAX_DISTANCE);
                if (Physics.Raycast(origin, direction, out var hit, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    distance = hit.distance - 2f;
                }

                if (distance >= WANDER_MIN_DISTANCE * 0.5f)
                {
                    return position + direction * distance;
                }

                if (distance > bestDistance)
                {
                    bestDistance = distance;
                    best = position + direction * distance;
                }
            }

            return best;
        }

        private float nextPylonLookup;
        private BossPylon pylon;

        /// <summary>The final boss heals until its pylons are charged. Everyone starts at the first; the host steps off again after 2 seconds.</summary>
        private bool TickPylons(MyPlayer me)
        {
            if (Time.time >= nextPylonLookup)
            {
                nextPylonLookup = Time.time + 1f;
                pylon = null;
                var pylons = Object.FindObjectOfType<FinalFightController>()?.pylons;
                for (var i = 0; pylons != null && pylon == null && i < pylons.Length; i++)
                {
                    if (pylons[i] != null && pylons[i].gameObject.activeInHierarchy && !pylons[i].completed && !pylons[i].burying)
                    {
                        pylon = pylons[i];
                    }
                }

                if (pylon != null)
                {
                    Plugin.Log.LogInfo($"[bot] pylon {pylon.name}: {pylon.chargeProgress:P0}, charging {pylon.charging}.");
                }
            }

            if (pylon == null)
            {
                return false;
            }

            var away = IsAutoHost && Time.time % 8f > 2f;
            var spot = pylon.transform.position + new Vector3(away ? 30f : 2f, 0f, IsAutoHost ? 1f : -1f);
            spot = GroundUnder(spot, spot, 15f);
            BotInput.Move = Vector2.zero;
            if (Vector3.Distance(me.transform.position, spot) > 3f)
            {
                me.transform.position = spot;
                if (me.playerMovement.rb != null)
                {
                    me.playerMovement.rb.position = spot;
                    me.playerMovement.rb.velocity = Vector3.zero;
                }
            }

            DropTarget();
            return true;
        }

        private float nextBossHelp;

        /// <summary>Test tiers and TB_PICKSHOTS only: young bots cannot beat a tier 3 boss, so it is weakened every 10 seconds. They still have to kill it.</summary>
        private void HelpAgainstBoss()
        {
            if (!IsAutoHost || (ModConfig.TestMapTier.Value == 0 && !pickShots) || Time.time < nextBossHelp)
            {
                return;
            }

            nextBossHelp = Time.time + 10f;
            foreach (var (_, enemy) in Plugin.Services.GetRequiredService<IEnemyManagerService>().GetAllRegisteredEnemies())
            {
                if (enemy != null && (enemy.IsStageBoss() || enemy.IsFinalBoss()) && !enemy.IsDead())
                {
                    enemy.hp = Mathf.Max(1f, enemy.hp * 0.1f);
                    enemy.controlHp = enemy.hp;
                }
            }
        }

        private float nextExitLookup;
        private BaseInteractable finalExit;
        private InteractableBossSpawner bossAltar;

        /// <summary>The press goes through <see cref="BotInput"/>, so the normal interact path syncs the stage change.</summary>
        private bool TickLeaveStage(MyPlayer me)
        {
            if (leavingThrough == null)
            {
                // The way to the final boss, and the way out after it.
                if (Time.time >= nextExitLookup)
                {
                    // Searches the whole scene, so not every frame: it would count against the frame times that the test measures.
                    nextExitLookup = Time.time + 1f;
                    finalExit = Object.FindObjectOfType<InteractablePortalFinal>();
                    finalExit = finalExit != null ? finalExit : Object.FindObjectOfType<InteractableBossSpawnerFinal>();
                    bossAltar = spawnedObjectManagerService.GetSpecific<InteractableBossSpawner>() ?? Object.FindObjectOfType<InteractableBossSpawner>();
                }

                var final = finalExit;
                if (final != null && final.CanInteract())
                {
                    nextPortalPress = 0f;
                    leavingThrough = final;
                    Plugin.Log.LogInfo($"[bot] heading for {final.gameObject.name}.");
                    return true;
                }

                // Not every stage's spawner is registered with the spawned-object service on the host.
                var spawner = bossAltar;
                if (spawner == null || spawner.portal == null)
                {
                    if (!loggedNoPortal)
                    {
                        loggedNoPortal = true;
                        Plugin.Log.LogInfo("[bot] stage time up, but this stage has no boss portal (a crypt or Endless room?); staying.");
                    }

                    return false;
                }

                if (System.Environment.GetEnvironmentVariable("TB_SKIPBOSS") == "1")
                {
                    spawner.portal.SetActive(true);
                }

                if (!spawner.portal.activeSelf)
                {
                    // As a player would: summon the boss, then fight around the altar until the portal opens.
                    if (!summonedBoss && !Helpers.TeamVote.IsOpen && IsCurrentInteractable(spawner))
                    {
                        BotInput.PressInteract(spawner.GetInstanceID());
                        BotInput.Move = Vector2.zero;
                        summonedBoss = true;
                        Plugin.Log.LogInfo("[bot] summoned the boss.");
                        return true;
                    }

                    if (!summonedBoss)
                    {
                        SteerTo(me, spawner.transform.position, spawner.transform.position);
                        return true;
                    }

                    return false;
                }

                leavingThrough = spawner.portal.GetComponent<InteractablePortal>();
                if (leavingThrough == null)
                {
                    return false;
                }

                nextPortalPress = 0f;
                DropTarget();
                Plugin.Log.LogInfo($"[bot] the portal is open after {(Time.time - stageStartTime) / 60f:0.#} min; heading there.");
            }

            if (Time.time >= nextPortalPress && IsCurrentInteractable(leavingThrough))
            {
                BotInput.PressInteract(leavingThrough.GetInstanceID());
                BotInput.Move = Vector2.zero;
                nextPortalPress = Time.time + 5f;
                Plugin.Log.LogInfo("[bot] entering the portal.");
                return true;
            }

            var portalPosition = leavingThrough.transform.position;
            SteerTo(me, portalPosition, portalPosition);
            return true;
        }
    }
}
#endif
