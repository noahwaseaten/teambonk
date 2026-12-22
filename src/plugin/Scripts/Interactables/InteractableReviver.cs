using System.Collections.Generic;
using Assets.Scripts.Game.Combat.EnemyDebuffs;
using Assets.Scripts.Camera;
using Assets.Scripts.Actors;
using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Managers;
using Il2CppInterop.Runtime;
using TeamBonk.Helpers;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using System.Collections;
using UnityEngine;

namespace TeamBonk.Scripts.Interactables
{
    public class InteractableReviver : BaseInteractable
    {
        private bool hasInteracted = false;
        private GameObject chargeFx;
        private GameObject explodeFx;
        private Enemy spawned;
        private Material customMaterial;
        private Il2CppSystem.Action<Enemy, DamageContainer> enemyDiedDelegate;
        private ISynchronizationService synchronizationService;
        private IPlayerManagerService playerManagerService;
        private IEnemyManagerService enemyManagerService;
        private uint reviverId;
        private uint ownerId;
        private bool finished;
        private float usedAt;

        /// <summary>The ghost can fall out of the world or be cleared away without dying.</summary>
        private const float GhostMissingSeconds = 5f;

        /// <summary>
        /// The ghost fades on its own in this time. Beating it is faster, but a weak or busy team must not leave somebody watching
        /// for minutes: early in a run the fight alone took a single teammate 85 seconds.
        /// </summary>
        private const float FadeSeconds = 30f;

        private float nextFadeStep;

        /// <summary>At most this long until the owner is back; 0 before the ghost is there.</summary>
        internal int SecondsLeft => spawned == null || spawned.maxHp <= 0f ? 0 : Mathf.CeilToInt(FadeSeconds * spawned.hp / spawned.maxHp);

        /// <summary>Host. Health reaches the others with the usual enemy updates.</summary>
        private void Fade()
        {
            if (Time.time < nextFadeStep || synchronizationService.IsServerMode() != true)
            {
                return;
            }

            nextFadeStep = Time.time + 1f;
            var left = spawned.hp - (spawned.maxHp / FadeSeconds);
            if (left <= 0f)
            {
                spawned.EnemyDied(new DamageContainer(0f, "Revive"));
                return;
            }

            spawned.hp = left;
            spawned.controlHp = left;
            Enemy.A_HealthChange?.Invoke(spawned);
        }

        /// <summary>The coffins on this map, by the player they belong to.</summary>
        private static readonly System.Collections.Generic.Dictionary<uint, InteractableReviver> byOwner = new();

        internal static InteractableReviver Of(uint owner) => byOwner.TryGetValue(owner, out var found) && found != null ? found : null;

        /// <summary>Their ghost is out, and beating it brings them back.</summary>
        internal bool IsFightRunning => hasInteracted;

        /// <summary>The player left for good; nobody would come back from this coffin.</summary>
        internal static void RemoveOf(uint owner)
        {
            var coffin = Of(owner);
            if (coffin != null)
            {
                GameObject.Destroy(coffin.gameObject);
            }
        }

        /// <summary>Read by the test bot.</summary>
        internal uint OwnerId => ownerId;

        /// <summary>Null until spawned. Read by the test bot.</summary>
        internal Enemy SpawnedGhost => spawned;


        protected void Awake()
        {
            synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
            playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
            enemyManagerService = Plugin.Services.GetService<IEnemyManagerService>();
        }

        public void SetSpawnedEnemy(Enemy enemy)
        {
            spawned = enemy;

            var renderers = Il2CppFindHelper.RuntimeGetComponentsInChildren<Renderer>(enemy.gameObject, true);

            foreach (var r in renderers)
            {
                if (r.gameObject.name == "Render")
                {
                    Material[] mats = [customMaterial];
                    Il2CppFindHelper.RuntimeSetSharedMaterials(r, mats);

                    enemy.enemyData.material = customMaterial;
                }
            }
        }

        public void Initialize(GameObject chargeFxPrefab, GameObject explodeFxPrefab, Material mat, uint reviverid, uint ownerId)
        {
            reviverId = reviverid;
            this.ownerId = ownerId;

            chargeFx = GameObject.Instantiate(chargeFxPrefab, this.transform);
            chargeFx.SetActive(false);
            explodeFx = GameObject.Instantiate(explodeFxPrefab, this.transform);
            explodeFx.SetActive(false);

            customMaterial = mat;
            byOwner[ownerId] = this;
            AddMinimapArrow();

            enemyDiedDelegate = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<Enemy, DamageContainer>>(OnEnemyDied);
            Enemy.A_EnemyDied += enemyDiedDelegate;
        }

        /// <summary>FIX 1/6: the owner may have disconnected; fall back to the id rather than throw.</summary>
        public string GetFullName()
        {
            var owner = playerManagerService.GetPlayer(ownerId);
            return owner != null ? $"{owner.Name} Ghost" : $"Player {ownerId} Ghost";
        }

        public override bool CanInteract()
        {
            return !hasInteracted;
        }

        public override string GetInteractString()
        {
            var owner = playerManagerService.GetPlayer(ownerId);
            return owner != null ? $"Revive {owner.Name}" : "Revive";
        }

        private void OnEnemyDied(Enemy enemy, DamageContainer dc)
        {
            if (spawned != null && enemy == spawned)
            {
                Finish();
            }
        }

        protected void Update()
        {
            var ghostIsOut = spawned != null && spawned.gameObject.activeInHierarchy;
            if (!hasInteracted || finished || ghostIsOut)
            {
                usedAt = Time.time;
                if (hasInteracted && !finished)
                {
                    Fade();
                }

                return;
            }

            // Without a ghost nobody could ever finish the revive, so its loss counts as a win.
            if (Time.time - usedAt > GhostMissingSeconds)
            {
                Plugin.Log.LogWarning($"[revive] the ghost of {ownerId} is gone without being beaten; reviving them anyway.");
                Finish();
            }
        }

