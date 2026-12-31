using System;
using System.Collections.Generic;
using System.Linq;
using TeamBonk.Common.Messages;
using TeamBonk.Common.Messages.GameNetworkMessages;

namespace TeamBonk.Common
{
    /// <summary>
    /// Host: what a player who comes back has to hear to have the same map and the same team as everybody else. It is what the host told
    /// the team, without what has been undone since (a dead enemy, a taken pickup) and without what only lasts a moment.
    /// </summary>
    public sealed class RunLog
    {
        public enum Use
        {
            /// <summary>Everyone still has theirs, like a shop.</summary>
            Personal,
            /// <summary>Nothing more can be done with it, so a player who comes back is not even told of it.</summary>
            Gone,
            /// <summary>It looks or behaves differently from now on, like the altar of a boss.</summary>
            Changed,
        }

        private enum Kind { Enemy, Pickup, Object, InCrypt, Chest, Grave, Down, Storm }

        private readonly SortedDictionary<long, IGameNetworkMessage> stage = new();
        private readonly Dictionary<(Kind, uint), long> places = new();
        private readonly Dictionary<uint, List<IGameNetworkMessage>> builds = new();
        private readonly Dictionary<uint, Dictionary<int, float>> stats = new();
        private long next;

        public IEnumerable<IGameNetworkMessage> Stage => stage.Values;

        /// <summary>Everybody's weapons, tomes and items, in the order they got them, and their stats.</summary>
        public IEnumerable<IGameNetworkMessage> Builds => builds.Values.SelectMany(b => b)
            .Concat(stats.Select(s => new PlayerStatsChanged { OwnerId = s.Key, Stats = new Dictionary<int, float>(s.Value) }));

        public void NewStage()
        {
            stage.Clear();
            places.Clear();
        }

        public void Clear()
        {
            NewStage();
            builds.Clear();
            stats.Clear();
        }

        /// <summary>This player has left. If they come back they bring their build along.</summary>
        public void Forget(uint player)
        {
            builds.Remove(player);
            stats.Remove(player);
            Remove(Kind.Down, player);
            RemoveGraveOf(player);
        }

        public void Note(IGameNetworkMessage message, Func<InteractableUsed, Use> whatIsLeftOf)
        {
            switch (message)
            {
                case WeaponAdded m: BuildOf(m.OwnerId).Add(m); break;
                case TomeAdded m: BuildOf(m.OwnerId).Add(m); break;
                case WeaponToggled m: BuildOf(m.OwnerId).Add(m); break;
                case HatChanged m:
                    BuildOf(m.OwnerId).RemoveAll(b => b is HatChanged);
                    BuildOf(m.OwnerId).Add(m);
                    break;
                case ItemAdded m: BuildOf(m.OwnerId).Add(m); break;
                case ItemRemoved m:
                    var build = BuildOf(m.OwnerId);
                    var last = build.FindLastIndex(b => b is ItemAdded a && a.EItem == m.EItem);
                    if (last >= 0)
                    {
                        build.RemoveAt(last);
                    }

                    break;
                case PlayerStatsChanged m:
                    if (!stats.TryGetValue(m.OwnerId, out var known))
                    {
                        stats[m.OwnerId] = known = new Dictionary<int, float>();
                    }

                    foreach (var (key, value) in m.Stats)
                    {
                        known[key] = value;
                    }

                    break;

                case SpawnedEnemy m: Put(Kind.Enemy, m.Id, m); break;
                case EnemyDied m: Remove(Kind.Enemy, m.EnemyId); break;
                case RetargetedEnemies m:
                    foreach (var (id, target) in m.Enemy_NewTargetids)
                    {
                        if (Find(Kind.Enemy, id) is SpawnedEnemy enemy)
                        {
                            enemy.TargetId = target;
                        }
                    }

                    break;

                case SpawnedPickup m: Put(Kind.Pickup, m.Id, m); break;
                case PickupApplied m: Remove(Kind.Pickup, m.PickupId); break;
                case SpawnedChest m: Put(Kind.Chest, m.ChestId, m); break;
                case ChestOpened m: Remove(Kind.Chest, m.ChestId); break;

                case SpawnedObject m: Put(Kind.Object, m.Id, m); break;
                case TumbleWeedSpawned m: Put(Kind.Object, m.NetplayId, m); break;
                case TumbleWeedDespawned m: Remove(Kind.Object, m.NetplayId); break;
                case ChargeShrineCompleted m: Remove(Kind.Object, m.ShrineNetplayId); break;
                case SpawnedObjectInCrypt m: Put(Kind.InCrypt, m.NetplayId, m); break;
                case InteractableUsed m when !m.IsPortal && !m.IsFinalPortal && !m.IsCryptKey:
                    switch (whatIsLeftOf(m))
                    {
                        case Use.Gone:
                            Remove(Kind.Object, m.NetplayId);
                            break;
                        case Use.Changed:
                            stage[next++] = m;
                            break;
                    }

                    break;

                case StormStarted m: Put(Kind.Storm, 0, m); break;
                case StormStopped: Remove(Kind.Storm, 0); break;

                case PlayerDied m: Put(Kind.Down, m.PlayerId, m); break;
                case SpawnedReviver m:
                    RemoveGraveOf(m.OwnerConnectionId);
                    Put(Kind.Grave, m.ReviverId, m);
                    break;
                case PlayerRespawned m:
                    Remove(Kind.Down, m.OwnerId);
                    RemoveGraveOf(m.OwnerId);
                    break;
            }
        }

        private List<IGameNetworkMessage> BuildOf(uint player) =>
            builds.TryGetValue(player, out var build) ? build : builds[player] = new List<IGameNetworkMessage>();

        private void Put(Kind kind, uint id, IGameNetworkMessage message)
        {
            Remove(kind, id);
            places[(kind, id)] = next;
            stage[next++] = message;
        }

        private IGameNetworkMessage? Find(Kind kind, uint id) => places.TryGetValue((kind, id), out var at) ? stage[at] : null;

        private void Remove(Kind kind, uint id)
        {
            if (places.Remove((kind, id), out var at))
            {
                stage.Remove(at);
            }
        }

        private void RemoveGraveOf(uint player)
        {
            foreach (var grave in stage.Values.OfType<SpawnedReviver>().Where(g => g.OwnerConnectionId == player).ToList())
            {
                Remove(Kind.Grave, grave.ReviverId);
            }
        }
    }
}
