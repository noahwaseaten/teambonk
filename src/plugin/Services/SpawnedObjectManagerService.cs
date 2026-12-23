using Actors.Enemies;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using TeamBonk.Common.Models;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Snapshot;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;

namespace TeamBonk.Services
{
    public interface ISpawnedObjectManagerService
    {
        public uint AddSpawnedObject(GameObject obj);
        public GameObject GetSpawnedObject(uint value);
        public void SetSpawnedObject(uint id, GameObject spawned);
        public uint? GetByReference(GameObject obj);
        public T GetSpecific<T>() where T : MonoBehaviour;

        /// <summary>The object itself, or the nearest one it is part of.</summary>
        public uint? GetByReferenceOrParent(GameObject obj);
        public void ResetForNextLevel();
        public Material GetExtraEnemyMaterial(EEnemy enemyName);
        public IEnumerable<TumbleWeedModel> GetAllTumbleWeedsDeltaAndUpdate();
        public void RegisterTumbleWeedForInterpolation(uint id, GameObject tumbleWeed);
        public void UpdateTumbleWeedSnapshots(List<TumbleWeedSnapshot> snapshots);
        public void UnregisterTumbleWeedFromInterpolation(uint id);
        public void RemoveSpawnedObject(uint id, GameObject obj, bool destroyObject = true);
        public void AddShadyGuyRarityRequest(EItemRarity rarity);
        public EItemRarity? UnqueueShadyGuyRarityRequest();
        public IEnumerable<(uint netplayId, GameObject obj)> GetAllSpawnedObjects();
    }

    internal class SpawnedObjectManagerService : ISpawnedObjectManagerService
    {
        private readonly ConcurrentDictionary<uint, GameObject> spawnedObjects = [];
        private readonly ConcurrentDictionary<EEnemy, Material> extraEnemyMaterial = [];
        private readonly ConcurrentDictionary<uint, TumbleWeedModel> previousTumbleWeedsDelta = [];
        private ConcurrentQueue<EItemRarity> shadyGuyRarityRequest = [];
        private TumbleWeedInterpolator tumbleWeedInterpolator;
        // FIX P0-3: int for Interlocked; 0 is the failure sentinel.
        private int currentObjectId = 0;

        private const float TUMBLEWEED_POSITION_THRESHOLD = 0.1f;

        /// <summary>Host only. Apart from the rest: they are asked for 20 times a second, and a map has some 750 objects.</summary>
        private readonly Dictionary<uint, GameObject> tumbleWeeds = [];

        /// <summary>Host side.</summary>
        public uint AddSpawnedObject(GameObject obj)
        {
            // FIX P0-3: atomic allocation, single read.
            var newId = (uint)Interlocked.Increment(ref currentObjectId);

            if (!spawnedObjects.TryAdd(newId, obj))
            {
                Plugin.Log.LogWarning($"Attempted to add an object that already exists. ObjectId: {newId} , stackTrace: {System.Environment.StackTrace}");
                return 0;
            }

            if (obj.GetComponent<InteractableTumbleWeed>() != null)
            {
                tumbleWeeds[newId] = obj;
            }

            return newId;
        }

        /// <summary>Client side.</summary>
        public void SetSpawnedObject(uint id, GameObject spawned)
        {
            if (!spawnedObjects.TryAdd(id, spawned))
            {
                Plugin.Log.LogWarning($"Attempted to add an object that already exists. ObjectId: {id}");
            }

            //Check for InteractableCharacterFight to save material
            var interactableFight = spawned.GetComponentInChildren<InteractableCharacterFight>();
            if (interactableFight != null)
            {
                var material = interactableFight.enemyMat2;
                var enemyType = interactableFight.enemyData.enemyName;
                extraEnemyMaterial.TryAdd(enemyType, material);
            }
        }

        public IEnumerable<(uint netplayId, GameObject obj)> GetAllSpawnedObjects()
        {
            return spawnedObjects.Select(kv => (kv.Key, kv.Value));
        }

        public Material GetExtraEnemyMaterial(EEnemy enemyName)
        {
            if (extraEnemyMaterial.TryGetValue(enemyName, out var mat))
            {
                return mat;
            }
            return null;
        }

        public GameObject GetSpawnedObject(uint value)
        {
            if (spawnedObjects.TryGetValue(value, out var obj))
            {
                return obj;
            }
            return null;
        }

        public uint? GetByReference(GameObject obj)
        {
            // By address: Unity's own comparison asks the engine about each of them.
            var address = obj.NativePointer();
            foreach (var kv in spawnedObjects)
            {
                if (kv.Value is not null && kv.Value.NativePointer() == address)
                {
                    return kv.Key;
                }
            }
            return null;
        }

