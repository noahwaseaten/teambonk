// Debug-only test tooling. See docs/netplay/05-local-testing.md.
#if DEBUG
using Assets.Scripts.Inventory__Items__Pickups.Chests;
using Assets.Scripts.Inventory__Items__Pickups.Interactables;
using TeamBonk.Scripts.Interactables;
using TeamBonk.Services;
using System.Collections.Generic;
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>The revive coffin is the mod's <see cref="InteractableReviver"/>, not <c>InteractableDesertGrave</c>.</summary>
    internal static class BotTargets
    {
        private const float SCAN_INTERVAL_SECONDS = 1f;

        private static readonly HashSet<int> blacklist = [];
        private static float nextScanTime;
        private static BaseInteractable cachedDetour;
        private static float stageStartTime;
        private static float nextShadyGuyScanTime;
        private static BaseInteractable cachedShadyGuy;

        /// <summary>Test only: from 3 min in, so the bot has gold.</summary>
        internal static BaseInteractable FindShadyGuy(ISpawnedObjectManagerService spawnedObjects)
        {
            if (Time.unscaledTime - stageStartTime < 180f)
            {
                return null;
            }

            if (Time.unscaledTime < nextShadyGuyScanTime)
            {
                return cachedShadyGuy != null && cachedShadyGuy.CanInteract()
                    && !blacklist.Contains(cachedShadyGuy.GetInstanceID()) ? cachedShadyGuy : null;
            }

            nextShadyGuyScanTime = Time.unscaledTime + SCAN_INTERVAL_SECONDS;
            cachedShadyGuy = null;

            InteractableShadyGuy fresh = null;
            foreach (var (_, obj) in spawnedObjects.GetAllSpawnedObjects())
            {
                var shadyGuy = obj != null ? obj.GetComponentInChildren<InteractableShadyGuy>() : null;
                if (shadyGuy == null || !shadyGuy.CanInteract())
                {
                    continue;
                }

                var id = shadyGuy.GetInstanceID();
                if (fresh == null && !blacklist.Contains(id))
                {
                    fresh = shadyGuy;
                }
            }

            cachedShadyGuy = fresh;
            return fresh;
        }

        private static readonly Dictionary<string, int> soughtKinds = [];

        /// <summary>Test only: the kind of interactable tried least so far. The way out of the stage comes last.</summary>
        internal static BaseInteractable FindUntried(ISpawnedObjectManagerService spawnedObjects)
        {
            if (Time.unscaledTime < nextShadyGuyScanTime || Time.unscaledTime - stageStartTime < 15f)
            {
                return null;
            }

            nextShadyGuyScanTime = Time.unscaledTime + SCAN_INTERVAL_SECONDS;

            BaseInteractable best = null;
            var bestCount = int.MaxValue;
            foreach (var (_, obj) in spawnedObjects.GetAllSpawnedObjects())
            {
                var found = obj != null && obj.activeInHierarchy ? obj.GetComponentInChildren<BaseInteractable>() : null;
                if (found == null || blacklist.Contains(found.GetInstanceID()) || !found.CanInteract() || LeavesStage(obj))
                {
                    continue;
                }

                var count = soughtKinds.GetValueOrDefault(KindOf(found));
                if (count < bestCount)
                {
                    best = found;
                    bestCount = count;
                }
            }

            if (best != null)
            {
                soughtKinds[KindOf(best)] = bestCount + 1;
            }

            return best;
        }

        private static string KindOf(BaseInteractable found) => found.gameObject.name.Replace("(Clone)", "").TrimEnd(' ', '(', ')', '0', '1', '2', '3', '4', '5', '6', '7', '8', '9');

        private static bool LeavesStage(GameObject obj)
            => obj.GetComponentInChildren<InteractablePortal>() != null
            || obj.GetComponentInChildren<InteractablePortalFinal>() != null
            || obj.GetComponentInChildren<InteractableBossSpawner>() != null
            || obj.GetComponentInChildren<InteractableBossSpawnerFinal>() != null
            || obj.GetComponentInChildren<InteractableReviver>() != null;

        internal static bool IsCloserToBot(Vector3 target, Vector3 bot, Vector3 owner)
            => (target - bot).sqrMagnitude < (target - owner).sqrMagnitude;

        /// <summary>Gives up on a target for the rest of the stage.</summary>
        internal static void Blacklist(BaseInteractable target)
        {
            if (target != null)
            {
                blacklist.Add(target.GetInstanceID());
            }

            cachedDetour = null;
        }

        /// <summary>Called on a stage transition: new map, new interactables.</summary>
        internal static void ResetStage()
        {
            stageStartTime = Time.unscaledTime;
            cachedShadyGuy = null;
            blacklist.Clear();
            cachedDetour = null;
            nextScanTime = 0f;
        }

        /// <summary>The nearest allowed chest or shrine within <paramref name="maxRange"/>, or null.</summary>
        internal static BaseInteractable FindDetour(Vector3 bot, Vector3 owner, float maxRange, DetectInteractables detect)
        {
            if (Time.unscaledTime < nextScanTime)
            {
                return cachedDetour != null && cachedDetour.CanInteract() ? cachedDetour : null;
            }

            nextScanTime = Time.unscaledTime + SCAN_INTERVAL_SECONDS;
            cachedDetour = null;
            if (detect == null)
            {
                return null;
            }

            // Not Physics.OverlapSphere directly: see Il2CppFindHelper.RuntimeOverlapSphere.
            var hits = Helpers.Il2CppFindHelper.RuntimeOverlapSphere(bot, maxRange, detect.whatIsInteractable);
            if (hits == null)
            {
                return null;
            }

            var bestDistance = float.MaxValue;
            foreach (var hit in hits)
            {
                var interactable = hit != null ? hit.GetComponentInParent<BaseInteractable>() : null;
                if (interactable == null
                    || blacklist.Contains(interactable.GetInstanceID())
                    || !IsAllowed(interactable.gameObject)
                    || !interactable.CanInteract())
                {
                    continue;
                }

                var position = interactable.transform.position;
                if (!IsCloserToBot(position, bot, owner))
                {
                    continue;
                }

                var distance = (position - bot).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    cachedDetour = interactable;
                }
            }

            return cachedDetour;
        }

        /// <summary>Test only (Duo Shrines). Not cached: called only until a shrine is picked.</summary>
        internal static ChargeShrine FindChargeShrine(Vector3 center, float range, DetectInteractables detect)
        {
            if (detect == null)
            {
                return null;
            }

            var hits = Helpers.Il2CppFindHelper.RuntimeOverlapSphere(center, range, detect.whatIsInteractable);
            if (hits == null)
            {
                return null;
            }

            ChargeShrine best = null;
            var bestDistance = float.MaxValue;
            foreach (var hit in hits)
            {
                var shrine = hit != null ? hit.GetComponentInParent<ChargeShrine>() : null;
                if (shrine == null || shrine.rewardGiven || blacklist.Contains(shrine.GetInstanceID()))
                {
                    continue;
                }

                var distance = (shrine.transform.position - center).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = shrine;
                }
            }

            return best;
        }

        private static bool IsAllowed(GameObject obj)
            => obj.GetComponent<InteractableChest>() != null
            || obj.GetComponent<ChargeShrine>() != null
            || obj.GetComponent<InteractableShrineMagnet>() != null
            || obj.GetComponent<InteractableShrineMoai>() != null
            || obj.GetComponent<InteractableShrineBalance>() != null
            || obj.GetComponent<InteractableShrineGreed>() != null
            || obj.GetComponent<InteractableShrineChallenge>() != null
            || obj.GetComponentInChildren<InteractableShadyGuy>() != null;

        /// <summary>The host's revive coffin that can still be used, or null.</summary>
        internal static InteractableReviver FindOwnerCoffin(uint ownerId, ISpawnedObjectManagerService spawnedObjects)
        {
            foreach (var (_, obj) in spawnedObjects.GetAllSpawnedObjects())
            {
                var reviver = obj != null ? obj.GetComponent<InteractableReviver>() : null;
                if (reviver != null && reviver.OwnerId == ownerId && reviver.CanInteract())
                {
                    return reviver;
                }
            }

            return null;
        }
    }
}
#endif
