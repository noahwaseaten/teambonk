using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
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
    /// The middle mouse button shows the team what you are looking at. What the crosshair touches is what was meant, else a boss, chest,
    /// shrine or portal near it, then any enemy, then the spot on the ground. It gets an outline and a label; an enemy is followed. A controller has no button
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
        private const float ThingRadius = 1.5f;
        private const float SamePlaceMetres = 4f;
        private const float EdgeMargin = 90f;
        private const float LabelHeight = 70f;

        /// <summary>Under the timer and the health bar of a boss, for a screen of 1080 lines.</summary>
        private const float TopMargin = 290f;

        /// <summary>On the left are the teammates' panels, at the top right the minimap with the vote notice under it.</summary>
        private const float LeftMargin = 460f;
        private const float MinimapWidth = 500f;
        private const float MinimapMargin = 720f;

        private static readonly Color EnemyColour = new(1f, 0.35f, 0.3f);

        private static readonly Dictionary<uint, (GameObject Spot, uint EnemyId, string Who)> shown = [];

        /// <summary>By the name of the object in the game's files, where that name would not say enough.</summary>
        private static readonly Dictionary<string, string> names = new()
        {
            ["ChestFree"] = "Chest",
            ["ShrineMaoi"] = "Moai",
            ["BossSpawner"] = "Boss Portal",
            ["PortalBlue"] = "Portal",
            ["BananaPickupQuest"] = "Banana",
            ["QuestEgg"] = "Egg",
        };

        /// <summary>On screen now, oldest first. A newer one makes room.</summary>
        private static readonly List<TextMeshProUGUI> labels = [];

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

#if DEBUG
        internal static bool TestPress;