        public T GetSpecific<T>() where T : MonoBehaviour
        {
            return spawnedObjects.Values
                    .Where(o => o != null)
                    .Select(o => o.GetComponent<T>())
                    .FirstOrDefault(c => c != null);
        }

        public void ResetForNextLevel()
        {
            // Diagnostic for crypt ids lost after an Endless stage change. Once per level.
            Plugin.Log.LogInfo($"[objects] Next level: clearing {spawnedObjects.Count} registered object(s); ids restart at 1.");

            Interlocked.Exchange(ref currentObjectId, 0);
            previousTumbleWeedsDelta.Clear();
            //spawnedObjects.Values.ToList().ForEach(Object.Destroy);
            spawnedObjects.Clear();
            tumbleWeeds.Clear();

            // OB-35: the interpolator outlives the scene; ids restart, so stale entries would alias.
            if (tumbleWeedInterpolator != null)
            {
                tumbleWeedInterpolator.Clear();
            }
        }

        public uint? GetByReferenceOrParent(GameObject obj)
        {
            for (var place = obj.transform; place != null; place = place.parent)
            {
                if (GetByReference(place.gameObject) is { } id)
                {
                    return id;
                }
            }

            return null;
        }

        public IEnumerable<TumbleWeedModel> GetAllTumbleWeedsDeltaAndUpdate()
        {
            var currentTumbleWeeds = new List<TumbleWeedModel>();

            foreach (var kv in tumbleWeeds)
            {
                if (!kv.Value.IsGone())
                {
                    currentTumbleWeeds.Add(new TumbleWeedModel
                    {
                        NetplayId = kv.Key,
                        Position = Quantizer.Quantize(kv.Value.transform.position)
                    });
                }
            }

            if (previousTumbleWeedsDelta.Count == 0)
            {
                foreach (var tumbleWeed in currentTumbleWeeds)
                {
                    previousTumbleWeedsDelta.TryAdd(tumbleWeed.NetplayId, tumbleWeed);
                }
                return currentTumbleWeeds;
            }

            var deltas = new List<TumbleWeedModel>();

            foreach (var current in currentTumbleWeeds)
            {
                if (!previousTumbleWeedsDelta.TryGetValue(current.NetplayId, out var previous) || HasTumbleWeedDelta(previous, current))
                {
                    deltas.Add(current);
                    previousTumbleWeedsDelta[current.NetplayId] = current;
                }
            }

            var currentIds = currentTumbleWeeds.Select(t => t.NetplayId).ToHashSet();
            var keysToRemove = previousTumbleWeedsDelta.Keys.Where(id => !currentIds.Contains(id)).ToList();
            foreach (var key in keysToRemove)
            {
                previousTumbleWeedsDelta.TryRemove(key, out _);
            }

            return deltas;
        }

        private bool HasTumbleWeedDelta(TumbleWeedModel previous, TumbleWeedModel current)
        {
            float positionDelta = Vector3.Distance(
                Quantizer.Dequantize(previous.Position),
                Quantizer.Dequantize(current.Position)
            );

            return positionDelta > TUMBLEWEED_POSITION_THRESHOLD;
        }

        public void RegisterTumbleWeedForInterpolation(uint id, GameObject tumbleWeed)
        {
            EnsureInterpolatorExists();

            tumbleWeedInterpolator.RegisterTumbleWeed(id, tumbleWeed);
        }

        public void UpdateTumbleWeedSnapshots(List<TumbleWeedSnapshot> snapshots)
        {
            EnsureInterpolatorExists();
            tumbleWeedInterpolator.UpdateTumbleWeeds(snapshots);
        }

        public void UnregisterTumbleWeedFromInterpolation(uint id)
        {
            if (tumbleWeedInterpolator != null)
            {
                tumbleWeedInterpolator.UnregisterTumbleWeed(id);
            }
        }

        public void RemoveSpawnedObject(uint id, GameObject obj, bool destroyObject = true)
        {
            spawnedObjects.TryRemove(id, out _);
            tumbleWeeds.Remove(id);
            if (obj != null && destroyObject)
            {
                GameObject.DestroyImmediate(obj);
            }
        }

        private void EnsureInterpolatorExists()
        {
            if (tumbleWeedInterpolator == null)
            {
                var interpolatorGameObject = new GameObject("TumbleWeedInterpolator");
                tumbleWeedInterpolator = interpolatorGameObject.AddComponent<TumbleWeedInterpolator>();
                Object.DontDestroyOnLoad(interpolatorGameObject);
            }
        }

        public void AddShadyGuyRarityRequest(EItemRarity rarity)
        {
            shadyGuyRarityRequest.Enqueue(rarity);
        }

        public EItemRarity? UnqueueShadyGuyRarityRequest()
        {
            if (shadyGuyRarityRequest.TryDequeue(out var rarity))
            {
                return rarity;
            }
            return null;
        }
    }
}
