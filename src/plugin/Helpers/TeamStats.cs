using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Saves___Serialization.Progression.Stats;
using MemoryPack;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Common.Messages;
using TeamBonk.Common.Messages.GameNetworkMessages;
using TeamBonk.Common.Net;
using TeamBonk.Services;
using UnityEngine;
using RunStats = Assets.Scripts.Saves___Serialization.Progression.Stats.RunStats;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// Everybody's numbers for the end screen. Sent during the run and not only at its end, so that a player who left early or
    /// lost their connection keeps their line.
    /// </summary>
    internal static class TeamStats
    {
        internal sealed record Line(string Name, uint Character, bool IsMe, PlayerRunStats Stats);

        private const float SendSeconds = 3f;

        /// <summary>Not only at the end: whoever is on their end screen first, or left early, would have no list to show.</summary>
        private const float SendDamageSeconds = 6f;

        private static readonly Dictionary<uint, Line> lines = [];
        private static readonly Dictionary<uint, PlayerDamage> damageLists = [];
        private static float nextSend, nextSendDamage;

        /// <summary>The local player's coffin count, and how many they opened for others.</summary>
        internal static int Downs, Revives;

        /// <summary>For the team quests. Only the host knows who stands in a shrine.</summary>
        internal static int SharedShrines, PointedChests;

        /// <summary>The end screen is open.</summary>
        internal static bool IsOver;

        private static double bossDamage, biggestHit;

        /// <summary>By the local player.</summary>
        internal static double DamageTaken;

        /// <summary>Every hit of the local player, so it only looks at plain fields.</summary>
        internal static void OnHit(Assets.Scripts.Actors.Enemies.Enemy enemy, float damage)
        {
            // Overkill and instant kills carry absurd numbers.
            if (enemy == null || !float.IsFinite(damage))
            {
                return;
            }

            var dealt = Math.Min(damage, enemy.maxHp);
            biggestHit = Math.Max(biggestHit, dealt);
            if ((enemy.enemyFlag & Assets.Scripts.Actors.Enemies.EEnemyFlag.AnyBoss) != 0)
            {
                bossDamage += dealt;
#if DEBUG
                Plugin.Log.LogInfo($"[summary] boss hit: {enemy.enemyFlag} {dealt:F0}, hp now {enemy.hp:F0}, total {bossDamage:F0}");
#endif
            }
        }

        internal static IReadOnlyList<Line> Ranking =>
#if DEBUG
            Scripts.Bot.BotController.IsCrowdScene && IsOver ? PastRuns.TestSix() :
#endif
            lines.Values.OrderByDescending(l => l.Stats.Damage).ThenBy(l => l.Stats.PlayerId).ToList();

        internal static void Reset()
        {
            lines.Clear();
            damageLists.Clear();
            Downs = Revives = SharedShrines = PointedChests = 0;
            IsOver = false;
            bossDamage = biggestHit = DamageTaken = 0d;
            nextSend = nextSendDamage = 0f;
            PastRuns.Forget();
            QuestBook.Reset();
        }

        /// <summary>Per frame, during a run.</summary>
        internal static void Tick()
        {
            if (Time.unscaledTime >= nextSend)
            {
                nextSend = Time.unscaledTime + SendSeconds;
                Send();
            }

            if (Time.unscaledTime >= nextSendDamage && !IsOver)
            {
                nextSendDamage = Time.unscaledTime + SendDamageSeconds;
                SendDamage();
            }
        }

        internal static void Send()
        {
            var me = Plugin.Services.GetRequiredService<IPlayerManagerService>().GetLocalPlayer();
            if (me == null)
            {
                return;
            }

            var stats = Mine();
            stats.PlayerId = me.ConnectionId;
#if DEBUG
            stats.Kills *= QuestBook.IsTest ? 1000 : 1;
#endif
            Receive(stats);
            SendToTeam(stats);
        }

        /// <summary>After a crash, from what was saved here.</summary>
        internal static void Restore(PlayerRunStats before, double damageTaken)
        {
            (Downs, Revives, SharedShrines, PointedChests) = (before.Downs, before.Revives, before.SharedShrines, before.PointedChests);
            (bossDamage, biggestHit, DamageTaken) = (before.BossDamage, before.BiggestHit, damageTaken);
        }

        internal static PlayerRunStats Mine()
        {
            var stats = new PlayerRunStats
            {
                Kills = RunStats.GetStat(EMyStat.kills),
                Elites = RunStats.GetStat(EMyStat.eliteKills),
                Bosses = RunStats.GetStat(EMyStat.minibossKills) + RunStats.GetStat(EMyStat.bossKills),
                BossDamage = bossDamage,
                BiggestHit = biggestHit,
                Crits = RunStats.GetStat(EMyStat.crits),
                Revives = Revives,
                Downs = Downs,
                SharedShrines = SharedShrines,
                PointedChests = PointedChests,
                IsFinal = IsOver,
            };

            if (RunStats.damageSources != null)
            {
                foreach (var entry in RunStats.damageSources)
                {
                    var damage = entry.Value?.damage ?? 0f;
                    stats.Damage += damage;
                    if (damage > stats.BestDamage)
                    {
                        stats.BestDamage = damage;
                        stats.BestSource = entry.Key;
                    }
                }
            }

            return stats;
        }

        internal static void SendDamage()
        {
            var me = Plugin.Services.GetRequiredService<IPlayerManagerService>().GetLocalPlayer();
            if (me == null || RunStats.damageSources == null)
            {
                return;
            }

            var sources = new List<(string Name, double Damage, int Level)>();
            foreach (var entry in RunStats.damageSources)
            {
                if (entry.Value != null)
                {
                    sources.Add((entry.Key, entry.Value.damage, entry.Value.GetLevel()));
                }
            }

            sources = sources.OrderByDescending(s => s.Damage).Take(PlayerDamage.Most).ToList();
            var message = new PlayerDamage
            {
                PlayerId = me.ConnectionId,
                Sources = sources.Select(s => s.Name).ToArray(),
                Damage = sources.Select(s => s.Damage).ToArray(),
                Levels = sources.Select(s => s.Level).ToArray(),
            };
            Receive(message);
            SendToTeam(message);
        }

        internal static void Receive(PlayerDamage message)
        {
            // Not into the next run: somebody may still reach their end screen while we are back in the lobby.
            if (GameManager.Instance != null)
            {
                message.Clean();
                damageLists[message.PlayerId] = message;
                if (IsOver) // the end screen saves it too: this is for lists that come after it, and never for one that comes in the next run
                {
                    PastRuns.Save(Ranking);
                }

                Scripts.Modal.TeamDetails.Hide(); // drawn again in the next frame, with the list
            }
        }

        internal static PlayerDamage DamageOf(uint player) => damageLists.GetValueOrDefault(player);

        private static void SendToTeam(IGameNetworkMessage message)
        {
            var transport = Plugin.Services.GetRequiredService<INetTransport>();
            if (transport.IsHost() == true)
            {
                transport.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                transport.SendToHost(message, NetDelivery.ReliableOrdered);
            }
        }

        internal static void Receive(PlayerRunStats stats)
        {
            // Somebody may still be reading the last run's end screen while we are back in the lobby.
            if (GameManager.Instance == null)
            {
                return;
            }

            var players = Plugin.Services.GetRequiredService<IPlayerManagerService>();
            var player = players.GetPlayer(stats.PlayerId);
            if (player == null)
            {
                return;
            }

            var isMe = players.IsLocalConnectionId(stats.PlayerId);
            stats.DamageTaken = isMe ? DamageTaken : Plugin.Services.GetRequiredService<IPlayerStatsSyncService>().GetRemoteStat(stats.PlayerId, PlayerStatsSyncService.DamageTakenKey) ?? 0f;
            stats.Clean();
            var isNews = !lines.TryGetValue(stats.PlayerId, out var last) || last.Stats.DamageTaken != stats.DamageTaken
                || !MemoryPackSerializer.Serialize(last.Stats).AsSpan().SequenceEqual(MemoryPackSerializer.Serialize(stats));
            lines[stats.PlayerId] = new Line(player.Name, player.Character, isMe, stats);
            QuestBook.Update();
            if (isNews && IsOver) // it builds the whole list again and writes it to the file of past runs
            {
                Scripts.Modal.TeamSummary.Refresh();
            }
        }
    }
}
