using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Camera;
using Assets.Scripts.Inventory__Items__Pickups.Interactables;
using Assets.Scripts.Utility;
using TeamBonk.Common.Messages;
using TeamBonk.Configuration;
using TeamBonk.Scripts.Interactables;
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

        // A mark: the faces of everyone who points there in their circles, under it what it is and how far.
        private const float CircleSize = 60f;
        private const float NameAt = -46f;
        private const float MetresAt = -70f;
        private const float PointerAt = -92f;
        private const float MarkHeight = 130f;

        private static readonly Color EnemyColour = new(1f, 0.35f, 0.3f);

        private static readonly Dictionary<uint, (GameObject Spot, uint EnemyId, uint[] Who)> shown = [];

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
        private static readonly List<(WorldMark Mark, float Width)> marks = [];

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
            var isFree = TeamVote.UsesInteract && !TeamVote.IsOpen && !ChoicePrompt.IsShown && TeamVote.IsButtonFree();
            var isPressed = isFree && wasFree && MyInputManager.GetButtonDown(MyInputManager.Interact);
            wasFree = isFree;
            return isPressed;
        }

        /// <summary>Down, and looking through a teammate's eyes: they can still be a lookout.</summary>
        internal static bool IsWatching() => !MyTime.paused && !Afk.IsTyping && GameManager.Instance.player.IsDead()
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
            if (GameManager.Instance == null || GameManager.Instance.player == null || UiManager.Instance == null || InteractableReviver.LastStandLeft > 0f)
            {
                return;
            }

            var position = Quantizer.Dequantize(ping.Position);
            uint[] who = [ping.OwnerId];
            foreach (var (owner, old) in shown)
            {
                // One per player, and one per target: two marks in the same place cannot be read.
                if (old.Spot != null && (owner == ping.OwnerId || (old.EnemyId == ping.EnemyId
                    && (ping.EnemyId != 0 || Vector3.Distance(old.Spot.transform.position, position) < SamePlaceMetres))))
                {
                    UnityEngine.Object.Destroy(old.Spot);

                    // Pointing at what a teammate just pointed at says "me too".
                    if (owner != ping.OwnerId)
                    {
                        who = [.. old.Who.Where(o => o != ping.OwnerId), ping.OwnerId];
                    }
                }
            }

            var spot = new GameObject("TeamBonkPing");
            spot.transform.position = position;
            shown[ping.OwnerId] = (spot, ping.EnemyId, who);

            var enemy = ping.EnemyId == 0 ? null : Enemies.GetEnemyById(ping.EnemyId);
            var thing = ping.EnemyId == 0 ? ThingAt(spot.transform.position) : null;
            if (thing != null && !Players.IsLocalConnectionId(ping.OwnerId))
            {
                QuestBook.OnPointed(thing);
            }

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

        private static IEnumerator Run(GameObject spot, uint[] who, string what, BaseInteractable thing, Enemy enemy, uint enemyId, Color owner)
        {
            var colour = enemyId != 0 ? EnemyColour : thing != null ? MenuKit.Yellow : owner;
            var isEnemy = enemy != null;
            var isThing = thing != null;
            var couldBeUsed = isThing && IsUsable(thing);

            ShrineParts.Find();
            var mark = new WorldMark("TeamBonkPing", CircleSize, who.Select(FaceOf).ToArray());
            for (var i = 0; i < who.Length; i++)
            {
                if (mark.Rings[i] != null)
                {
                    mark.Rings[i].color = PlayerColours.Of(who[i]);
                    mark.Rings[i].fillAmount = 1f;
                }
            }

            var name = mark.Line(NameAt, 24f, colour, what);
            var distance = mark.Line(what.Length == 0 ? NameAt : MetresAt, 20f, Color.white);
            var group = mark.Root.gameObject.AddComponent<CanvasGroup>();
            var width = Mathf.Max(who.Length * CircleSize, name.preferredWidth);
            marks.RemoveAll(m => m.Mark.Root == null);
            marks.Add((mark, width));

            // Without an outline there is nothing else that says where exactly.
            var pointer = MenuKit.Box(mark.Root, "Pointer", 0f, 0f, 14f, 14f, owner);
            pointer.anchorMin = pointer.anchorMax = pointer.pivot = new Vector2(0.5f, 0.5f);
            pointer.anchoredPosition = new Vector2(0f, what.Length == 0 ? MetresAt : PointerAt);
            pointer.localRotation = Quaternion.Euler(0f, 0f, 45f);

            var minimap = GameManager.Instance.player.minimapCamera == null ? null : GameManager.Instance.player.minimapCamera.GetComponent<MinimapCamera>();
            if (minimap != null)
            {
                minimap.AddArrow(spot.transform, owner);
            }

            MenuKit.PlaySelectSfx();
            var outline = new PingOutline(isThing ? ShapeOf(thing) : thing, enemy, colour);

            // Over its head; on a thing also over the sign the game hangs there.
            var height = isEnemy ? enemy.GetHeight() + 0.5f : isThing && outline.IsShown ? HeightOver(outline.Top - spot.transform.position.y) : 1f;
            pointer.gameObject.SetActive(!outline.IsShown);
            Plugin.Log.LogDebug($"[ping] {string.Join(" + ", who)}: {(what.Length == 0 ? "a spot" : what)}, {(outline.IsShown ? "outlined" : "no outline")}");

            var metres = -1;
            for (var t = 0f; t < ShowSeconds; t += MyTime.paused ? 0f : Time.unscaledDeltaTime) // behind a level-up nobody sees it
            {
                // The stage ended, the same player pointed at something else, or nobody is left who could go there.
                if (spot == null || InteractableReviver.LastStandLeft > 0f || mark.Root == null || GameManager.Instance == null || GameManager.Instance.player == null)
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

                var now = Mathf.RoundToInt(Vector3.Distance(Here(), spot.transform.position));
                if (now != metres)
                {
                    metres = now;
                    distance.text = $"{metres} m";
                }

                Place(mark, width, spot.transform.position + (Vector3.up * height), owner);
                mark.Root.localScale = Vector3.one * (1f + (0.6f * Mathf.Clamp01(1f - (t / 0.2f))));
                group.alpha = Mathf.Clamp01(ShowSeconds - t);
                yield return null;
            }

            outline.Remove();
            marks.RemoveAll(m => m.Mark == mark);
            mark.Remove();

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
        private static float HeightOver(float thing) => thing + (thing > 1.5f ? 2.6f : 1.2f);

        /// <summary>Who is down looks through somebody else's eyes, maybe far away from the own grave.</summary>
        private static Vector3 Here()
        {
            var player = GameManager.Instance.player;
            return player.IsDead() ? GameManager.Instance.playerCamera.camera.transform.position : player.transform.position;
        }

        private static Texture FaceOf(uint player) => Players.GetPlayer(player) is { } who ? Skins.Icon((ECharacter)who.Character) : null;

        private static void Place(WorldMark mark, float width, Vector3 world, Color colour)
        {
            var spot = WorldMark.OnScreen(world, out var top, out var side);
            var unit = Screen.height / 1080f;
            var height = MarkHeight * unit;
            var (x, y) = (spot.x, spot.y - (PointerAt * unit)); // it stands on the spot
            y = Mathf.Min(y, top);
            mark.Point(side, colour);

            // Never over another one: above it, or under it where there is no room above.
            var step = 1f;
            var attempts = 0;
            for (var i = 0; i < marks.Count && marks[i].Mark != mark; i++)
            {
                var (other, otherWidth) = marks[i];
                if (other.Root == null)
                {
                    continue;
                }

                var there = other.Root.position;
                if (Mathf.Abs(there.x - x) >= ((width + otherWidth) / 2f * unit) + 12f || Mathf.Abs(there.y - y) >= height)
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

            mark.Root.position = new Vector3(x, y, 0f);
        }
    }
}
