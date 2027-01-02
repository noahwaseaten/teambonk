
using Assets.Scripts.Inventory__Items__Pickups.Interactables;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TeamBonk.Services
{
    public interface IChestManagerService
    {
        public uint AddChest(Object chestObject);

        public void PushNextChestId(uint chestId);

        /// <summary>If the chest it was for did not come.</summary>
        public void DropNextChestId();
        public uint? SetNextChest(Object chestObject);
        public Object? GetChest(uint chestId);
        public void RemoveChest(uint chestId);

        /// <summary>
        /// Takes a chest away that another player opened. False if everyone had their item from it before, and on the host also for one
        /// that a guest made up.
        /// </summary>
        public bool TryOpen(uint chestId, bool isHost);
        public KeyValuePair<uint, Object> GetChestByReference(OpenChest instance);
        public void ResetForNextLevel();
    }
    public class ChestManagerService : IChestManagerService
    {
        private readonly ConcurrentDictionary<uint, Object> chests = [];
        private readonly ConcurrentQueue<uint> nextIds = [];
        private readonly ChestNumbers numbers = new();
        public uint AddChest(Object chestObject)
        {
            var chestId = numbers.Next();

            chests.TryAdd(chestId, chestObject);

            return chestId;
        }

        public void PushNextChestId(uint chestId)
        {
            nextIds.Enqueue(chestId);
        }

        public void DropNextChestId() => nextIds.Clear();

        public uint? SetNextChest(Object chestObject)
        {
            if (nextIds.TryDequeue(out var chestId))
            {
                chests.TryAdd(chestId, chestObject);
                return chestId;
            }
            else
            {
                Plugin.Log.LogWarning($"No chest id available for spawned chest.");
                return null;
            }
        }

        public Object? GetChest(uint chestId)
        {
            chests.TryGetValue(chestId, out var chestObject);
            return chestObject;
        }
        public void RemoveChest(uint chestId)
        {
            chests.TryRemove(chestId, out _);
            numbers.Open(chestId);
        }

        public bool TryOpen(uint chestId, bool isHost)
        {
            if (!numbers.TryOpen(chestId, isHost, Environment.TickCount64))
            {
                return false;
            }

            chests.TryRemove(chestId, out _);
            return true;
        }

        public KeyValuePair<uint, Object> GetChestByReference(OpenChest instance)
        {
            var wanted = instance.gameObject;
            foreach (var kvp in chests)
            {
                if (kvp.Value == wanted)
                {
                    return kvp;
                }
            }

            return new KeyValuePair<uint, Object>(0, null);
        }

        public void ResetForNextLevel()
        {
            numbers.NextStage(Environment.TickCount64);
            nextIds.Clear();
            chests.Clear();
        }
    }
}
