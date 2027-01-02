using Assets.Scripts.Inventory__Items__Pickups.Pickups;
using TeamBonk.Common.Models;
using TeamBonk.Extensions;
using TeamBonk.Helpers;
using MonoMod.Utils;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace TeamBonk.Services
{
    public interface IPickupManagerService
    {
        public IEnumerable<(uint, Pickup)> GetAllPickupXp();
        public uint AddSpawnedPickup(Pickup pickup);

        /// <summary>That nobody is after.</summary>
        List<(uint Id, Pickup Pickup)> GetOldest(EPickup kind, int count);

        /// <summary>The orb stays, under a new id.</summary>
        void DropId(uint id);

        int TrackedPickupCount { get; }
#if DEBUG
        List<(uint Id, Pickup Pickup)> GetAll();
#endif
        public void SetSpawnedPickup(uint pickupId, Pickup pickup);
        public KeyValuePair<uint, Pickup> GetPickupByReference(Pickup pickup);
        public Pickup GetSpawnedPickupById(uint id);
        public void RemoveSpawnedPickupById(uint id);
        public void ResetForNextLevel();
        public int StopFollowingDepartedPlayer(uint connectionId, UnityEngine.Transform departingTransform);
    }
    internal class PickupManagerService : IPickupManagerService
    {
        private readonly ConcurrentDictionary<uint, Pickup> spawnedPickups = [];

        public int TrackedPickupCount => spawnedPickups.Count;
#if DEBUG
        public List<(uint Id, Pickup Pickup)> GetAll() => spawnedPickups.Select(p => (p.Key, p.Value)).ToList();
#endif
        // FIX P0-3: int for Interlocked; 0 is reserved as the failure sentinel.
        private int currentPickupId = 0;


        /// <summary>Host side.</summary>
        public uint AddSpawnedPickup(Pickup pickup)
        {
            // FIX P0-3.
            var newId = (uint)Interlocked.Increment(ref currentPickupId);

            if (!spawnedPickups.TryAdd(newId, pickup))
            {
                Plugin.Log.LogWarning($"Attempted to add an pickup that already exists. PickupId: {newId}");
                return 0;
            }

            // OB-5.
            PickupLifetimeDiagnostics.RecordRegistered(newId);

            return newId;
        }

        /// <summary>Client side.</summary>
        public void SetSpawnedPickup(uint pickupId, Pickup pickup)
        {
            spawnedPickups[pickupId] = pickup; // the host never gives an id twice, so one from before is left over

            // OB-5.
            PickupLifetimeDiagnostics.RecordRegistered(pickupId);
        }

        /// <summary>Asked twice for every orb of XP. Going through all of them with Unity's comparison, a magnet among a thousand orbs
        /// stopped the game.</summary>
        public KeyValuePair<uint, Pickup> GetPickupByReference(Pickup pickup)
        {
            var address = pickup.NativePointer();
            var id = DynamicData.For(pickup).Get<uint?>("pickupId");
            if (id.HasValue && spawnedPickups.TryGetValue(id.Value, out var known) && known.NativePointer() == address)
            {
                return new KeyValuePair<uint, Pickup>(id.Value, known);
            }

            return spawnedPickups.FirstOrDefault(kv => kv.Value.NativePointer() == address);
        }

        public Pickup GetSpawnedPickupById(uint id)
        {
            if (!spawnedPickups.TryGetValue(id, out var pickup))
            {
                return null;
            }

            // The game uses its pickups again: this may be another one by now, that nobody has taken.
            if (pickup != null && DynamicData.For(pickup).Get<uint?>("pickupId") != id)
            {
                spawnedPickups.TryRemove(id, out _);
                return null;
            }

            return pickup;
        }

        public void RemoveSpawnedPickupById(uint id)
        {
            if (!spawnedPickups.TryRemove(id, out var pickup))
            {
                return;
            }

            if (pickup.IsGone() || PickupManager.Instance == null)
            {
                return;
            }

            // Another orb by now, which still has to be picked up, must stay in the game's list.
            var now = DynamicData.For(pickup).Get<uint?>("pickupId");
            if (pickup.ePickup == EPickup.Xp && (now == null || now == id))
            {
                PickupManager.Instance.xpList.RemovePickup(pickup);
            }
        }

        public void DropId(uint id) => spawnedPickups.TryRemove(id, out _);

        public IEnumerable<(uint, Pickup)> GetAllPickupXp()
        {
            return spawnedPickups
                .Where(p => !p.Value.IsGone() && p.Value.ePickup == EPickup.Xp)
                .Select(p => (p.Key, p.Value));
        }

        public List<(uint Id, Pickup Pickup)> GetOldest(EPickup kind, int count) => spawnedPickups
            .OrderBy(p => p.Key)
            .Where(p => !p.Value.IsGone() && p.Value.ePickup == kind && p.Value.target == null
                && !DynamicData.For(p.Value).Get<uint?>("ownerId").HasValue)
            .Take(count).Select(p => (p.Key, p.Value)).ToList();

        /// <summary>
        /// dump.cs: <c>Pickup.target</c> at 0x38, <c>pickedUp</c> at 0x30; nulling <c>target</c> releases it.
        /// <b>UNVERIFIED:</b> whether the game re-populates <c>target</c> afterwards.
        /// </summary>
        public int StopFollowingDepartedPlayer(uint connectionId, UnityEngine.Transform departingTransform)
        {
            var stopped = 0;

            foreach (var kv in spawnedPickups)
            {
                var pickup = kv.Value;
                if (pickup == null)
                {
                    continue;
                }

                try
                {
                    // Match on target, not ownerId: not every path sets ownerId.
                    var target = pickup.target;
                    if (!IsFollowingDepartedPlayer(target, departingTransform))
                    {
                        continue;
                    }

                    // Clearing pickedUp alone does not release it.
                    pickup.target = null;
                    pickup.pickedUp = false;
                    DynamicData.For(pickup).Set("ownerId", (uint?)null);
                    DynamicData.For(pickup).Set("hasSentAlready", false); // or whoever had asked for it could never ask again
                    stopped++;
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"Could not stop pickup {kv.Key} following departed player {connectionId}: {ex.Message}");
                }
            }

            return stopped;
        }

        /// <summary>Also matches any destroyed transform (Unity null, managed non-null).</summary>
        private static bool IsFollowingDepartedPlayer(UnityEngine.Transform target, UnityEngine.Transform departingTransform)
        {
            if (target is null)
            {
                return false;
            }

            if (target == null)
            {
                return true;
            }

            return departingTransform is not null
                && departingTransform != null
                && target == departingTransform;
        }

        public void ResetForNextLevel()
        {
            Interlocked.Exchange(ref currentPickupId, 0);
            spawnedPickups.Clear();
        }
    }
}
