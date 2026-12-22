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
    /// A fallen player's grave with a ring around it (rules in <see cref="ReviveCharge"/>). They dig from below, teammates in the ring
    /// pull, and enemies that die in the ring give their souls. The ring is the only border there is: what is inside counts. The
    /// host does the counting; the others are told.
    /// </summary>
    public class InteractableReviver : BaseInteractable
    {
        private const float RingRadius = 9f;
        /// <summary>A jump, or a step in the ground, does not leave the ring.</summary>
        private const float RingAbove = 15f;
        private const float RingBelow = 6f;
        private const float FreezeRadius = 14f;
        private const float FreezeSeconds = 3f;
        private const float SendSeconds = 0.25f;
        private const float BonkSeconds = 1f;
        private const float AloneHealth = 0.5f;
        private const float RescuerHeal = 0.25f;
        private const float AfterHitSeconds = 0.35f;
        private const float AfterMissSeconds = 0.9f;
        /// <summary>Of the bar the marker runs along.</summary>
        internal const float ZoneWidth = 0.22f;
        private const float ShakeSeconds = 0.25f;

        /// <summary>From the game's charge shrine: shows where to stand.</summary>
        private static Mesh domeMesh;
        private static Material domeMaterial;

        /// <summary>The graves on this map, by the player they belong to.</summary>
        private static readonly Dictionary<uint, InteractableReviver> byOwner = new();

        /// <summary>How often each player fell on this stage. Everybody counts along.</summary>
        private static readonly Dictionary<uint, int> falls = new();

        private static int lastStands;
        private static float lastStandSeenAt = -10f;

        /// <summary>Seconds left to dig somebody out while everybody is down; otherwise 0.</summary>
        internal static float LastStandLeft { get; private set; }

        private ReviveCharge charge = new();
        private ISynchronizationService synchronizationService;
        private IPlayerManagerService playerManagerService;
        private IEnemyManagerService enemyManagerService;
        private INetTransport transport;
        private Il2CppSystem.Action<Enemy, DamageContainer> enemyDiedDelegate;
        private GameObject explodeFx;
        private Material dome;
        private uint ownerId;
        private bool finished;
        private float nextSendAt;

        private Quaternion rest;
        private float shakeUntil;
        private float flashUntil;
        private float readyAt;
        private bool wasHeld = true; // the jump they fell in is not a dig
        private float heldSince;
        private float phase;
        private byte digs;
        private byte souls;
        private byte bonks;

        /// <summary>The fallen player's timing game, everything from 0 to 1 along the bar.</summary>
        internal float Marker => Mathf.PingPong(phase, 1f);

        /// <summary>The middle of the green.</summary>
        internal float Zone { get; private set; } = 0.5f;

        internal bool IsReady => Time.time >= readyAt;

        /// <summary>Hits in a row.</summary>
        internal int Streak { get; private set; }

        /// <summary>Which fall of this player on this stage it is.</summary>
        internal int Fall { get; private set; }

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
                LastStandLeft = progress.LastStand / 10f;
                if (grave.bonks != progress.Bonks)
                {
                    grave.bonks = progress.Bonks;
                    grave.Flash();
                }

                if (grave.digs != progress.Digs)
                {
                    grave.digs = progress.Digs;
                    grave.Shake();
                }

                // A few are enough to see what is happening. Over half of the range is an old message that came late.
                var more = (byte)(progress.Souls - grave.souls);
                for (var i = 0; i < (more < 128 ? Mathf.Min(more, 3) : 0); i++)
                {
                    var edge = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * (RingRadius * 0.8f);
                    GraveSoul.Fly(grave.transform.position + edge + Vector3.up, grave.transform.position, domeMesh, domeMaterial);
                }

                grave.souls = progress.Souls;
            }
        }

        protected void Awake()
        {
            synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
            playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
            enemyManagerService = Plugin.Services.GetService<IEnemyManagerService>();
            transport = Plugin.Services.GetService<INetTransport>();
        }

        public void Initialize(GameObject explodeFxPrefab, uint owner)
        {
            ownerId = owner;
            rest = transform.rotation;
            falls[owner] = Fall = falls.GetValueOrDefault(owner) + 1;
            charge = new ReviveCharge(Fall);

            // Nobody gets stuck on it, least of all the player who comes back in the middle of a crowd.
            foreach (var solid in Il2CppFindHelper.RuntimeGetComponentsInChildren<Collider>(gameObject, true))
            {
                solid.enabled = false;
            }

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

        /// <summary>At the start of every stage.</summary>
        internal static void StartStage()
        {
            falls.Clear();
            LastStandLeft = 0f;
            FindDome();
        }

        internal static void ResetRun()
        {
            falls.Clear();
            lastStands = 0;
            LastStandLeft = 0f;
        }

        /// <summary>Kept from the first stage on: the last boss's arena has no shrine to borrow from.</summary>
        private static void FindDome()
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
                Plugin.Log.LogInfo("[revive] no charge shrine seen yet; this grave gets a plain ring.");
                AddPlainRing();
                return;
            }

            var ring = new GameObject("TeamBonkGraveRing");
            ring.transform.SetParent(transform, false);
            ring.transform.position = transform.position;
            ring.transform.rotation = Quaternion.identity;
            ring.transform.localScale = Vector3.one * (RingRadius / domeMesh.bounds.extents.x / transform.lossyScale.x);
            ring.AddComponent<MeshFilter>().sharedMesh = domeMesh;
            var renderer = ring.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = domeMaterial;
            dome = renderer.material; // a copy, so the shrines keep their colour
            Paint();
        }

        /// <summary>The ring is the only thing that says where to stand, so there must be one on every map.</summary>
        private void AddPlainRing()
        {
            const int corners = 64;
            var line = new GameObject("TeamBonkGraveRing").AddComponent<LineRenderer>();
            line.transform.SetParent(transform, true);
            line.useWorldSpace = true;
            line.loop = true;
            line.widthMultiplier = 0.3f;
            line.positionCount = corners;
            for (var i = 0; i < corners; i++)
            {
                line.SetPosition(i, transform.position + (Quaternion.Euler(0f, i * 360f / corners, 0f) * Vector3.forward * RingRadius) + (Vector3.up * 0.4f));
            }

            dome = new Material(Shader.Find("Sprites/Default"));
            line.sharedMaterial = dome;
            Paint();
        }

        public override bool CanInteract() => false;

        public override bool Interact() => false;

        public override string GetInteractString() => "";

        /// <summary>Host.</summary>
        private void OnEnemyDied(Enemy enemy, DamageContainer dc)
        {
            if (!finished && enemy != null && IsInRing(enemy.transform.position))
            {
                souls++;
                if (domeMaterial != null)
                {
                    GraveSoul.Fly(enemy.transform.position + Vector3.up, transform.position, domeMesh, domeMaterial);
                }

                charge.Kill((enemy.enemyFlag & EEnemyFlag.AnyBoss) != 0);
            }
        }

        protected void Update()
        {
            if (finished || MyTime.paused)
            {
                return;
            }

            Paint();
            transform.rotation = Time.time < shakeUntil ? rest * Quaternion.Euler(0f, 5f * Mathf.Sin(Time.time * 60f), 0f) : rest;
            if (playerManagerService.IsLocalConnectionId(ownerId))
            {
                ReadDigging();
            }

            if (synchronizationService.IsServerMode() != true)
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
                transport.SendToAllClients(new ReviveProgress { OwnerId = ownerId, Percent = (byte)Percent, Helpers = (byte)Helpers, Digs = digs, Souls = souls, Bonks = bonks, LastStand = (byte)(LastStandLeft * 10f) }, NetDelivery.Unreliable);
            }
        }

        internal bool IsInRing(Vector3 at)
        {
            var from = at - transform.position;
            return from.y < RingAbove && from.y > -RingBelow && new Vector2(from.x, from.z).magnitude <= RingRadius;
        }

        /// <summary>
        /// A marker runs to and fro, a little faster with every hit, and a press on the green digs deepest. A miss costs time, so
        /// hammering is no use; holding the button works too, slowly.
        /// </summary>
        private void ReadDigging()
        {
            phase += Time.deltaTime * (0.9f + (0.08f * Mathf.Min(Streak, 5)));
            var isFree = !UiManager.Instance.pause.IsPaused() && !UiManager.Instance.encounterWindows.encounterInProgress;
            var isHeld = isFree && (MyInputManager.GetButton(MyInputManager.Jump) || MyInputManager.GetButton(MyInputManager.JumpBhop));
            var isPressed = isHeld && !wasHeld;
            wasHeld = isHeld;
            heldSince = isPressed ? Time.time : heldSince;
            if (!IsReady || !(isPressed || (isHeld && Time.time >= heldSince + AfterMissSeconds)))
            {
                return;
            }

            var hit = isPressed && Mathf.Abs(Marker - Zone) <= (ZoneWidth / 2f) + 0.02f;
            Streak = hit ? Streak + 1 : 0;
            readyAt = Time.time + (hit ? AfterHitSeconds : AfterMissSeconds);
            Shake();
            if (hit)
            {
                Zone = Marker < 0.5f ? Random.Range(0.55f, 0.85f) : Random.Range(0.15f, 0.45f); // never where the marker is now
                AudioManager.Instance.Bullseye();
            }
            else
            {
                Modal.MenuKit.PlaySelectSfx();
            }

            if (synchronizationService.IsServerMode() == true)
            {
                OnDug(ownerId, hit);
            }
            else
            {
                transport.SendToHost(new GraveDug { OwnerId = ownerId, Hit = hit }, NetDelivery.ReliableOrdered);
            }
        }

        /// <summary>Host.</summary>
        internal static void OnDug(uint owner, bool hit)
        {
            var grave = Of(owner);
            if (grave == null || grave.finished || !grave.charge.Dig(hit, LastStandLeft > 0f, out var bonk))
            {
                return;
            }

            grave.digs++;
            grave.Shake();
            if (bonk)
            {
                grave.bonks++;
                grave.Flash();
                grave.FreezeNearbyEnemies(RingRadius, BonkSeconds);
            }
        }

        private void Flash() => flashUntil = Time.time + ShakeSeconds;

        private void Shake() => shakeUntil = Time.time + ShakeSeconds;

        private int CountHelpers() => playerManagerService.GetAllPlayersAlive().Count(p => p.ConnectionId != ownerId
            && PositionOf(p.ConnectionId) is { } at && IsInRing(at));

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
        }

        /// <summary>Red when empty, green when full, and it beats while somebody stands in it.</summary>
        private void Paint()
        {
            if (dome != null)
            {
                var light = Helpers > 0 ? 1f + (0.35f * Mathf.Sin(Time.time * 7f)) : 1f;
                var colour = Time.time < flashUntil ? new Color(2f, 2f, 2f)
                    : Color.Lerp(new Color(1f, 0.1f, 0.1f), new Color(0.2f, 1f, 0.3f), Percent / 100f);
                dome.SetColor(dome.HasProperty("_MainColor") ? "_MainColor" : "_Color", new Color(colour.r * light, colour.g * light, colour.b * light, colour.a));
            }
        }

        private void Finish()
        {
            finished = true;
            var frozen = FreezeNearbyEnemies(FreezeRadius, FreezeSeconds);
            Plugin.Log.LogInfo($"[revive] {ownerId} is back after fall {Fall}; {Helpers} helping, {frozen} enemies nearby frozen.");
            synchronizationService.OnRespawn(ownerId, transform.position + new Vector3(0, 2f, 0), Helpers > 0 ? 1f : AloneHealth);
            Open(ownerId);
        }

        /// <summary>
        /// Host, again and again while everybody is down: the run is not over yet, they have a few seconds to dig somebody out. Fewer
        /// each time, so it cannot go on forever.
        /// </summary>
        internal static bool IsLastStand()
        {
            var isNew = Time.unscaledTime - lastStandSeenAt > 1f;
            var passed = MyTime.paused ? 0f : Time.unscaledTime - lastStandSeenAt;
            lastStandSeenAt = Time.unscaledTime;
            if (isNew)
            {
                LastStandLeft = ReviveCharge.LastStandSeconds(lastStands++);
                Plugin.Log.LogInfo($"[revive] everybody is down; last stand {lastStands}: {LastStandLeft:F0} s.");
            }
            else
            {
                LastStandLeft = Mathf.Max(0f, LastStandLeft - passed);
            }

            return LastStandLeft > 0f && byOwner.Values.Any(g => g != null);
        }

        /// <summary>Host, while somebody is alive. Not at once: an old message can make a fallen player look alive for a moment.</summary>
        internal static void EndLastStand()
        {
            if (Time.unscaledTime - lastStandSeenAt > 1f)
            {
                LastStandLeft = 0f;
            }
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
                && grave.IsInRing(me.transform.position))
            {
                TeamStats.Revives++;
                var health = me.inventory.playerHealth;
                health.Heal(health.maxHp * RescuerHeal, false);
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
        private int FreezeNearbyEnemies(float radius, float seconds)
        {
            var frozen = 0;
            foreach (var (_, enemy) in enemyManagerService.GetAllRegisteredEnemies())
            {
                if (enemy == null || enemy.hp <= 0f || (enemy.enemyFlag & EEnemyFlag.AnyBoss) != 0
                    || Vector3.Distance(enemy.transform.position, transform.position) > radius)
                {
                    continue;
                }

                enemy.AddDebuff(EDebuff.Freeze, new DamageContainer(0f, "Revive"), seconds);
                frozen++;
            }

            return frozen;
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

    /// <summary>What an enemy killed in the ring gives: a small light that flies into the grave.</summary>
    internal static class GraveSoul
    {
        private const float Seconds = 0.7f;
        private const float Radius = 0.35f;

        internal static void Fly(Vector3 from, Vector3 to, Mesh mesh, Material look)
        {
            if (mesh != null && look != null)
            {
                CoroutineRunner.Instance.Run(Run(from, to, mesh, look));
            }
        }

        private static System.Collections.IEnumerator Run(Vector3 from, Vector3 to, Mesh mesh, Material look)
        {
            var soul = new GameObject("TeamBonkGraveSoul");
            soul.transform.localScale = Vector3.one * (Radius / mesh.bounds.extents.x);
            soul.transform.position = from;
            soul.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = soul.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = look;
            var material = renderer.material; // a copy
            material.SetColor("_MainColor", new Color(0.7f, 1f, 1f));
            for (var t = 0f; t < 1f && soul != null; t += MyTime.paused ? 0f : Time.deltaTime / Seconds)
            {
                soul.transform.position = Vector3.Lerp(from, to, t * t) + (Vector3.up * (3f * Mathf.Sin(t * Mathf.PI)));
                yield return null;
            }

            if (soul != null)
            {
                Object.Destroy(soul);
            }

            Object.Destroy(material);
        }
    }
}
