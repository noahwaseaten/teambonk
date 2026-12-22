using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Actors;
using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Camera;
using Assets.Scripts.Game.Combat.EnemyDebuffs;
using Assets.Scripts.Managers;
using Assets.Scripts.Utility;
using Il2CppInterop.Runtime;
using TeamBonk.Common;
using TeamBonk.Common.Messages;
using TeamBonk.Helpers;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using UnityEngine;

namespace TeamBonk.Scripts.Interactables
{
    /// <summary>
    /// A fallen player's grave. It charges like one of the game's charge shrines (rules in <see cref="ReviveCharge"/>) and brings
    /// them back when full. The host charges it; the others are told how far it is. Nothing to press, and no extra enemy: the
    /// last one standing already has enough of those.
    /// </summary>
    public class InteractableReviver : BaseInteractable
    {
        private const float HelpRadius = 7f;
        private const float KillRadius = 14f;
        private const float FreezeRadius = 14f;
        private const float FreezeSeconds = 3f;
        private const float SendSeconds = 0.25f;

        /// <summary>From the game's charge shrine: shows where to stand.</summary>
        private static Mesh domeMesh;
        private static Material domeMaterial;

        /// <summary>The graves on this map, by the player they belong to.</summary>
        private static readonly Dictionary<uint, InteractableReviver> byOwner = new();

        private readonly ReviveCharge charge = new();
        private ISynchronizationService synchronizationService;
        private IPlayerManagerService playerManagerService;
        private IEnemyManagerService enemyManagerService;
        private INetTransport transport;
        private Il2CppSystem.Action<Enemy, DamageContainer> enemyDiedDelegate;
        private GameObject chargeFx;
        private GameObject explodeFx;
        private Material dome;
        private uint ownerId;
        private bool finished;
        private float nextSendAt;

        /// <summary>0 to 100.</summary>
        internal int Percent { get; private set; }

        /// <summary>Teammates standing in the ring.</summary>
        internal int Helpers { get; private set; }

        internal uint OwnerId => ownerId;

        internal static InteractableReviver Of(uint owner) => byOwner.TryGetValue(owner, out var found) && found != null ? found : null;

        /// <summary>The player left for good; nobody would come back from this grave.</summary>
        internal static void RemoveOf(uint owner)
        {
            var grave = Of(owner);
            if (grave != null)
            {
                GameObject.Destroy(grave.gameObject);
            }
        }

        internal static void OnProgress(ReviveProgress progress)
        {
            var grave = Of(progress.OwnerId);
            if (grave != null)
            {
                grave.Show(progress.Percent, progress.Helpers);
            }
        }

        protected void Awake()
        {
            synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
            playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
            enemyManagerService = Plugin.Services.GetService<IEnemyManagerService>();
            transport = Plugin.Services.GetService<INetTransport>();
        }

        public void Initialize(GameObject chargeFxPrefab, GameObject explodeFxPrefab, uint owner)
        {
            ownerId = owner;
            chargeFx = GameObject.Instantiate(chargeFxPrefab, transform);
            chargeFx.SetActive(false);
            explodeFx = GameObject.Instantiate(explodeFxPrefab, transform);
            explodeFx.SetActive(false);

            byOwner[ownerId] = this;
            AddMinimapArrow();
            try
            {
                AddRing();
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning($"[revive] no ring for the grave of {ownerId}: {ex.Message}");
            }

            if (synchronizationService.IsServerMode() == true)
            {
                enemyDiedDelegate = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<Enemy, DamageContainer>>(OnEnemyDied);
                Enemy.A_EnemyDied += enemyDiedDelegate;
            }
        }

        /// <summary>At the start of a stage. Kept from then on: the last boss's arena has no shrine to borrow from.</summary>
        internal static void FindDome()
        {
            var shrine = domeMaterial != null ? null : FindObjectOfType<ChargeShrine>(true);
            if (shrine == null)
            {
                return;
            }

            domeMesh = shrine.zoneRenderer.GetComponent<MeshFilter>().sharedMesh;
            domeMaterial = shrine.zoneRenderer.sharedMaterial;
            domeMesh.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            domeMaterial.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        }

        /// <summary>The charge shrine's dome, from red when empty to green when full.</summary>
        private void AddRing()
        {
            FindDome();
            if (domeMaterial == null)
            {
                Plugin.Log.LogInfo("[revive] no charge shrine seen yet; this grave has no dome.");
                return;
            }

            var ring = new GameObject("TeamBonkGraveRing");
            ring.transform.SetParent(transform, false);
            ring.transform.position = transform.position;
            ring.transform.rotation = Quaternion.identity;
            ring.transform.localScale = Vector3.one * (HelpRadius * 2f / transform.lossyScale.x);
            ring.AddComponent<MeshFilter>().sharedMesh = domeMesh;
            var renderer = ring.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = domeMaterial;
            dome = renderer.material; // a copy, so the shrines keep their colour
            Show(0, 0);
        }

        public override bool CanInteract() => false;

        public override bool Interact() => false;

        public override string GetInteractString() => "";