        protected void OnDestroy()
        {
            if (enemyDiedDelegate != null)
            {
                Enemy.A_EnemyDied -= enemyDiedDelegate;
            }

            if (byOwner.TryGetValue(ownerId, out var current) && current == this)
            {
                byOwner.Remove(ownerId);
            }

            // The scene may be going down with us.
            try
            {
                Minimap()?.RemoveArrow(transform);
            }
            catch (System.Exception)
            {
                // PruneDeadArrows gets it.
            }
        }

        /// <summary>The grave has its own icon on the minimap; this points the way while it is off the edge.</summary>
        private void AddMinimapArrow()
        {
            try
            {
                Minimap()?.AddArrow(transform, new Color(1f, 0.25f, 0.2f));
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning($"[revive] no minimap arrow for the coffin of {ownerId}: {ex.Message}");
            }
        }

        private static MinimapCamera Minimap()
        {
            var player = GameManager.Instance == null ? null : GameManager.Instance.player;
            return player == null || player.minimapCamera == null ? null : player.minimapCamera.GetComponent<MinimapCamera>();
        }

        /// <summary>The player is back: the grave bursts open. Runs on every machine.</summary>
        internal static void Open(uint owner)
        {
            var coffin = Of(owner);
            if (coffin == null)
            {
                return;
            }

            // Or the next boss made from this pooled enemy would carry the ghost's name.
            if (coffin.spawned != null)
            {
                coffin.enemyManagerService.RemoveReviverEnemy_Name(coffin.spawned);
            }

            if (coffin.explodeFx != null)
            {
                coffin.explodeFx.transform.SetParent(null, true);
                coffin.explodeFx.SetActive(true);
                GameObject.Destroy(coffin.explodeFx, 5f);
            }

            GameObject.Destroy(coffin.gameObject);
        }

        private const float BurstRadius = 14f;
        private const float BurstFreezeSeconds = 3f;

        /// <summary>Host: a moment to breathe for the revived player and whoever fought for them. Clients see it as any other debuff.</summary>
        private void FreezeNearbyEnemies()
        {
            var frozen = 0;
            foreach (var (_, enemy) in enemyManagerService.GetAllRegisteredEnemies())
            {
                if (enemy == null || enemy.hp <= 0f || (enemy.enemyFlag & EEnemyFlag.AnyBoss) != 0
                    || Vector3.Distance(enemy.transform.position, transform.position) > BurstRadius)
                {
                    continue;
                }

                enemy.AddDebuff(EDebuff.Freeze, new DamageContainer(0f, "Revive"), BurstFreezeSeconds);
                frozen++;
            }

            Plugin.Log.LogInfo($"[revive] {ownerId} is back; {frozen} enemies nearby frozen.");
        }

        private void Finish()
        {
            var isServer = synchronizationService.IsServerMode() ?? false;

            if (!isServer || finished)
            {
                return;
            }

            finished = true;

            var respawnPosition = this.gameObject.transform.position + new Vector3(0, 2f, 0);

            synchronizationService.OnRespawn(ownerId, respawnPosition);
            FreezeNearbyEnemies();
            Open(ownerId);
        }

        public override bool Interact()
        {
            if (hasInteracted) return false;
            hasInteracted = true;
            Plugin.Log.LogInfo($"[revive] OB-53: coffin for {ownerId} used; revive fight starting.");

            this.gameObject.GetComponent<Collider>().enabled = false;

            var meshRenderers = Il2CppFindHelper.RuntimeGetComponentsInChildren<MeshRenderer>(this.gameObject, true);
            foreach (var mr in meshRenderers)
            {
                mr.enabled = false;
            }

            var transforms = Il2CppFindHelper.RuntimeGetComponentsInChildren<Transform>(this.gameObject, true);

            foreach (var t in transforms)
            {
                if (t.gameObject.name.Contains("Beam"))
                {
                    t.gameObject.SetActive(false);
                }
            }

            chargeFx.SetActive(true);

            var isHost = synchronizationService.IsServerMode() ?? false;

            if (isHost)
            {
                CoroutineRunner.Instance.Run(SpawnEnemy());
            }


            return true;
        }

        private IEnumerator SpawnEnemy()
        {
            yield return new WaitForSeconds(0.5f);

            chargeFx.SetActive(false);

            // FIX 2/6: these statics are read on every enemy spawn, so always clear them. No yield inside this try.
            Enemy enemy = null;
            try
            {
                Plugin.Instance.CurrentReviver = reviverId;
                Plugin.Instance.CurrentReviverOwner = ownerId;
                enemy = EnemyManager.Instance.SpawnBoss(Actors.Enemies.EEnemy.GhostGrave4, 0, EEnemyFlag.Boss, this.transform.position, 2f);
                enemyManagerService.AddReviverEnemy_Name(enemy, GetFullName());
            }
            finally
            {
                Plugin.Instance.CurrentReviver = null;
                Plugin.Instance.CurrentReviverOwner = null;
            }

            if (enemy == null)
            {
                Plugin.Log.LogWarning("Reviver failed to spawn its ghost; skipping decoration.");
                yield break;
            }

            var renderers = Il2CppFindHelper.RuntimeGetComponentsInChildren<Renderer>(enemy.gameObject, true);

            foreach (var r in renderers)
            {
                if (r.gameObject.name == "Render")
                {
                    Material[] mats = [customMaterial];
                    Il2CppFindHelper.RuntimeSetSharedMaterials(r, mats);

                    enemy.enemyData.material = customMaterial;
                }
            }

            spawned = enemy;

            yield return null;
        }
    }
}
