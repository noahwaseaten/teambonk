// Debug-only test tooling. See docs/netplay/05-local-testing.md.
#if DEBUG
using System.Linq;
using Assets.Scripts.Actors.Player;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Interactables;
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>
    /// TB_REVIVESCENE, to film a revive: the guest falls and digs, the host comes to help. Then both fall, and the guest digs out alone.
    /// </summary>
    public partial class BotController
    {
        private static readonly bool reviveScene = System.Environment.GetEnvironmentVariable("TB_REVIVESCENE") == "1";
        /// <summary>TB_LASTSTAND: both fall, the guest gets up at the last moment, falls again, and both are too slow. With 2 the host first helps the guest up, on a slope.</summary>
        private static readonly bool lastStandScene = System.Environment.GetEnvironmentVariable("TB_LASTSTAND") is "1" or "2";
        private static readonly int helpFirst = System.Environment.GetEnvironmentVariable("TB_LASTSTAND") == "2" ? 1 : 0;
        private int sceneFalls;
        private float sceneAt = -1f;
        private bool scenePlaced;

        private static readonly bool beaconScene = System.Environment.GetEnvironmentVariable("TB_BEACONSCENE") == "1";
        private ChargeShrine beaconShrine;
        private float beaconAt;
        private bool beaconDone;

        /// <summary>TB_BEACONSCENE: both stand by the same shrine, and it is completed in front of them.</summary>
        private bool TickBeaconScene(MyPlayer me)
        {
            var other = playerManagerService.GetAllSpawnedNetPlayers().FirstOrDefault(p => p != null && p.Model != null);
            if (other == null || Time.timeSinceLevelLoad < (IsAutoHost ? 8f : 11f))
            {
                return false;
            }

            BotInput.Move = Vector2.zero;
            BotInput.Jump = false;
            if (beaconShrine == null)
            {
                beaconShrine = BotTargets.FindChargeShrine(IsAutoHost ? me.transform.position : other.Model.transform.position, 400f, detect);
                if (beaconShrine == null)
                {
                    return true;
                }

                var center = beaconShrine.transform.position;
                var spot = GroundUnder(center + (IsAutoHost ? Vector3.forward : Vector3.right) * 13f, center, 3f);
                me.transform.position = spot;
                me.playerMovement.rb.position = spot;
                me.playerMovement.rb.velocity = Vector3.zero;
                beaconAt = Time.time;
                Plugin.Log.LogInfo($"[bot] beacon scene at {center}.");
            }

            if (IsAutoHost && !beaconDone && Time.time - beaconAt > 9f)
            {
                beaconDone = true;
                beaconShrine.Complete();
            }

            var look = Quaternion.LookRotation(beaconShrine.transform.position - GameManager.Instance.playerCamera.camera.transform.position).eulerAngles;
            look.x = look.x > 180f ? look.x - 360f : look.x;
            me.playerInput.desiredCameraRotation = look;
            me.playerInput.cameraRotation = look;
            if (!loggedShrine && beaconShrine.healingZone.activeSelf)
            {
                loggedShrine = true;
                Plugin.Log.LogInfo($"[look] zone colour {beaconShrine.zoneColor} start {beaconShrine.startColor}");
                foreach (var renderer in Il2CppFindHelper.RuntimeGetComponentsInChildren<Renderer>(beaconShrine.healingZone, true).Append(beaconShrine.zoneRenderer))
                {
                    var material = renderer.sharedMaterial;
                    var shader = material.shader;
                    var values = string.Join(" ", Enumerable.Range(0, shader.GetPropertyCount()).Select(i => (Name: shader.GetPropertyName(i), Type: shader.GetPropertyType(i))).Select(p =>
                        p.Name + "=" + (p.Type == UnityEngine.Rendering.ShaderPropertyType.Color ? material.GetColor(p.Name).ToString()
                        : p.Type is UnityEngine.Rendering.ShaderPropertyType.Float or UnityEngine.Rendering.ShaderPropertyType.Range ? material.GetFloat(p.Name).ToString("F2")
                        : p.Type == UnityEngine.Rendering.ShaderPropertyType.Texture ? material.GetTexture(p.Name)?.name : "?")));
                    Plugin.Log.LogInfo($"[look] {renderer.name} on {renderer.gameObject.activeInHierarchy} at {renderer.transform.position} bounds {renderer.bounds.size} scale {renderer.transform.lossyScale} turned {renderer.transform.eulerAngles} mesh {renderer.GetComponent<MeshFilter>()?.sharedMesh?.name} material {material.name} shader {shader.name}: {values}");
                }
            }

            return true;
        }

        private int graveFrames;

        private bool TickReviveScene(MyPlayer me)
        {
            if (beaconScene)
            {
                return TickBeaconScene(me);
            }

            if (ringTour)
            {
                return TickRingTour(me);
            }

            var other = reviveScene ? playerManagerService.GetAllSpawnedNetPlayers().FirstOrDefault(p => p != null && p.Model != null) : null;
            if (other == null || Time.timeSinceLevelLoad < (IsAutoHost ? 8f + (helpFirst * 2f) : 8f))
            {
                BotInput.Move = helpFirst == 1 ? Vector2.zero : BotInput.Move;
                return helpFirst == 1 && reviveScene;
            }

            BotInput.Move = Vector2.zero;
            BotInput.Jump = false;
            var mine = InteractableReviver.Of(playerManagerService.GetLocalPlayer().ConnectionId);
            var theirs = InteractableReviver.Of(other.ConnectionId);
            var pictures = System.Environment.GetEnvironmentVariable("TB_PICTURES");
            if ((mine ?? theirs) != null && ++graveFrames is 60 or 200 or 400 && pictures != null)
            {
                CoroutineRunner.Instance.Run(OwnShot.TakeOwn(System.IO.Path.Combine(pictures, $"grave-{(IsAutoHost ? "host" : "guest")}-{graveFrames}.want")));
            }

            if (mine != null)
            {
                sceneAt = -1f;
                var isHelped = helpFirst == 1 && !IsAutoHost && sceneFalls == 1;
                var isDigging = !lastStandScene || isHelped || InteractableReviver.LastStandLeft is > 0f and < 8.6f;
                var speed = isHelped ? 2.5f : !lastStandScene || (!IsAutoHost && sceneFalls == 1 + helpFirst) ? 4.5f : IsAutoHost ? 1.5f : 1.9f;
                BotInput.Jump = (!IsAutoHost || lastStandScene) && isDigging && Time.time * speed % 1f < 0.5f;
                return true;
            }

            sceneAt = sceneAt < 0f || (IsAutoHost && theirs != null && sceneAt < 100000f && !scenePlaced) ? Time.time : sceneAt;
            if (lastStandScene && (IsAutoHost ? helpFirst == 0 && theirs != null && Time.time - sceneAt > 2f : (sceneFalls == 1 || sceneFalls == 1 + helpFirst) && theirs != null && Time.time - sceneAt > 5f))
            {
                Fall(me);
            }
            else if (IsAutoHost)
            {
                TickRescuer(me, other.Model.transform.position, other.ConnectionId);
            }
            else if (helpFirst == 1 && ringSpots == null)
            {
                FindSpots();
                var here = me.transform.position;
                me.transform.position = ringSpots.Where(s => s.Rough is > 3.5f and < 6.5f).OrderBy(s => InTheWay(s.At)).ThenBy(s => (s.At - here).sqrMagnitude).First().At + (Vector3.up * 0.5f);
                me.playerMovement.rb.position = me.transform.position;
                me.playerMovement.rb.velocity = Vector3.zero;
            }
            else if (sceneFalls == 0 ? Time.time - sceneAt > 6f : sceneFalls == 1 && theirs != null && !lastStandScene)
            {
                Fall(me);
            }

            return true;
        }

        /// <summary>TB_RINGTOUR: a grave on one uneven spot after the other, seen from two sides, to look at its ring. The number is for its touch.</summary>
        private static readonly bool ringTour = System.Environment.GetEnvironmentVariable("TB_RINGTOUR") != null;
        private System.Collections.Generic.List<(Vector3 At, float Rough)> ringSpots;
        private int ringShown = -1;
        private float ringAt;
        private GameObject ringGrave;

        /// <summary>Trees, towers and cliffs around a spot, which would stand in front of the camera.</summary>
        private static int InTheWay(Vector3 spot) => Enumerable.Range(0, 24).Count(i => Physics.Raycast(spot + (Vector3.up * 4f), Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward, 26f))
            + (3 * Enumerable.Range(0, 24).Count(i => GroundUnder(spot + (Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward * 16f), spot, 3.5f) == spot)); // or on top of a rock

        private void FindSpots()
        {
            ringSpots = [];
            for (var x = -200; x <= 200; x += 10)
            {
                for (var z = -200; z <= 200; z += 10)
                {
                    if (!Physics.Raycast(new Vector3(x, 200f, z), Vector3.down, out var middle, 400f, GameManager.Instance.whatIsGround) || middle.normal.y < 0.7f)
                    {
                        continue;
                    }

                    var heights = Enumerable.Range(0, 16).Select(i => middle.point + (Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward * 10f))
                        .Select(p => Physics.Raycast(p + (Vector3.up * 6f), Vector3.down, out var hit, 14f, GameManager.Instance.whatIsGround) ? hit.point.y : middle.point.y - 8f).ToArray();
                    ringSpots.Add((middle.point, heights.Max() - heights.Min()));
                }
            }

            // From nearly flat to the worst.
            ringSpots = ringSpots.OrderBy(s => s.Rough).ToList();
        }

        private bool TickRingTour(MyPlayer me)
        {
            var other = playerManagerService.GetAllSpawnedNetPlayers().FirstOrDefault(p => p != null && p.Model != null);
            if (!IsAutoHost || other == null || Time.timeSinceLevelLoad < 8f)
            {
                return false;
            }

            BotInput.Move = Vector2.zero;
            BotInput.Jump = false;
            if (ringSpots == null)
            {
                FindSpots();
                ringSpots = Enumerable.Range(0, 8).Select(i => ringSpots[Mathf.Min(ringSpots.Count - 1, (int)(ringSpots.Count * (0.25f + (i * 0.1f))))]).ToList();
            }

            var now = Time.time;
            if (ringShown < 0 || now - ringAt > 4f)
            {
                ringAt = now;
                ringShown++;
                if (ringGrave != null)
                {
                    Object.Destroy(ringGrave);
                }

                if (ringShown < ringSpots.Count)
                {
                    var (at, rough) = ringSpots[ringShown];
                    me.transform.position = at + (Vector3.up * 40f);
                    me.playerMovement.rb.position = me.transform.position;
                    me.playerMovement.rb.isKinematic = true;
                    ringGrave = Object.Instantiate(EffectManager.Instance.desertGraves[0], at, Quaternion.Euler(-90f, 0f, 0f));
                    var fx = Object.Instantiate(ringGrave.GetComponent<InteractableDesertGrave>().explodeFx, ringGrave.transform);
                    ringGrave.AddComponent<InteractableReviver>().Initialize(fx, other.ConnectionId);
                    for (var i = 0; i < 8; i++)
                    {
                        InteractableReviver.OnDug(other.ConnectionId);
                    }

                    Plugin.Log.LogInfo($"[bot] ring {ringShown} at {System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}: {rough:F1} m up and down.");
                }
            }

            return true;
        }

        /// <summary>After the game's own camera.</summary>
        public void LateUpdate()
        {
            TickDeathWatch();
            if (ringGrave == null)
            {
                return;
            }

            var camera = GameManager.Instance.playerCamera;
            var look = Quaternion.Euler(Time.time - ringAt < 2f ? 24f : 38f, Time.time - ringAt < 2f ? 20f : 200f, 0f);
            var eye = ringSpots[ringShown].At + (Vector3.up * 2f) + (look * Vector3.back * 21f);
            camera.transform.SetPositionAndRotation(eye, look);
            camera.camera.transform.SetPositionAndRotation(eye, look);
            InteractableReviver.HideAround(eye);
        }

        private float theyFellAt = -1f;
        private float theyRoseAt = -1f;

        private void TickRescuer(MyPlayer me, Vector3 friend, uint friendId)
        {
            var theirs = InteractableReviver.Of(friendId); // not a parameter: Il2CppInterop cannot register a method that takes one
            if (!scenePlaced)
            {
                if (helpFirst == 1 && theirs == null)
                {
                    return; // the guest has yet to go to the slope
                }

                scenePlaced = true;
                var spot = friend;
                for (var i = 0; i < 16; i++)
                {
                    var side = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
                    var ground = GroundUnder(friend + (side * 16f), friend, 3f);
                    if (ground != friend && (helpFirst == 0 || Mathf.Abs(ground.y - friend.y) < 2.5f) && !Physics.Raycast(friend + (Vector3.up * 2f), ground - friend, 16f, GameManager.Instance.whatIsGround))
                    {
                        spot = ground;
                        break;
                    }
                }

                Plugin.Log.LogInfo($"[bot] scene: {Vector3.Distance(spot, friend):F0} m away.");
                me.transform.position = spot;
                me.playerMovement.rb.position = spot;
            }

            if (theirs != null)
            {
                theyFellAt = theyFellAt < 0f ? Time.time : theyFellAt;
                friend = theirs.transform.position;
                if (Time.time - theyFellAt > (helpFirst == 1 ? 4f : 8f))
                {
                    if (helpFirst == 0)
                    {
                        SteerTo(me, friend + ((me.transform.position - friend).normalized * 5f), friend);
                    }
                    else if (Vector3.Distance(me.transform.position, friend) > 7f)
                    {
                        BotInput.Move = Vector2.up; // the camera looks at the grave
                    }
                }
            }
            else if (theyFellAt > 0f && sceneFalls == 0)
            {
                theyRoseAt = theyRoseAt < 0f ? Time.time : theyRoseAt;
                if (Time.time - theyRoseAt > 6f)
                {
                    Fall(me);
                }
                else if (helpFirst == 1 && Time.time - theyRoseAt > 1.5f)
                {
                    BotInput.Move = Vector3.Distance(me.transform.position, friend) < 24f ? Vector2.down : Vector2.zero; // so that the two graves stand apart
                }
            }

            var look = Quaternion.LookRotation(friend + (Vector3.up * 2f) - GameManager.Instance.playerCamera.camera.transform.position).eulerAngles;
            look.x = helpFirst == 1 ? 16f : look.x > 180f ? look.x - 360f : look.x;
            me.playerInput.desiredCameraRotation = look;
            me.playerInput.cameraRotation = look;
        }

        private void Fall(MyPlayer me)
        {
            sceneFalls++;
            sceneAt = -1f;
            Plugin.Log.LogInfo($"[bot] scene: falls, {sceneFalls}.");
            var shot = $"down-{(IsAutoHost ? "host" : "guest")}-{sceneFalls}";
            CoroutineRunner.Instance.Run(Shoot());
            System.Collections.IEnumerator Shoot()
            {
                yield return new WaitForSecondsRealtime(3f);
                OwnShot.Take(shot);
            }

            var health = me.inventory.playerHealth;
            health.shield = 0f;
            health.hp = 0;
            health.PlayerDied();
        }

        private static bool loggedShrine;

        /// <summary>What the game's own charge shrine shows and plays, to build on.</summary>
        internal static void LogShrine()
        {
            var shrine = reviveScene && !loggedShrine ? Object.FindObjectOfType<ChargeShrine>(true) : null;
            if (shrine == null)
            {
                return;
            }

            loggedShrine = true;
            string Path(Transform t) => t == null ? "" : Path(t.parent) + "/" + t.name;
            void Tree(Transform t, int depth)
            {
                var audio = t.GetComponent<AudioSource>();
                var parts = (t.GetComponent<ParticleSystem>() != null ? "particles " : "") + (t.GetComponent<Renderer>() != null ? "renderer " : "")
                    + (t.GetComponent<Collider>() != null ? "collider " : "") + (t.GetComponent<Canvas>() != null ? "canvas " : "")
                    + (t.GetComponent<UnityEngine.UI.Graphic>() is { } g ? $"graphic {g.rectTransform.rect.size} {g.color} " : "")
                    + (audio != null ? $"audio {audio.clip?.name} {audio.volume} {audio.playOnAwake}" : "");
                Plugin.Log.LogInfo($"[look] {new string(' ', depth * 2)}{t.name} active {t.gameObject.activeSelf} scale {t.localScale.x:F3} [{parts}]");
                for (var i = 0; i < t.childCount && depth < 5; i++)
                {
                    Tree(t.GetChild(i), depth + 1);
                }
            }

            Tree(shrine.transform, 0);
            var circle = shrine.circleProgress;
            Plugin.Log.LogInfo($"[look] circle {Path(circle.transform)} sprite {circle.sprite?.name} type {circle.type} fill {circle.fillMethod} color {circle.color} size {circle.rectTransform.rect.size} canvas {circle.canvas?.renderMode}");
            Tree(shrine.circleParent.transform, 0);
            foreach (var (name, audio) in new[] { ("start", shrine.audioStart), ("loop", shrine.audioLoop), ("complete", shrine.audioComplete), ("abort", shrine.audioAbort) })
            {
                Plugin.Log.LogInfo($"[look] {name}: {audio?.clip?.name} {audio?.clip?.length} s volume {audio?.volume} spatial {audio?.spatialBlend} pitch {audio?.pitch} loop {audio?.loop}");
            }

            Plugin.Log.LogInfo($"[look] pitch {shrine.pitchStart} to {shrine.pitchEnd}, particles {shrine.finishParticles?.name}, charge time {shrine.chargeTime}");
            var alert = Object.FindObjectOfType<AlertUi>(true);
            Plugin.Log.LogInfo($"[look] alert {Path(alert?.transform)} font {alert?.t_alert?.font?.name} size {alert?.t_alert?.fontSize} colours {alert?.swarmColor} {alert?.swarmFinalColor}");
            var text = Object.FindObjectOfType<HealthUI>(true)?.t_hp;
            Plugin.Log.LogInfo($"[look] hud font {text?.font?.name} size {text?.fontSize} at {Path(text?.transform)}");
            var grave = EffectManager.Instance.desertGraves[0].GetComponent<InteractableDesertGrave>();
            Plugin.Log.LogInfo($"[look] grave charge {grave.chargeFx?.name} explode {grave.explodeFx?.name}");
            Tree(grave.transform, 0);
            if (grave.chargeFx != null) { Tree(grave.chargeFx.transform, 0); }
            if (grave.explodeFx != null) { Tree(grave.explodeFx.transform, 0); }
        }
    }
}
#endif