        /// <summary>Host.</summary>
        private void OnEnemyDied(Enemy enemy, DamageContainer dc)
        {
            if (!finished && enemy != null && Vector3.Distance(enemy.transform.position, transform.position) <= KillRadius)
            {
                charge.Kill((enemy.enemyFlag & EEnemyFlag.AnyBoss) != 0);
            }
        }

        protected void Update()
        {
            if (finished || MyTime.paused || synchronizationService.IsServerMode() != true)
            {
                return;
            }

            var helpers = CountHelpers();
            charge.Tick(Time.deltaTime, helpers);
            Show(Mathf.FloorToInt(charge.Progress * 100f), helpers);

            if (charge.IsFull)
            {
                Finish();
            }
            else if (Time.time >= nextSendAt)
            {
                nextSendAt = Time.time + SendSeconds;
                transport.SendToAllClients(new ReviveProgress { OwnerId = ownerId, Percent = (byte)Percent, Helpers = (byte)Helpers }, NetDelivery.Unreliable);
            }
        }

        private int CountHelpers() => playerManagerService.GetAllPlayersAlive().Count(p => p.ConnectionId != ownerId
            && PositionOf(p.ConnectionId) is { } at && Vector3.Distance(at, transform.position) <= HelpRadius);

        private Vector3? PositionOf(uint player)
        {
            if (playerManagerService.IsLocalConnectionId(player))
            {
                return GameManager.Instance.player.transform.position;
            }

            var model = playerManagerService.GetNetPlayerByNetplayId(player)?.Model;
            return model == null ? null : model.transform.position;
        }

        private void Show(int percent, int helpers)
        {
            Percent = percent;
            Helpers = helpers;
            if (chargeFx != null && chargeFx.activeSelf != helpers > 0)
            {
                chargeFx.SetActive(helpers > 0);
            }

            if (dome != null)
            {
                dome.SetColor("_MainColor", Color.Lerp(new Color(1f, 0.1f, 0.1f), new Color(0.2f, 1f, 0.3f), percent / 100f));
            }
        }

        private void Finish()
        {
            finished = true;
            synchronizationService.OnRespawn(ownerId, transform.position + new Vector3(0, 2f, 0));
            FreezeNearbyEnemies();
            Open(ownerId);
        }

        private const float LastChanceProgress = 0.5f;

        /// <summary>
        /// Host, when everybody is down: whoever is at least half way back returns at once, instead of the run ending with help
        /// seconds away. The grave is used up by it, so it cannot go on forever.
        /// </summary>
        internal static bool TryLastChance()
        {
            var best = byOwner.Values.Where(g => g != null && !g.finished && g.charge.Progress >= LastChanceProgress)
                .OrderByDescending(g => g.charge.Progress).FirstOrDefault();
            if (best == null)
            {
                return false;
            }

            Plugin.Log.LogInfo($"[revive] everybody is down; {best.ownerId} gets a last chance at {best.Percent}%.");
            best.Finish();
            return true;
        }

        /// <summary>The player is back: the grave bursts open. Runs on every machine.</summary>
        internal static void Open(uint owner)
        {
            var grave = Of(owner);
            if (grave == null)
            {
                return;
            }

            // Everyone counts their own: whoever stood by the grave brought them back.
            var me = GameManager.Instance.player;
            if (!grave.playerManagerService.IsLocalConnectionId(owner) && !me.IsDead()
                && Vector3.Distance(me.transform.position, grave.transform.position) <= HelpRadius)
            {
                TeamStats.Revives++;
            }

            if (grave.explodeFx != null)
            {
                grave.explodeFx.transform.SetParent(null, true);
                grave.explodeFx.SetActive(true);
                GameObject.Destroy(grave.explodeFx, 5f);
            }

            GameObject.Destroy(grave.gameObject);
        }

        /// <summary>Host: a moment to breathe for everybody at the grave. Clients see it as any other debuff.</summary>
        private void FreezeNearbyEnemies()
        {
            var frozen = 0;
            foreach (var (_, enemy) in enemyManagerService.GetAllRegisteredEnemies())
            {
                if (enemy == null || enemy.hp <= 0f || (enemy.enemyFlag & EEnemyFlag.AnyBoss) != 0
                    || Vector3.Distance(enemy.transform.position, transform.position) > FreezeRadius)
                {
                    continue;
                }

                enemy.AddDebuff(EDebuff.Freeze, new DamageContainer(0f, "Revive"), FreezeSeconds);
                frozen++;
            }

            Plugin.Log.LogInfo($"[revive] {ownerId} is back; {Helpers} helping, {frozen} enemies nearby frozen.");
        }

        protected void OnDestroy()
        {
            if (enemyDiedDelegate != null)
            {
                Enemy.A_EnemyDied -= enemyDiedDelegate;
            }

            if (dome != null)
            {
                Destroy(dome);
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
                Plugin.Log.LogWarning($"[revive] no minimap arrow for the grave of {ownerId}: {ex.Message}");
            }
        }

        private static MinimapCamera Minimap()
        {
            var player = GameManager.Instance == null ? null : GameManager.Instance.player;
            return player == null || player.minimapCamera == null ? null : player.minimapCamera.GetComponent<MinimapCamera>();
        }
    }
}