#endif

        private static bool IsPressed()
        {
#if DEBUG
            if (TestPress && TeamVote.IsPlaying())
            {
                TestPress = false;
                return true;
            }
#endif
            if (Input.GetKeyDown(ModConfig.PingKey.Value) && (TeamVote.IsPlaying() || IsWatching()))
            {
                return true;
            }

            // Both this frame and the last, as in TeamVote: the press that opened a chest is not a ping.
            var isFree = TeamVote.UsesInteract && !TeamVote.IsOpen && TeamVote.IsButtonFree();
            var isPressed = isFree && wasFree && MyInputManager.GetButtonDown(MyInputManager.Interact);
            wasFree = isFree;
            return isPressed;
        }

        /// <summary>Down, and looking through a teammate's eyes: they can still be a lookout.</summary>
        private static bool IsWatching() => !MyTime.paused && GameManager.Instance.player.IsDead()
            && !UiManager.Instance.encounterWindows.encounterInProgress && !UiManager.Instance.pause.IsPaused();

        private static (Vector3 Position, uint EnemyId)? Target()
        {
            var camera = GameManager.Instance.playerCamera.camera.transform;
            (Vector3, uint)? target = null;
            var best = float.MaxValue;
            var spot = Spot(camera, out var hit);
            if (hit != null)
            {
                return (hit.transform.position, 0);
            }

            foreach (var thing in Il2CppFindHelper.FindAll<BaseInteractable>())
            {
                var to = thing.transform.position + Vector3.up - camera.position;
                var angle = Vector3.Angle(camera.forward, to);
                var reach = ThingDegrees + (Mathf.Atan2(ThingRadius, to.magnitude) * Mathf.Rad2Deg); // close by, it fills more of the screen
                if (angle < reach && angle < best && to.magnitude < Range && IsWorthShowing(thing) && IsUsable(thing))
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

            return target ?? ordinary ?? spot;
        }

        /// <summary>What the crosshair touches, and the thing it belongs to, if any.</summary>
        private static (Vector3, uint)? Spot(Transform camera, out BaseInteractable thing)
        {
            (Vector3, uint)? spot = null;
            Collider touched = null;
            var nearest = Range;
            foreach (var hit in Il2CppFindHelper.RuntimeSphereCastAll(new Ray(camera.position, camera.forward), 0.1f, Range, ~GameManager.Instance.whatIsPlayer))
            {
                if (hit.collider != null && !hit.collider.isTrigger && hit.distance > 0f && hit.distance < nearest && !hit.collider.CompareTag("Player"))
                {
                    nearest = hit.distance;
                    spot = (hit.point, 0);
                    touched = hit.collider;
                }
            }

            thing = touched == null ? null : touched.GetComponentInParent<BaseInteractable>();
            thing = thing != null && IsWorthShowing(thing) && IsUsable(thing) ? thing : null;
            return spot;
        }

        /// <summary>Pots stand everywhere.</summary>
        private static bool IsWorthShowing(BaseInteractable thing) => thing.GetComponent<InteractablePot>() == null;

        /// <summary>A charge shrine has no button, so to the game it can never be used.</summary>
        private static bool IsUsable(BaseInteractable thing)
        {
            var shrine = thing.GetComponent<ChargeShrine>();
            return shrine != null ? !shrine.completed : thing.CanInteract();
        }

        internal static void Show(PlayerPinged ping)
        {
            if (GameManager.Instance == null || GameManager.Instance.player == null || UiManager.Instance == null)
            {
                return;
            }

            var position = Quantizer.Dequantize(ping.Position);
            var who = Players.GetPlayer(ping.OwnerId)?.Name ?? "";
            foreach (var (owner, old) in shown)
            {
                // One per player, and one per target: two labels in the same place cannot be read.
                if (old.Spot != null && (owner == ping.OwnerId || (old.EnemyId == ping.EnemyId
                    && (ping.EnemyId != 0 || Vector3.Distance(old.Spot.transform.position, position) < SamePlaceMetres))))
                {
                    UnityEngine.Object.Destroy(old.Spot);

                    // Pointing at what a teammate just pointed at says "me too".
                    if (owner != ping.OwnerId)
                    {
                        who = old.Who.Contains(who) ? old.Who : $"{old.Who} + {who}";
                    }
                }
            }

            var spot = new GameObject("TeamBonkPing");
            spot.transform.position = position;
            shown[ping.OwnerId] = (spot, ping.EnemyId, who);

            var enemy = ping.EnemyId == 0 ? null : Enemies.GetEnemyById(ping.EnemyId);
            var thing = ping.EnemyId == 0 ? ThingAt(spot.transform.position) : null;
            var what = enemy != null ? enemy.enemyData.GetName() : thing != null ? NameOf(thing) : "";
            CoroutineRunner.Instance.Run(Run(spot, who, what, thing, enemy, ping.EnemyId, PlayerColours.Of(ping.OwnerId)));
        }

        /// <summary>The boss portal and the portal to the next stage stand in the same place: the one that can be used is meant.</summary>
        private static BaseInteractable ThingAt(Vector3 position)
        {
            var best = float.MaxValue;
            BaseInteractable found = null;
            foreach (var thing in Il2CppFindHelper.FindAll<BaseInteractable>())
            {
                var distance = Vector3.Distance(thing.transform.position, position);
                if (distance > SnapMetres || !IsWorthShowing(thing))
                {
                    continue;
                }

                distance += IsUsable(thing) ? 0f : SnapMetres;
                if (distance < best)
                {
                    best = distance;
                    found = thing;
                }
            }

            return found;
        }

        /// <summary>"GreedShrine(Clone)" is a Greed Shrine.</summary>
        private static string NameOf(BaseInteractable thing)
        {
            var name = Regex.Replace(thing.gameObject.name, @"\(.*|\s*\d+$", "").Trim();
            // Once the boss is dead, the way on stands in the same arch.
            if (thing.GetComponent<InteractableBossSpawner>() is { } arch && arch != null && arch.portal != null && arch.portal.gameObject.activeInHierarchy)
            {
                return "Portal";
            }

            return names.TryGetValue(name, out var better) ? better : Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ");
        }

        private static IEnumerator Run(GameObject spot, string who, string what, BaseInteractable thing, Enemy enemy, uint enemyId, Color owner)
        {
            var colour = enemyId != 0 ? EnemyColour : thing != null ? MenuKit.Yellow : owner;
            var isEnemy = enemy != null;
            var isThing = thing != null;
            var couldBeUsed = isThing && IsUsable(thing);

            var label = new GameObject("TeamBonkPingLabel").AddComponent<TextMeshProUGUI>();
            label.transform.SetParent(UiManager.Instance.encounterWindows.transform.parent, false);
            label.transform.SetAsFirstSibling(); // under windows
            label.rectTransform.sizeDelta = new Vector2(500f, LabelHeight);
            label.rectTransform.pivot = new Vector2(0.5f, 1f - ((LabelHeight + 20f) / LabelHeight)); // stands on the point of the diamond
            label.richText = false; // players choose their names
            label.raycastTarget = false;
            label.fontSize = 26f;
            label.alignment = TextAlignmentOptions.Bottom;
            labels.RemoveAll(l => l == null);
            labels.Add(label);
            label.color = colour;
            label.outlineColor = Color.black;
            label.outlineWidth = 0.25f;

            // A diamond that stands on the spot, under the words.
            var pointer = MenuKit.Box(label.transform, "Pointer", 240f, LabelHeight + 6f, 20f, 20f, colour);
            pointer.pivot = new Vector2(0.5f, 0.5f);
            pointer.localRotation = Quaternion.Euler(0f, 0f, 45f);
            var pointerImage = pointer.GetComponent<UnityEngine.UI.RawImage>();

            var minimap = GameManager.Instance.player.minimapCamera == null ? null : GameManager.Instance.player.minimapCamera.GetComponent<MinimapCamera>();
            if (minimap != null)
            {
                minimap.AddArrow(spot.transform, owner);
            }

            MenuKit.PlaySelectSfx();
            var outline = new PingOutline(isThing ? ShapeOf(thing) : thing, enemy, colour);

            // Over its head; on a thing also over the sign the game hangs there.
            var height = isEnemy ? enemy.GetHeight() + 0.5f : isThing && outline.IsShown ? HeightOver(outline.Top - spot.transform.position.y) : 1f;
            Plugin.Log.LogDebug($"[ping] {who}: {(what.Length == 0 ? "a spot" : what)}, {(outline.IsShown ? "outlined" : "no outline")}");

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
                    || (isThing && (thing == null || (couldBeUsed && !IsUsable(thing)))))
                {
                    break;
                }

                if (isEnemy)
                {
                    spot.transform.position = enemy.transform.position;
                }

                outline.Show(4f + (4f * Mathf.PingPong(t * 2f, 1f)));

                var now = Mathf.RoundToInt(Vector3.Distance(GameManager.Instance.player.transform.position, spot.transform.position));
                if (now != metres)
                {
                    metres = now;
                    label.text = what.Length == 0 ? $"{who}  {metres} m" : $"{what}\n{who}  {metres} m";
                }

                Place(label, spot.transform.position + (Vector3.up * height));
                label.transform.localScale = Vector3.one * (1f + (0.6f * Mathf.Clamp01(1f - (t / 0.2f))));
                label.alpha = Mathf.Clamp01(ShowSeconds - t);
                pointerImage.color = new Color(colour.r, colour.g, colour.b, label.alpha);
                yield return null;
            }

            outline.Remove();
            labels.Remove(label);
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

        /// <summary>A portal is a flat disc without an edge to draw; what one sees of it is the arch it opens in, the boss portal's.</summary>
        private static BaseInteractable ShapeOf(BaseInteractable thing) =>
            thing.GetComponent<InteractablePortal>() != null ? thing.GetComponentInParent<InteractableBossSpawner>() ?? thing : thing;

        /// <summary>The game hangs a sign over tall things only.</summary>
        private static float HeightOver(float thing) => thing + (thing > 1.5f ? 2f : 1.2f);

        /// <summary>The spot, or the edge of the free part of the screen that is nearest to it. Side: -1 or 1 while it is out of view there.</summary>
        internal static Vector2 OnScreen(Vector3 world, out float top, out int side)
        {
            var at = GameManager.Instance.playerCamera.camera.WorldToScreenPoint(world);
            if (at.z < 0f)
            {
                // Behind the camera everything is mirrored; to the left or right is enough to turn around by.
                at.x = at.x < Screen.width / 2f ? Screen.width : 0f;
                at.y = Screen.height / 2f;
            }

            var unit = Screen.height / 1080f;
            var x = Mathf.Clamp(at.x, LeftMargin * unit, Screen.width - (EdgeMargin * 1.5f * unit));
            top = Screen.height - ((x > Screen.width - (MinimapWidth * unit) ? MinimapMargin : TopMargin) * unit);
            side = at.x < 0f || (at.z < 0f && at.x <= 0f) ? -1 : at.x > Screen.width || at.z < 0f ? 1 : 0;
            return new Vector2(x, Mathf.Clamp(at.y, EdgeMargin * unit, top));
        }

        private static void Place(TextMeshProUGUI label, Vector3 world)
        {
            var spot = OnScreen(world, out var top, out _);
            var (x, y) = (spot.x, spot.y);

            // Never over another label: above it, or under it where there is no room above.
            var step = 1f;
            var attempts = 0;
            for (var i = 0; i < labels.Count && labels[i] != label; i++)
            {
                var other = labels[i];
                if (other == null)
                {
                    continue;
                }

                var scale = label.transform.lossyScale.y / label.transform.localScale.y;
                var height = (LabelHeight + 24f) * scale;
                var width = ((label.preferredWidth + other.preferredWidth) / 2f * scale) + 12f;
                var there = other.transform.position;
                if (Mathf.Abs(there.x - x) >= width || Mathf.Abs(there.y - y) >= height)
                {
                    continue;
                }

                if (step > 0f && there.y + height > top)
                {
                    step = -1f;
                }

                y = there.y + (step * height);
                i = -1; // it may have moved onto one that was fine before
                if ((attempts += 1) > 12)
                {
                    break;
                }
            }

            label.transform.position = new Vector3(x, y, 0f);
        }
    }
}
