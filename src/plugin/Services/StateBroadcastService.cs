using Assets.Scripts.Managers;
using Assets.Scripts.Utility;
using TeamBonk.Common.Messages;
using TeamBonk.Common.Messages.GameNetworkMessages;
using TeamBonk.Common.Models;
using TeamBonk.Extensions;
using TeamBonk.Helpers;
using MemoryPack;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;

namespace TeamBonk.Services
{
    /// <summary>Per-tick streams, chunked to stay on unreliable datagrams. Tick rates live in <c>NetworkHandler</c>.</summary>
    public interface IStateBroadcastService
    {
        void Update();

        /// <summary>Host only. Boss orbs ride on the first chunk.</summary>
        void UpdateEnemies();

        void UpdateProjectiles();

        void UpdateTumbleWeeds();

        void GameOver();

        void Reset();
    }

    internal class StateBroadcastService(
        IPlayerManagerService playerManagerService,
        IEnemyManagerService enemyManagerService,
        IProjectileManagerService projectileManagerService,
        IFinalBossOrbManagerService finalBossOrbManagerService,
        ISpawnedObjectManagerService spawnedObjectManagerService) : IStateBroadcastService
    {
        /// <summary>Chunk budget; separate from <c>UdpClientService</c>'s copy, a promotion threshold for unsplittable messages.</summary>
        private const int MAX_PACKET_SIZE_BYTES = 1000;

        // Per-chunk slack for the repeated envelope (union tag, empty collection headers).
        private const int CHUNK_ENVELOPE_HEADROOM_BYTES = 100;

        // 5 Hz at 60 Hz ticks, plus immediately on any IsReady change.
        private const int FULL_PLAYER_RECORD_EVERY_N_TICKS = 12;

        private readonly List<PlayerState> playerStates = [];

        /// <summary>By stream: bytes per item, the largest of the last tick that needed several messages.</summary>
        private readonly Dictionary<string, int> itemSizes = [];
        private int playerRecordTick;
        private readonly Dictionary<uint, bool> lastSentReadiness = [];
        private bool isGameOver = false;

        /// <summary>Lazy: injecting it is a DI cycle.</summary>
        private INetTransport transport;

        private INetTransport Transport =>
            transport ??= Plugin.Services.GetService<INetTransport>();

        public void GameOver()
        {
            isGameOver = true;
        }

        public void Reset()
        {
            isGameOver = false;

            // A stale readiness snapshot could suppress a forced full record for a reused id.
            playerRecordTick = 0;
            lastSentReadiness.Clear();
        }

        public void Update()
        {
            var playerUpdate = UpdateLocalPlayer();

            if (isGameOver)
            {
                return;
            }

            if (Transport.IsHost() == true)
            {
                if (!playerManagerService.IsGameOver())
                {
                    Scripts.Interactables.InteractableReviver.EndLastStand();
                }
                else if (playerManagerService.IsAlone || !Scripts.Interactables.InteractableReviver.IsLastStand())
                {
                    isGameOver = true;
                    IGameNetworkMessage wsMessage = new GameOver();
                    Transport.SendToAllClients(wsMessage, NetDelivery.ReliableOrdered);
                    EventManager.OnGameOver(wsMessage as GameOver);

                    return;
                }

                SendPlayerStreams();
                SendClock();
            }
            else
            {
                if (playerUpdate != null)
                {
                    Transport.SendToHost((IGameNetworkMessage)playerUpdate, NetDelivery.Unreliable);
                }
            }
        }

        private float nextClockAt;

        private void SendClock()
        {
            if (UnityEngine.Time.unscaledTime < nextClockAt)
            {
                return;
            }

            nextClockAt = UnityEngine.Time.unscaledTime + 1f;
            Transport.SendToAllClients(new RunClock
            {
                Stage = MapController.index,
                StageTimer = MyTime.stageTimer,
                RunTimer = MyTime.runTimer,
                DifficultyTimer = MyTime.difficultyTimer,
                FinalSwarmTimer = MyTime.finalSwarmTimer,
                CryptTimer = MyTime.cryptTimer
            }, NetDelivery.Unreliable);
        }

        public void UpdateEnemies()
        {
            if (isGameOver || !EnsureIsHost())
            {
                return;
            }

            SendEnemiesUpdate();
        }

        public void UpdateProjectiles()
        {
            if (isGameOver || !EnsureIsHost())
            {
                return;
            }

            SendProjectilesUpdate();
        }

        public void UpdateTumbleWeeds()
        {
            if (isGameOver || !EnsureIsHost())
            {
                return;
            }

            SendTumbleWeedsUpdate();
        }

        private bool EnsureIsHost()
        {
            var isHost = Transport.IsHost();

            if (isHost == null)
            {
                Plugin.Log.LogWarning("IsHost not set yet");
                return false;
            }

            if (!isHost.Value)
            {
                Plugin.Log.LogWarning("Only host can perform this action");
                return false;
            }

            return true;
        }

        /// <summary>Null while there is none.</summary>
        private PlayerUpdate UpdateLocalPlayer()
        {
            var player = playerManagerService.GetLocalPlayer();
            var localPlayer = playerManagerService.GetLocalPlayerUpdate();

            if (player == null)
            {
                Plugin.Log.LogWarning("Local player is null");
                return localPlayer;
            }

            if (localPlayer == null)
            {
                Plugin.Log.LogWarning("Local player update is null");
                return null;
            }

            player.Position = Quantizer.Quantize(localPlayer.Position.ToUnityVector3());
            player.MovementState = localPlayer.MovementState;
            player.AnimatorState = localPlayer.AnimatorState;
            player.Hp = localPlayer.Hp;
            player.MaxHp = localPlayer.MaxHp;
            player.Shield = localPlayer.Shield;
            player.MaxShield = localPlayer.MaxShield;
            player.Inventory = localPlayer.Inventory;
            player.Name = localPlayer.Name;

            playerManagerService.UpdatePlayer(player);
            return localPlayer;
        }

        /// <summary>Full record at 5 Hz; a readiness change forces one at once, since late readiness can hang the lobby barrier.</summary>
        private void SendPlayerStreams()
        {
            SendPlayersStateUpdate();

            playerRecordTick++;

            if (playerRecordTick < FULL_PLAYER_RECORD_EVERY_N_TICKS && !HasReadinessChanged())
            {
                return;
            }

            playerRecordTick = 0;
            SendLobbyUpdate();
        }

        /// <summary>IsReady is the one slow field where lateness affects correctness.</summary>
        private bool HasReadinessChanged()
        {
            var changed = false;

            foreach (var player in playerManagerService.GetAllPlayers())
            {
                if (!lastSentReadiness.TryGetValue(player.ConnectionId, out var wasReady) || wasReady != player.IsReady)
                {
                    lastSentReadiness[player.ConnectionId] = player.IsReady;
                    changed = true;
                }
            }

            return changed;
        }

        private void SendPlayersStateUpdate()
        {
            playerStates.Clear();

            foreach (var player in playerManagerService.GetAllPlayers())
            {
                playerStates.Add(new PlayerState
                {
                    ConnectionId = player.ConnectionId,
                    Position = player.Position,
                    AnimatorState = player.AnimatorState,
                    MovementState = player.MovementState,
                    Hp = player.Hp,
                    Shield = player.Shield,
                });
            }

            SendStreamUpdate(
                playerStates,
                static (chunk, _) => new PlayersStateUpdate { States = chunk },
                nameof(PlayersStateUpdate));
        }

        private void SendLobbyUpdate()
        {
            // Labelled by hand: enemies also use LobbyUpdates, and the counters must tell them apart.
            SendStreamUpdate(
                [.. playerManagerService.GetAllPlayers()],
                (chunk, _) => new LobbyUpdates { Players = chunk },
                "LobbyUpdates(players)");
        }

        private void SendEnemiesUpdate()
        {
            List<EnemyModel> enemies = [.. enemyManagerService.GetAllEnemiesDeltaAndUpdate()];
            List<BossOrbModel> bossFinalOrb = [.. finalBossOrbManagerService.GetAllOrbs()];

            if (enemies.Count == 0 && bossFinalOrb.Count == 0)
            {
                return;
            }

            // Orbs ride on chunk 0 only, to avoid duplicating them per chunk.
            if (enemies.Count == 0)
            {
                SendStreamUpdate(
                    bossFinalOrb,
                    (chunk, _) => new LobbyUpdates { BossOrbs = chunk },
                    "LobbyUpdates(enemies)");
                return;
            }

            SendStreamUpdate(
                enemies,
                (chunk, chunkIndex) => new LobbyUpdates
                {
                    Enemies = chunk,
                    BossOrbs = chunkIndex == 0 ? bossFinalOrb : [],
                },
                "LobbyUpdates(enemies)");
        }

        private void SendProjectilesUpdate()
        {
            SendStreamUpdate(
                projectileManagerService.GetAllProjectilesDeltaAndUpdate(),
                (chunk, _) => new ProjectilesUpdate { Projectiles = chunk },
                nameof(ProjectilesUpdate));
        }

        private void SendTumbleWeedsUpdate()
        {
            SendStreamUpdate(
                [.. spawnedObjectManagerService.GetAllTumbleWeedsDeltaAndUpdate()],
                // Array on the wire; changing the field type would break the wire format.
                (chunk, _) => new TumbleWeedsUpdate { TumbleWeeds = [.. chunk] },
                nameof(TumbleWeedsUpdate));
        }

        /// <summary>Splits an oversized tick into sub-MTU Unreliable datagrams rather than promoting it; a chunk that still overflows promotes.</summary>
        private void SendStreamUpdate<TItem>(
            List<TItem> items,
            Func<List<TItem>, int, IGameNetworkMessage> buildChunk,
            string label)
        {
            if (items.Count == 0)
            {
                return;
            }

            // Known from the last tick: a big fight used to be written twice, once whole only to find out that it does not fit.
            var bytesPerItem = itemSizes.TryGetValue(label, out var known) ? known : 0;
            if (bytesPerItem == 0 || bytesPerItem * items.Count < MAX_PACKET_SIZE_BYTES)
            {
                // Serialize as IGameNetworkMessage: the concrete type omits the union tag.
                byte[] serialized = MemoryPackSerializer.Serialize<IGameNetworkMessage>(buildChunk(items, 0));

                if (serialized.Length < MAX_PACKET_SIZE_BYTES)
                {
                    Transport.SendToAllClients(serialized, NetDelivery.Unreliable, label);
                    return;
                }

                bytesPerItem = Math.Max(1, (int)Math.Ceiling((double)serialized.Length / items.Count));
            }

            // Budget below the cap: every chunk repeats the envelope.
            var itemsPerChunk = Math.Max(1, (MAX_PACKET_SIZE_BYTES - CHUNK_ENVELOPE_HEADROOM_BYTES) / bytesPerItem);
            var largest = 0;

            for (int start = 0, chunkIndex = 0; start < items.Count; start += itemsPerChunk, chunkIndex++)
            {
                var count = Math.Min(itemsPerChunk, items.Count - start);
                var chunk = items.GetRange(start, count);

                byte[] chunkBytes = MemoryPackSerializer.Serialize<IGameNetworkMessage>(buildChunk(chunk, chunkIndex));

                // Oversized chunk: only reliable fragments.
                var deliveryMethod = chunkBytes.Length >= MAX_PACKET_SIZE_BYTES
                    ? NetDelivery.ReliableOrdered
                    : NetDelivery.Unreliable;

                Transport.SendToAllClients(chunkBytes, deliveryMethod, label);
                if (count == itemsPerChunk) // in a short one the envelope would count for too much
                {
                    largest = Math.Max(largest, (int)Math.Ceiling((double)chunkBytes.Length / count));
                }
            }

            itemSizes[label] = largest == 0 ? bytesPerItem : largest;
        }
    }
}
