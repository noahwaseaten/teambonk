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
    /// A fallen player's grave, which works like the game's charge shrine (rules in <see cref="ReviveCharge"/>): teammates in the ring
    /// fill it. The fallen player can dig, and enemies that die in the ring give their souls. The ring is the only border there is: what is inside counts. The
    /// host does the counting; the others are told.
    /// </summary>
    public class InteractableReviver : BaseInteractable
    {
        /// <summary>The dome gets wider, not higher, or it would be in front of everything.</summary>
        private const float DomeHeight = 9f;
        private const float StoneRoom = 6f;
        /// <summary>The beam shows the way from afar. From closer than this it is only behind everything on the screen.</summary>
        private const float BeamRoom = 12f;
        /// <summary>A jump, or a step in the ground, does not leave the ring.</summary>
        private const float RingAbove = 18f;
        private const float RingBelow = 6f;
        private const float FreezeRadius = 14f;
        private const float FreezeSeconds = 3f;
        private const float SendSeconds = 0.25f;
        private const float TapSeconds = 0.18f;
        private const float HoldSeconds = 0.45f;
        private const float CircleHeight = 3.2f;
        private const float CircleSize = 1.8f;
        private const float DigVolume = 0.5f;
        private const float ShakeSeconds = 0.25f;

        /// <summary>The graves on this map, by the player they belong to.</summary>
        private static readonly Dictionary<uint, InteractableReviver> byOwner = new();

        private static int lastStands;
        private static float lastStandSeenAt = -10f;

        /// <summary>Seconds left to dig somebody out while everybody is down; otherwise 0.</summary>
        internal static float LastStandLeft { get; private set; }

        /// <summary>How much of the time for it is left, 1 to 0.</summary>
        internal static float LastStandTotal => ReviveCharge.LastStandSeconds(Mathf.Max(0, lastStands - 1));

        /// <summary>There is no other after this one.</summary>
        internal static bool IsFinalStand => lastStands >= ReviveCharge.LastStands;

        private const int Corners = 64;

        private readonly ReviveCharge charge = new();
        // ponytail: everybody works it out from the shared run clock; send it with the grave if somebody who rejoins next to an old one ever minds
        private float ringRadius;
        private MeshRenderer domeRenderer;
        private Renderer[] stone = [];
        private Renderer[] beams = [];
        private bool isStoneShown = true;
        private ISynchronizationService synchronizationService;
        private IPlayerManagerService playerManagerService;
        private IEnemyManagerService enemyManagerService;
        private INetTransport transport;
        private Il2CppSystem.Action<Enemy, DamageContainer> enemyDiedDelegate;
        private GameObject explodeFx;
        private Transform circle;
        private UnityEngine.UI.Image fill;
        private AudioSource startSound;
        private AudioSource loopSound;
        private AudioSource abortSound;
        private AudioSource digSound;
        private bool wasCharging;
        private Material edge;
        private Material bright;
        private Material dome;
        private GraveGhost ghost;
        private const float SteepestGround = 0.6f; // the upward part of its normal
        private const int BumpCorners = 4; // a bump this many corners wide is not worth following
        private readonly Vector3[] corners = new Vector3[Corners];
        private LineRenderer line;
        private LineRenderer doneLine;
        private GameObject wall;
        private Material light;
        private GameObject glow;
        private GameObject pluses;
        private uint ownerId;
        private bool finished;
        private float nextSendAt;

        private Quaternion rest;
        private float shakeUntil;
        private float dugAt;
        private bool wasHeld = true; // the jump they fell in is not a dig
        private byte digs;
        private byte souls;

        /// <summary>From 0 to 1, without the steps in which it arrives.</summary>
        internal float Shown { get; private set; }

        /// <summary>0 to 100.</summary>
        internal int Percent { get; private set; }

        /// <summary>Teammates standing in the ring.</summary>
        internal int Helpers { get; private set; }

        internal uint OwnerId => ownerId;

        internal float RingRadius => ringRadius;

        internal static InteractableReviver Of(uint owner) => byOwner.TryGetValue(owner, out var found) && found != null ? found : null;

        /// <summary>
        /// For who watches from above. From inside a dome is a coloured wall across the whole screen, and a stone is all black: whoever
        /// goes down a ring's width from a teammate has the camera right in their own.
        /// </summary>
        internal static void HideAround(Vector3 camera)
        {
            foreach (var grave in byOwner.Values)
            {
                if (grave == null)
                {
                    continue;
                }

                var from = camera - grave.transform.position;
                var metres = from.y > DomeHeight * 2f ? float.MaxValue : new Vector2(from.x, from.z).magnitude;
                if (grave.domeRenderer != null)
                {
                    grave.domeRenderer.enabled = metres > grave.ringRadius + 1f;
                }

                foreach (var beam in grave.beams.Where(p => p != null))
                {
                    beam.enabled = LastStandLeft <= 0f && metres > grave.ringRadius + BeamRoom;
                }

                if (grave.isStoneShown != metres > StoneRoom)
                {
                    grave.isStoneShown = !grave.isStoneShown;
                    foreach (var part in grave.stone.Where(p => p != null))
                    {
                        part.enabled = grave.isStoneShown;
                    }
                }
            }
        }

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
                lastStands = progress.LastStandNumber;
                if (grave.digs != progress.Digs)
                {
                    grave.digs = progress.Digs;
                    grave.Shake();
                }

                // A few are enough to see what is happening. Over half of the range is an old message that came late.
                var more = (byte)(progress.Souls - grave.souls);
                for (var i = 0; i < (more < 128 ? Mathf.Min(more, 3) : 0); i++)
                {
                    var edge = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * (grave.ringRadius * 0.8f);
                    GraveSoul.Fly(grave.transform.position + edge + Vector3.up, grave.transform.position, ShrineParts.Dome, ShrineParts.DomeLook);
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
            ringRadius = ReviveCharge.RingRadius(MyTime.runTimer);
            rest = transform.rotation;

            stone = Il2CppFindHelper.RuntimeGetComponentsInChildren<Renderer>(gameObject, false).Where(p => p.enabled && !p.name.StartsWith("MinimapIcon")).ToArray();
            foreach (var icon in stone.Where(p => p.name.StartsWith("AltarIcon")))
            {
                icon.gameObject.SetActive(false); // the big "!" of something to press E at, which this is not
            }

            // Nobody gets stuck on it, least of all the player who comes back in the middle of a crowd.
            foreach (var solid in Il2CppFindHelper.RuntimeGetComponentsInChildren<Collider>(gameObject, true))
            {
                solid.enabled = false;
            }

            explodeFx = GameObject.Instantiate(explodeFxPrefab, transform);
            explodeFx.SetActive(false);

            foreach (var particles in Il2CppFindHelper.RuntimeGetComponentsInChildren<ParticleSystem>(gameObject, true).Where(p => p.name.StartsWith("Beam")))
            {
#pragma warning disable CS0618 // see AddGlow
                particles.startColor = PlayerColours.Of(ownerId);
#pragma warning restore CS0618
                particles.Clear();
                particles.Play();
            }

            beams = stone.Where(p => p.name.StartsWith("Beam")).ToArray();
            stone = stone.Except(beams).ToArray();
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
            LastStandLeft = 0f;
            try
            {
                ShrineParts.Find();
            }
            catch (System.Exception ex)
            {
                // Only looks. The rest of the stage's start comes after this and must not be lost with it.
                Plugin.Log.LogWarning($"[revive] cannot borrow the charge shrine's look: {ex.Message}");
            }
        }

        internal static void ResetRun()
        {
            lastStands = 0;
            LastStandLeft = 0f;
            ReviveSpeed.Reset();
        }

        /// <summary>The charge shrine's dome, circle and sounds.</summary>
        private void AddRing()
        {
            AddEdge();
            ShrineParts.Find();
            AddGlow();
            if (ShrineParts.DomeLook == null)
            {
                Plugin.Log.LogInfo("[revive] no charge shrine seen yet; this grave has no dome.");
                return;
            }

            var ring = new GameObject("TeamBonkGraveRing");
            ring.transform.SetParent(transform, false);
            ring.transform.position = transform.position;
            ring.transform.rotation = Quaternion.identity;
            ring.transform.localScale = new Vector3(ringRadius, DomeHeight, ringRadius) / (ShrineParts.Dome.bounds.extents.x * transform.lossyScale.x);
            ring.AddComponent<MeshFilter>().sharedMesh = ShrineParts.Dome;
            dome = new Material(ShrineParts.DomeLook);
            dome.SetColor("_MainColor", PlayerColours.Of(ownerId));
            domeRenderer = ring.AddComponent<MeshRenderer>();
            domeRenderer.sharedMaterial = dome;

            var canvas = new GameObject("TeamBonkGraveCircle").AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            circle = canvas.transform;
            circle.position = transform.position + (Vector3.up * CircleHeight);
            fill = ShrineParts.AddCircle(circle, CircleSize);

            var isMine = playerManagerService.IsLocalConnectionId(ownerId);
            startSound = ShrineParts.Sound(ShrineParts.Start, transform.position, isMine);
            loopSound = ShrineParts.Sound(ShrineParts.Loop, transform.position, isMine);
            abortSound = ShrineParts.Sound(ShrineParts.Abort, transform.position, isMine);
            digSound = ShrineParts.Sound(ShrineParts.Start, transform.position, isMine);
            digSound.volume *= DigVolume;

            var owner = playerManagerService.GetPlayer(ownerId);
            if (owner != null)
            {
                ghost = new GraveGhost((ECharacter)owner.Character, transform.position, PlayerColours.Of(ownerId));
            }
        }

        /// <summary>As at a shrine: it starts, hums higher and higher, and dies away when everybody has left the ring.</summary>
        private void PlayCharging()
        {
            if (loopSound == null)
            {
                return;
            }

            if (MyTime.paused)
            {
                loopSound.Pause();
                return;
            }

            var isCharging = Helpers > 0;
            loopSound.pitch = Mathf.Lerp(ShrineParts.LowPitch, ShrineParts.HighPitch, Shown);
            if (isCharging && !loopSound.isPlaying)
            {
                loopSound.Play();
            }

            if (isCharging != wasCharging)
            {
                wasCharging = isCharging;
                (isCharging ? startSound : abortSound).Play();
                if (!isCharging)
                {
                    loopSound.Stop();
                }
            }
        }

        /// <summary>
        /// The ring a Beacon puts around a shrine, in the colour of who lies here, but on the ground: its own two pieces are flat, on a
        /// slope half in the air and half in the hill. Only its small plus signs stay, and come with a helper.
        /// </summary>
        private void AddGlow()
        {
            if (ShrineParts.Ring == null)
            {
                return;
            }

            glow = GameObject.Instantiate(ShrineParts.Ring, transform.position + (Vector3.up * 0.05f), Quaternion.identity);
            glow.name = "TeamBonkGraveGlow";
            glow.transform.localScale = Vector3.one * ringRadius;
            var colour = PlayerColours.Of(ownerId);
            foreach (var particles in Il2CppFindHelper.RuntimeGetComponentsInChildren<ParticleSystem>(glow, true))
            {
#pragma warning disable CS0618 // main.startColor takes a type that does not load at run time
                particles.startColor = colour;
#pragma warning restore CS0618
                if (particles.name == "HealLoop")
                {
                    pluses = particles.gameObject;
                    pluses.SetActive(false);
                    continue;
                }

                var renderer = particles.GetComponent<ParticleSystemRenderer>();
                renderer.enabled = false;
                if (particles.transform == glow.transform)
                {
                    light = new Material(renderer.sharedMaterial);
                }
            }

            glow.SetActive(true);
            AddDoneLine();
            if (light != null)
            {
                light.SetColor("_Tint", colour);
                wall = GroundWall.Build(corners, transform.position, light);
            }
        }

        /// <summary>
        /// Two lines on the ground, one all the way around and one that fills it up: they follow slopes, in which the glow disappears, and
        /// the dome cannot be seen from the inside.
        /// </summary>
        private void AddEdge()
        {
            edge = new Material(Shader.Find("Sprites/Default"));
            var height = transform.position.y;
            for (var i = 0; i < Corners; i++)
            {
                var at = transform.position + (Quaternion.Euler(0f, i * 360f / Corners, 0f) * Vector3.forward * ringRadius);
                // From a little above the last corner: from higher up it finds the tops of the trees.
                var from = new Vector3(at.x, height + 2f, at.z);
                // Up a cliff or over an edge it goes on as before.
                if (Physics.Raycast(from, Vector3.down, out var ground, 2f + RingBelow, GameManager.Instance.whatIsGround) && ground.normal.y > SteepestGround)
                {
                    height = ground.point.y;
                }

                at.y = height;
                corners[i] = at + (Vector3.up * 0.4f);
            }

            // Slopes and steps, but not up and down again over every rock and hole.
            var heights = corners.Select(c => c.y).ToArray();
            for (var i = 0; i < Corners; i++)
            {
                corners[i].y = Enumerable.Range(i - BumpCorners, (BumpCorners * 2) + 1).Select(n => heights[(n + Corners) % Corners]).OrderBy(y => y).ElementAt(BumpCorners);
            }

            var colour = PlayerColours.Of(ownerId);
            line = AddLine();
            line.loop = true;
            line.widthMultiplier = 0.2f;
            line.startColor = line.endColor = new Color(colour.r, colour.g, colour.b, 0.45f);
            line.positionCount = Corners;
            for (var i = 0; i < Corners; i++)
            {
                line.SetPosition(i, corners[i]);
            }

        }

        /// <summary>In the glowing material of the ring itself.</summary>
        private void AddDoneLine()
        {
            var glowing = Il2CppFindHelper.RuntimeGetComponentsInChildren<Renderer>(ShrineParts.Ring, true).First(r => r.name == "IceRing").sharedMaterial;
            bright = new Material(glowing);
            bright.SetTexture("_TextureSample", Texture2D.whiteTexture);
            line.sharedMaterial = bright;
            doneLine = AddLine();
            doneLine.sharedMaterial = bright;
            doneLine.widthMultiplier = 0.4f;
            doneLine.startColor = doneLine.endColor = Color.Lerp(PlayerColours.Of(ownerId), Color.white, 0.3f);
            doneLine.positionCount = 0;
        }

        private LineRenderer AddLine()
        {
            var line = new GameObject("TeamBonkGraveRing").AddComponent<LineRenderer>();
            line.transform.SetParent(transform, true);
            line.useWorldSpace = true;
            line.sharedMaterial = edge;
            return line;
        }

        private void ShowProgress()
        {
            if (doneLine != null)
            {
                var shown = doneLine.positionCount;
                var count = Mathf.RoundToInt(Shown * Corners);
                count = count == 0 ? 0 : count + 1;
                if (count != shown)
                {
                    doneLine.positionCount = count;
                    for (var i = shown; i < count; i++)
                    {
                        doneLine.SetPosition(i, corners[i % Corners] + (Vector3.up * 0.05f));
                    }
                }
            }

            ghost?.Tick(Shown, Helpers > 0, Mathf.Clamp01((shakeUntil - Time.time) / ShakeSeconds));
            if (pluses != null && pluses.activeSelf != Helpers > 0)
            {
                pluses.SetActive(Helpers > 0);
            }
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
                if (ShrineParts.DomeLook != null)
                {
                    GraveSoul.Fly(enemy.transform.position + Vector3.up, transform.position, ShrineParts.Dome, ShrineParts.DomeLook);
                }

                charge.Kill((enemy.enemyFlag & EEnemyFlag.AnyBoss) != 0);
            }
        }

        protected void Update()
        {
            PlayCharging();
            if (finished || MyTime.paused)
            {
                return;
            }

            Shown = Mathf.Lerp(Shown, Percent / 100f, Time.deltaTime * 10f);
            ShowProgress();
            if (fill != null)
            {
                fill.fillAmount = Shown;
                circle.rotation = GameManager.Instance.playerCamera.camera.transform.rotation;
                circle.gameObject.SetActive(LastStandLeft <= 0f && !playerManagerService.IsLocalConnectionId(ownerId)); // there the bar says it
            }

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
            charge.Tick(Time.deltaTime, helpers, HelpSpeed());
            Show(Mathf.FloorToInt(charge.Progress * 100f), helpers);

            if (charge.IsFull)
            {
                Finish();
            }
            else if (Time.time >= nextSendAt)
            {
                nextSendAt = Time.time + SendSeconds;
                transport.SendToAllClients(new ReviveProgress { OwnerId = ownerId, Percent = (byte)Percent, Helpers = (byte)Helpers, Digs = digs, Souls = souls, LastStand = (byte)(LastStandLeft * 10f), LastStandNumber = (byte)Mathf.Min(lastStands, 255) }, NetDelivery.Unreliable);
            }
        }

        internal bool IsInRing(Vector3 at)
        {
            var from = at - transform.position;
            return from.y < RingAbove && from.y > -RingBelow && new Vector2(from.x, from.z).magnitude <= ringRadius;
        }

        /// <summary>Tapping is fastest; holding works too.</summary>
        private void ReadDigging()
        {
            var isFree = !UiManager.Instance.pause.IsPaused() && !UiManager.Instance.encounterWindows.encounterInProgress;
            var isHeld = isFree && (MyInputManager.GetButton(MyInputManager.Jump) || MyInputManager.GetButton(MyInputManager.JumpBhop));
            var isPressed = isHeld && !wasHeld;
            wasHeld = isHeld;
            if (!isHeld || Time.time < dugAt + (isPressed ? TapSeconds : HoldSeconds))
            {
                return;
            }

            dugAt = Time.time;
            if (synchronizationService.IsServerMode() == true)
            {
                OnDug(ownerId);
            }
            else
            {
                transport.SendToHost(new GraveDug { OwnerId = ownerId }, NetDelivery.ReliableOrdered);
            }
        }

        /// <summary>Host.</summary>
        internal static void OnDug(uint owner)
        {
            var grave = Of(owner);
            if (grave != null && !grave.finished && grave.charge.Dig(LastStandLeft > 0f, ReviveSpeed.Of(owner)))
            {
                grave.digs++;
                grave.Shake();
            }
        }

        private void Shake()
        {
            shakeUntil = Time.time + ShakeSeconds;
            if (digSound != null)
            {
                digSound.pitch = Mathf.Lerp(0.8f, ShrineParts.HighPitch, Shown);
                digSound.Play();
            }
        }

        private int CountHelpers()
        {
            var count = 0;
            foreach (var player in playerManagerService.GetAllPlayersAlive())
            {
                count += IsHelping(player.ConnectionId) ? 1 : 0;
            }

            return count;
        }

        private bool IsHelping(uint player) => player != ownerId && PositionOf(player) is { } at && IsInRing(at);

        /// <summary>Of the fastest one in the ring.</summary>
        private float HelpSpeed()
        {
            var best = 1f;
            foreach (var player in playerManagerService.GetAllPlayersAlive())
            {
                best = IsHelping(player.ConnectionId) ? Mathf.Max(best, ReviveSpeed.Of(player.ConnectionId)) : best;
            }

            return best;
        }

        /// <summary>What revive speed adds at this moment.</summary>
        internal string BonusText
        {
            get
            {
                var speed = Helpers > 0 ? HelpSpeed() : LastStandLeft > 0f ? 1f : ReviveSpeed.Of(ownerId);
                return speed > 1f ? $"  +{(speed - 1f) * 100f:F0}% speed" : "";
            }
        }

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

        private void Finish()
        {
            finished = true;
            var frozen = FreezeNearbyEnemies(FreezeRadius, FreezeSeconds);
            Plugin.Log.LogInfo($"[revive] {ownerId} is back; {Helpers} helping, {frozen} enemies nearby frozen.");
            synchronizationService.OnRespawn(ownerId, transform.position + new Vector3(0, 2f, 0));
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

            if (LastStandLeft > 0f && grave.playerManagerService.IsLocalConnectionId(owner))
            {
                Banner.ShowNews(new Banner.Message
                {
                    Title = "You got up!",
                    Colour = Modal.MenuKit.Green,
                    Detail = "Now save your team",
                    Players = [owner],
                }, 3f);
            }

            if (grave.synchronizationService.IsServerMode() != true)
            {
                LastStandLeft = 0f; // somebody is up again, and with the last grave gone no message would say so
            }

            // Everyone counts their own: whoever stood by the grave brought them back.
            var me = GameManager.Instance.player;
            if (!grave.playerManagerService.IsLocalConnectionId(owner) && !me.IsDead()
                && grave.IsInRing(me.transform.position))
            {
                TeamStats.Revives++;
            }

            if (ShrineParts.Burst != null)
            {
                GameObject.Destroy(GameObject.Instantiate(ShrineParts.Burst, grave.transform.position, Quaternion.identity), 5f);
                var done = ShrineParts.Sound(ShrineParts.Complete, grave.transform.position, grave.playerManagerService.IsLocalConnectionId(owner));
                done.Play();
                GameObject.Destroy(done.gameObject, 4f);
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

            if (edge != null)
            {
                Destroy(edge);
            }

            foreach (var look in new[] { bright, dome, light })
            {
                if (look != null)
                {
                    Destroy(look);
                }
            }

            ghost?.Remove();
            if (glow != null)
            {
                Destroy(glow);
            }

            if (wall != null)
            {
                Destroy(wall.GetComponent<MeshFilter>().sharedMesh);
                Destroy(wall);
            }

            if (circle != null)
            {
                Destroy(circle.gameObject);
            }

            foreach (var sound in new[] { startSound, loopSound, abortSound, digSound })
            {
                if (sound != null)
                {
                    Destroy(sound.gameObject);
                }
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
