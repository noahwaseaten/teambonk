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

        /// <summary>For the log, also of what is gone.</summary>
        public string NameOf(uint id);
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
        private readonly ConcurrentDictionary<uint, string> names = [];
        private readonly ConcurrentDictionary<EEnemy, Material> extraEnemyMaterial = [];
        private readonly Dictionary<uint, (TumbleWeedModel Model, float At)> sentTumbleWeeds = [];
        private ConcurrentQueue<EItemRarity> shadyGuyRarityRequest = [];
        private TumbleWeedInterpolator tumbleWeedInterpolator;
        // FIX P0-3: int for Interlocked; 0 is the failure sentinel.
        private int currentObjectId = 0;

        private const float TUMBLEWEED_POSITION_THRESHOLD = 0.1f;

        /// <summary>Packets get lost: one that came to rest would stay in the wrong place for a guest.</summary>
        private const float TUMBLEWEED_REFRESH_SECONDS = 1f;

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

            names[newId] = obj.name;
            if (obj.GetComponent<InteractableTumbleWeed>() != null)
            {
                tumbleWeeds[newId] = obj;
            }

            return newId;
        }

        /// <summary>Client side.</summary>
        public void SetSpawnedObject(uint id, GameObject spawned)
        {
            spawnedObjects[id] = spawned; // the newest: one from before under this id is no longer the host's
            names[id] = spawned.name;

            //Check for InteractableCharacterFight to save material
            var interactableFight = spawned.GetComponentInChildren<InteractableCharacterFight>();
            if (interactableFight != null && interactableFight.enemyData != null)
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

        public string NameOf(uint id) => names.TryGetValue(id, out var name) ? name : "an unknown object";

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
            foreach (var (_, obj) in spawnedObjects)
            {
                if (!obj.IsGone() && obj.GetComponent<T>() is var found && found != null)
                {
                    return found;
                }
            }

            return null;
        }

        public void ResetForNextLevel()
        {
            // Diagnostic for crypt ids lost after an Endless stage change. Once per level.
            Plugin.Log.LogInfo($"[objects] Next level: clearing {spawnedObjects.Count} registered object(s); ids restart at 1.");

            Interlocked.Exchange(ref currentObjectId, 0);
            sentTumbleWeeds.Clear();
            //spawnedObjects.Values.ToList().ForEach(Object.Destroy);
            spawnedObjects.Clear();
            names.Clear();
            tumbleWeeds.Clear();
            shadyGuyRarityRequest.Clear(); // the next stage's shady guys would be of the wrong rarity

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
            var changed = new List<TumbleWeedModel>();
            var now = Time.unscaledTime;
            foreach (var (id, weed) in tumbleWeeds)
            {
                if (weed.IsGone())
                {
                    continue;
                }

                var current = new TumbleWeedModel { NetplayId = id, Position = Quantizer.Quantize(weed.transform.position) };
                if (!sentTumbleWeeds.TryGetValue(id, out var last) || now - last.At > TUMBLEWEED_REFRESH_SECONDS || HasTumbleWeedDelta(last.Model, current))
                {
                    changed.Add(current);
                    sentTumbleWeeds[id] = (current, now);
                }
            }

            return changed;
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
            sentTumbleWeeds.Remove(id);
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
