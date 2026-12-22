using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Camera;
using Assets.Scripts.Inventory__Items__Pickups.Interactables;
using Assets.Scripts.Utility;
using TeamBonk.Common.Messages;
using TeamBonk.Configuration;
using TeamBonk.Scripts.Modal;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using TMPro;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// The middle mouse button shows the team what you are looking at. A boss, chest, shrine or altar near the crosshair is what was
    /// meant, then any enemy, then the spot on the ground. It gets an outline and a label; an enemy is followed. A controller has no button
    /// to spare: there it is the interact button, which does nothing in the open field.
    /// </summary>
    internal static class Ping
    {
        private const float ShowSeconds = 6f;
        private const float CooldownSeconds = 1f;
        private const float Range = 120f;
        private const float ThingDegrees = 5f;
        private const float BigEnemyDegrees = 5f;
        private const float EnemyDegrees = 2.5f;
        private const float SnapMetres = 2f;
        private const float SamePlaceMetres = 4f;
        private const float EdgeMargin = 90f;

        private static readonly Color EnemyColour = new(1f, 0.35f, 0.3f);

        private static readonly Dictionary<uint, (GameObject Spot, uint EnemyId)> shown = [];

        /// <summary>By outline: how many pings show it, and what it looked like before the first.</summary>
        private static readonly Dictionary<int, (int Pings, bool WasOn, Color Colour, float Width)> lit = [];

        private static float nextAt;
        private static bool wasFree;

        private static IPlayerManagerService Players => Plugin.Services.GetRequiredService<IPlayerManagerService>();
        private static IEnemyManagerService Enemies => Plugin.Services.GetRequiredService<IEnemyManagerService>();

        /// <summary>Every frame of a run.</summary>
        internal static void Tick()
        {
            if (!IsPressed() || Time.unscaledTime < nextAt || Players.IsAlone || Target() is not { } target)
            {
                return;
            }

            nextAt = Time.unscaledTime + CooldownSeconds;
            var ping = new PlayerPinged
            {
                OwnerId = Players.GetLocalPlayer().ConnectionId,
                Position = Quantizer.Quantize(target.Position),
                EnemyId = target.EnemyId,
            };
            var transport = Plugin.Services.GetRequiredService<INetTransport>();
            if (Plugin.Services.GetRequiredService<ISynchronizationService>().IsServerMode() == true)
            {
                transport.SendToAllClients(ping, NetDelivery.ReliableOrdered);
            }
            else
            {
                transport.SendToHost(ping, NetDelivery.ReliableOrdered);
            }

            Show(ping);
        }

        private static bool IsPressed()
        {
            if (Input.GetKeyDown(ModConfig.PingKey.Value) && TeamVote.IsPlaying())
            {
                return true;
            }

            // Both this frame and the last, as in TeamVote: the press that opened a chest is not a ping.
            var isFree = TeamVote.UsesInteract && !TeamVote.IsOpen && TeamVote.IsButtonFree();
            var isPressed = isFree && wasFree && MyInputManager.GetButtonDown(MyInputManager.Interact);
            wasFree = isFree;
            return isPressed;
        }

        private static (Vector3 Position, uint EnemyId)? Target()
        {
            var camera = GameManager.Instance.playerCamera.camera.transform;
            (Vector3, uint)? target = null;
            var best = float.MaxValue;
            foreach (var thing in Il2CppFindHelper.FindAll<BaseInteractable>())
            {
                var to = thing.transform.position + Vector3.up - camera.position;
                var angle = Vector3.Angle(camera.forward, to);
                if (angle < ThingDegrees && angle < best && to.magnitude < Range && IsWorthShowing(thing) && thing.CanInteract())
                {
                    best = angle;
                    target = (thing.transform.position, 0);
                }
            }

            // In a crowd some enemy is always nearest to the crosshair, so an ordinary one counts only when nothing else was meant.
            (Vector3, uint)? ordinary = null;
            var bestOrdinary = float.MaxValue;
            foreach (var (id, enemy) in Enemies.GetAllRegisteredEnemies())
            {
                if (enemy == null || enemy.IsDead())
                {
                    continue;
                }

                var to = enemy.GetCenterPosition() - camera.position;
                var distance = to.magnitude;
                var angle = Vector3.Angle(camera.forward, to);
                var isBig = enemy.IsBoss() || enemy.IsElite();
                var reach = (isBig ? BigEnemyDegrees : EnemyDegrees) + (Mathf.Atan2(enemy.GetHeight() / 2f, distance) * Mathf.Rad2Deg);
                if (distance > Range || angle > reach || angle >= (isBig ? best : bestOrdinary)
                    || Physics.Raycast(camera.position, to, distance, GameManager.Instance.whatIsGround))
                {
                    continue;
                }

                if (isBig)
                {
                    best = angle;
                    target = (enemy.transform.position, id);
                }
                else
                {
                    bestOrdinary = angle;
                    ordinary = (enemy.transform.position, id);
                }
            }

            return target ?? ordinary ?? Ground(camera);
        }

        private static (Vector3, uint)? Ground(Transform camera)
        {
            (Vector3, uint)? spot = null;
            var nearest = Range;
            foreach (var hit in Il2CppFindHelper.RuntimeSphereCastAll(new Ray(camera.position, camera.forward), 0.1f, Range, ~GameManager.Instance.whatIsPlayer))
            {
                if (hit.collider != null && !hit.collider.isTrigger && hit.distance > 0f && hit.distance < nearest && !hit.collider.CompareTag("Player"))
                {
                    nearest = hit.distance;
                    spot = (hit.point, 0);
                }
            }

            return spot;
        }

        /// <summary>Pots stand everywhere.</summary>
        private static bool IsWorthShowing(BaseInteractable thing) => thing.GetComponent<InteractablePot>() == null;

        internal static void Show(PlayerPinged ping)
        {
            if (GameManager.Instance == null || GameManager.Instance.player == null || UiManager.Instance == null)
            {
                return;
            }

            var position = Quantizer.Dequantize(ping.Position);
            foreach (var (owner, old) in shown)
            {
                // One per player, and one per target: two labels in the same place cannot be read.
                if (old.Spot != null && (owner == ping.OwnerId || (old.EnemyId == ping.EnemyId
                    && (ping.EnemyId != 0 || Vector3.Distance(old.Spot.transform.position, position) < SamePlaceMetres))))
                {
                    UnityEngine.Object.Destroy(old.Spot);
                }
            }

            var spot = new GameObject("TeamBonkPing");
            spot.transform.position = position;
            shown[ping.OwnerId] = (spot, ping.EnemyId);

            var enemy = ping.EnemyId == 0 ? null : Enemies.GetEnemyById(ping.EnemyId);
            var thing = ping.EnemyId == 0 ? ThingAt(spot.transform.position) : null;
            var name = enemy != null ? enemy.enemyData.GetName() : thing != null ? NameOf(thing) : "Look here";
            var text = $"{Players.GetPlayer(ping.OwnerId)?.Name}: {name}";
            Plugin.Log.LogDebug($"[ping] {text}");
            CoroutineRunner.Instance.Run(Run(spot, text, thing, enemy, ping.EnemyId));
        }

        private static BaseInteractable ThingAt(Vector3 position)
        {
            var best = SnapMetres;
            BaseInteractable found = null;
            foreach (var thing in Il2CppFindHelper.FindAll<BaseInteractable>())
            {
                var distance = Vector3.Distance(thing.transform.position, position);
                if (distance < best && IsWorthShowing(thing) && !string.IsNullOrEmpty(thing.GetDebugName()))
                {
                    best = distance;
                    found = thing;
                }
            }

            return found;
        }

        /// <summary>The game's names are those of its statistics: "Chests".</summary>
        private static string NameOf(BaseInteractable thing)
        {
            var name = thing.GetDebugName();
            return name.EndsWith('s') && !name.EndsWith("ss") ? name[..^1] : name;
        }

        private static IEnumerator Run(GameObject spot, string text, BaseInteractable thing, Enemy enemy, uint enemyId)
        {
            var colour = enemyId != 0 ? EnemyColour : thing != null ? MenuKit.Yellow : Color.white;
            var isEnemy = enemy != null;
            var isThing = thing != null;
            var couldBeUsed = isThing && thing.CanInteract();
            var height = isEnemy ? enemy.GetHeight() + 0.5f : 2.5f;

            var label = new GameObject("TeamBonkPingLabel").AddComponent<TextMeshProUGUI>();
            label.transform.SetParent(UiManager.Instance.encounterWindows.transform.parent, false);
            label.transform.SetAsFirstSibling(); // under windows
            label.rectTransform.sizeDelta = new Vector2(500f, 80f);
            label.richText = false; // players choose their names
            label.raycastTarget = false;
            label.fontSize = 28f;
            label.alignment = TextAlignmentOptions.Center;
            label.color = colour;
            label.outlineColor = Color.black;
            label.outlineWidth = 0.25f;

            // A diamond that stands on the spot, under the words.
            var pointer = MenuKit.Box(label.transform, "Pointer", 240f, 84f, 20f, 20f, colour);
            pointer.pivot = new Vector2(0.5f, 0.5f);
            pointer.localRotation = Quaternion.Euler(0f, 0f, 45f);
            var pointerImage = pointer.GetComponent<UnityEngine.UI.RawImage>();

            var minimap = GameManager.Instance.player.minimapCamera == null ? null : GameManager.Instance.player.minimapCamera.GetComponent<MinimapCamera>();
            if (minimap != null)
            {
                minimap.AddArrow(spot.transform, colour);
            }

            MenuKit.PlaySelectSfx();
            var outline = Light(OutlineOf(thing, enemy), colour);

            var metres = -1;
            for (var t = 0f; t < ShowSeconds; t += Time.unscaledDeltaTime)
            {
                // The stage ended, or the same player pointed at something else.
                if (spot == null || label == null || GameManager.Instance == null || GameManager.Instance.player == null)
                {
                    break;
                }

                // Dead, opened or used up: nothing to look at any more. A dead enemy's body is used again for the next one.
                if ((isEnemy && (enemy == null || Enemies.GetEnemyById(enemyId) != enemy || enemy.IsDead()))
                    || (isThing && (thing == null || (couldBeUsed && !thing.CanInteract()))))
                {
                    break;
                }

                if (isEnemy)
                {
                    spot.transform.position = enemy.transform.position;
                }

                if (outline != null)
                {
                    // Walking up to a thing and away again switches its outline off.
                    outline.enabled = true;
                    outline.OutlineWidth = 4f + (4f * Mathf.PingPong(t * 2f, 1f));
                }

                var now = Mathf.RoundToInt(Vector3.Distance(GameManager.Instance.player.transform.position, spot.transform.position));
                if (now != metres)
                {
                    metres = now;
                    label.text = $"{text}\n{metres} m";
                }

                Place(label.rectTransform, spot.transform.position + (Vector3.up * height));
                label.transform.localScale = Vector3.one * (1f + (0.6f * Mathf.Clamp01(1f - (t / 0.2f))));
                label.alpha = Mathf.Clamp01(ShowSeconds - t);
                pointerImage.color = new Color(colour.r, colour.g, colour.b, label.alpha);
                yield return null;
            }

            Unlight(outline, thing);
            if (label != null)
            {
                UnityEngine.Object.Destroy(label.gameObject);
            }

            if (spot != null)
            {
                if (minimap != null)
                {
                    minimap.RemoveArrow(spot.transform);
                }

                UnityEngine.Object.Destroy(spot);
            }
        }

        /// <summary>The game's own outline, the one you see on a chest in reach. Ordinary enemies may not have one yet.</summary>
        private static Outline OutlineOf(BaseInteractable thing, Enemy enemy)
        {
            if (thing != null)
            {
                return thing.outline != null ? thing.outline : thing.GetComponentInChildren<Outline>();
            }

            if (enemy == null)
            {
                return null;
            }

            if (enemy.outline != null || enemy.renderer == null)
            {
                return enemy.outline;
            }

            var own = enemy.renderer.GetComponent<Outline>();
            if (own == null)
            {
                own = enemy.renderer.gameObject.AddComponent<Outline>();
                own.enabled = false; // as it was before the ping
            }

            return own;
        }

        private static Outline Light(Outline outline, Color colour)
        {
            if (outline == null)
            {
                return null;
            }

            var id = outline.GetInstanceID();
            lit[id] = lit.TryGetValue(id, out var before)
                ? (before.Pings + 1, before.WasOn, before.Colour, before.Width)
                : (1, outline.enabled, outline.OutlineColor, outline.OutlineWidth);
            outline.OutlineColor = colour;
            return outline;
        }

        private static void Unlight(Outline outline, BaseInteractable thing)
        {
            if (outline == null) // none, or gone with its stage
            {
                return;
            }

            var id = outline.GetInstanceID();
            if (!lit.TryGetValue(id, out var before))
            {
                return;
            }

            if (before.Pings > 1)
            {
                lit[id] = (before.Pings - 1, before.WasOn, before.Colour, before.Width);
                return;
            }

            lit.Remove(id);
            outline.OutlineColor = before.Colour;
            outline.OutlineWidth = before.Width;
            outline.enabled = thing == null ? before.WasOn : IsInReach(thing);
        }

        private static bool IsInReach(BaseInteractable thing)
        {
            if (GameManager.Instance == null || GameManager.Instance.player == null)
            {
                return false;
            }

            var detect = GameManager.Instance.player.GetComponentInChildren<DetectInteractables>();
            return detect != null && detect.currentInteractable == thing;
        }

        /// <summary>Over the spot, or at the edge of the screen that is nearest to it.</summary>
        private static void Place(RectTransform label, Vector3 world)
        {
            var at = GameManager.Instance.playerCamera.camera.WorldToScreenPoint(world);
            if (at.z < 0f)
            {
                // Behind the camera everything is mirrored; to the left or right is enough to turn around by.
                at.x = at.x < Screen.width / 2f ? Screen.width : 0f;
                at.y = Screen.height / 2f;
            }

            label.position = new Vector3(
                Mathf.Clamp(at.x, EdgeMargin * 1.5f, Screen.width - (EdgeMargin * 1.5f)),
                Mathf.Clamp(at.y, EdgeMargin, Screen.height - EdgeMargin), 0f);
        }
    }
}
