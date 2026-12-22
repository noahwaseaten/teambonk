// Debug-only test tooling. See docs/netplay/05-local-testing.md.
#if DEBUG
using System.Linq;
using Assets.Scripts.Actors.Player;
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
        private int sceneFalls;
        private float sceneAt = -1f;
        private bool scenePlaced;
        private int sceneDigs;

        private bool TickReviveScene(MyPlayer me)
        {
            var other = reviveScene ? playerManagerService.GetAllSpawnedNetPlayers().FirstOrDefault(p => p != null && p.Model != null) : null;
            if (other == null || Time.timeSinceLevelLoad < 8f)
            {
                return false;
            }

            BotInput.Move = Vector2.zero;
            BotInput.Jump = false;
            var mine = InteractableReviver.Of(playerManagerService.GetLocalPlayer().ConnectionId);
            var theirs = InteractableReviver.Of(other.ConnectionId);
            if (mine != null)
            {
                sceneAt = -1f;
                BotInput.Jump = !IsAutoHost && PressesNow(mine.Marker - mine.Zone, mine.IsReady);
                return true;
            }

            sceneAt = sceneAt < 0f || (IsAutoHost && theirs != null && sceneAt < 100000f && !scenePlaced) ? Time.time : sceneAt;
            if (IsAutoHost)
            {
                TickRescuer(me, other.Model.transform.position, other.ConnectionId);
            }
            else if (sceneFalls == 0 ? Time.time - sceneAt > 6f : sceneFalls == 1 && theirs != null)
            {
                Fall(me);
            }

            return true;
        }

        private float theyFellAt = -1f;
        private float theyRoseAt = -1f;

        private void TickRescuer(MyPlayer me, Vector3 friend, uint friendId)
        {
            var theirs = InteractableReviver.Of(friendId); // not a parameter: Il2CppInterop cannot register a method that takes one
            if (!scenePlaced)
            {
                scenePlaced = true;
                var spot = friend;
                for (var i = 0; i < 16; i++)
                {
                    var side = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
                    var ground = GroundUnder(friend + (side * 16f), friend, 3f);
                    if (ground != friend && !Physics.Raycast(friend + Vector3.up, side, 16f, GameManager.Instance.whatIsGround))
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
                if (Time.time - theyFellAt > 8f)
                {
                    SteerTo(me, friend + ((me.transform.position - friend).normalized * 5f), friend);
                }
            }
            else if (theyFellAt > 0f && sceneFalls == 0)
            {
                theyRoseAt = theyRoseAt < 0f ? Time.time : theyRoseAt;
                if (Time.time - theyRoseAt > 6f)
                {
                    Fall(me);
                }
            }

            var look = Quaternion.LookRotation(friend + (Vector3.up * 2f) - GameManager.Instance.playerCamera.camera.transform.position).eulerAngles;
            look.x = look.x > 180f ? look.x - 360f : look.x;
            me.playerInput.desiredCameraRotation = look;
            me.playerInput.cameraRotation = look;
        }

        private void Fall(MyPlayer me)
        {
            sceneFalls++;
            sceneAt = -1f;
            Plugin.Log.LogInfo($"[bot] scene: falls, {sceneFalls}.");
            var health = me.inventory.playerHealth;
            health.shield = 0f;
            health.hp = 0;
            health.PlayerDied();
        }

        /// <summary>Times it like a player who is good at it: now and then a press goes wrong.</summary>
        private bool PressesNow(float off, bool isReady)
        {
            var aims = sceneFalls < 2 && sceneDigs % 6 == 4 ? Mathf.Abs(off) > 0.25f : Mathf.Abs(off) < 0.1f;
            if (!isReady || !aims)
            {
                return false;
            }

            sceneDigs++;
            return true;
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
