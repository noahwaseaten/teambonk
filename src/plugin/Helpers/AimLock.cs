using System.Collections.Generic;
using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Managers;
using Assets.Scripts.Utility;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Common;
using TeamBonk.Common.Messages;
using TeamBonk.Configuration;
using TeamBonk.Scripts.Modal;
using TeamBonk.Services;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// The game's aim button, for every weapon. In the game it does nothing without a Shotgun or a Sniper Rifle, and only those two follow
    /// it. Here the enemy in the crosshair is marked with the menu's own corners, and what this player fires goes there. Alone too.
    /// </summary>
    internal static class AimLock
    {
        private const float LookSeconds = 0.1f;
        private const float Range = 80f;
        private const float PickDegrees = 14f;

        /// <summary>The marked one stays while the camera moves in a crowd, until it is this far off or the player rests on another.</summary>
        private const float KeepDegrees = 32f;
        private const float RestSeconds = 0.25f;

        /// <summary>Next to a boss, an ordinary enemy in the crosshair is only in the way.</summary>
        private const float BossLeaveDegrees = 8f;

        /// <summary>A shorter press turns aiming on or off, a longer one aims as long as it lasts.</summary>
        internal const float HoldSeconds = 0.35f;

        /// <summary>A moment behind a tree is not the end.</summary>
        private const float HiddenSeconds = 1f;
        private const float PopSeconds = 0.2f;

        /// <summary>Host only: what the others aim at.</summary>
        private static readonly Dictionary<uint, uint> theirs = [];

        private static Enemy target;
        private static uint targetId, sentId;
        private static float nextLookAt, seenAt, markedAt;
        private static Enemy other;
        private static float otherSince, pressedAt;
        private static bool wasAiming, wasChanged, isOn, isHeldBack;
        private static int clickFrame = -10;
        private static Image corners;

        private static readonly IEnemyManagerService Enemies = Plugin.Services.GetRequiredService<IEnemyManagerService>();
        private static readonly IPlayerManagerService Players = Plugin.Services.GetRequiredService<IPlayerManagerService>();

        private static bool IsAlone => Plugin.Services.GetRequiredService<ISynchronizationService>().IsServerMode() == null;

        /// <summary>Alone there is no host to ask, and the last one's answer does not count.</summary>
        private static bool IsOriginal => !ModConfig.AimMode.Value || IsAlone && ModConfig.OriginalGame.Value || !IsAlone && Plugin.Services.GetRequiredService<ILobbySettingsService>().OriginalGame;

        /// <summary>Every frame of a run, also without a team.</summary>
        internal static void Tick()
        {
            var player = GameManager.Instance.player;
            var input = player.playerInput;
            KeepThroughVote(input);
            LetGo(input);
            if (!IsOriginal && !player.inventory.weaponInventory.hasAimableWeapon)
            {
                player.inventory.weaponInventory.hasAimableWeapon = true; // without it the game ignores the button and hides its crosshair
            }

            if (input == null || player.IsDead() || IsOriginal || !input.IsAiming())
            {
                Mark(null, 0);
                ShowCorners(false);
                isOn = false;
                return;
            }

            if (!isOn)
            {
                isOn = true;
                nextLookAt = 0f;
                MenuKit.PlaySelectSfx();
            }

            if (!IsThere(target))
            {
                Mark(null, 0);
            }

            if (Time.unscaledTime >= nextLookAt && !MyTime.paused)
            {
                nextLookAt = Time.unscaledTime + LookSeconds;
                Look();
            }

            ShowCorners(target != null && !MyTime.paused);
        }

        /// <summary>
        /// The game asks this for each thing that is fired. A second target, for something that jumps on, is the game's to choose.
        /// </summary>
        internal static Enemy For(Vector3 from, float range, GameObject except)
        {
            if (except != null || (target == null && theirs.Count == 0))
            {
                return null;
            }

            var aimed = ShooterElsewhere() is not { } shooter ? IsThere(target) ? target : null
                : theirs.TryGetValue(shooter, out var id) ? Enemies.GetEnemyById(id) : null;
            var canReach = aimed != null && !aimed.IsDead() && Vector3.Distance(from, aimed.GetCenterPosition()) <= range + aimed.meshRadius;
#if DEBUG
            var answer = (ShooterElsewhere() == null ? "mine " : "theirs ") + (canReach ? "taken" : aimed == null ? "none" : "too far");
            Answers[answer] = Answers.GetValueOrDefault(answer) + 1;
#endif
            return canReach ? aimed : null;
        }

        /// <summary>The host fires for everyone: the teammate whose weapons are at it right now.</summary>
        internal static uint? ShooterElsewhere() => Players.PeakNetplayerPositionRequest();

        internal static void OnAimed(PlayerAimed message) => theirs[message.OwnerId] = message.EnemyId;

        internal static void Forget(uint player) => theirs.Remove(player);

        internal static void Reset()
        {
            theirs.Clear();
            sentId = 0; // nobody to tell any more
            Mark(null, 0);
            ShowCorners(false);
            isOn = false;
        }

#if DEBUG
        internal static readonly Dictionary<string, int> Answers = [];
        internal static Enemy Target => target;
#endif

        /// <summary>Enemies come from a pool: the same object can already be the next one.</summary>
        private static bool IsThere(Enemy enemy) => enemy != null && enemy.id == targetId && !enemy.IsDead() && enemy.gameObject.activeInHierarchy;

        private static void Look()
        {
            var ray = GameManager.Instance.playerCamera.camera.ScreenPointToRay(CrosshairUi.GetCrosshairRaycastPosition()); // it is above the middle
            var (from, forward) = (ray.origin, ray.direction);
            var middle = GameManager.Instance.playerCamera.camera.transform.forward;
            Enemy best = null;
            var (bestId, bestAngle) = (0u, PickDegrees);
            foreach (var (id, enemy) in Everything())
            {
                if (enemy == null || enemy.IsDead())
                {
                    continue;
                }

                var angle = Angle(enemy);
                angle -= angle < 0f && IsBig(enemy) ? 100f : 0f; // whoever looks at a boss means the boss, whatever runs past in front of it
                if (angle < bestAngle && IsInSight(enemy, from))
                {
                    (best, bestId, bestAngle) = (enemy, id, angle);
                }
            }

            if (target != null && best != target)
            {
                var angle = Angle(target);
                seenAt = IsInSight(target, from) ? Time.unscaledTime : seenAt;
                var isLeaving = best != null && bestAngle < 0f && (IsBig(best) && !IsBig(target) || angle > (IsBig(target) && !IsBig(best) ? BossLeaveDegrees : 0f));
                if (!isLeaving || best != other)
                {
                    (other, otherSince) = (isLeaving ? best : null, Time.unscaledTime);
                }

                if (angle < KeepDegrees && Time.unscaledTime < seenAt + HiddenSeconds && !(isLeaving && Time.unscaledTime > otherSince + RestSeconds))
                {
                    return;
                }
            }

            if (best != target)
            {
                Mark(best, bestId);
            }
            else
            {
                (seenAt, other) = (Time.unscaledTime, null);
            }

            // The crosshair is above the middle of the screen, and a boss is big enough to be looked at with either.
            float Angle(Enemy enemy) => IsBig(enemy) ? Mathf.Min(AngleTo(enemy, from, forward), AngleTo(enemy, from, middle)) : AngleTo(enemy, from, forward);
        }

        /// <summary>With a team by its number for each, alone by the game's.</summary>
        private static IEnumerable<(uint, Enemy)> Everything()
        {
            if (!IsAlone)
            {
                foreach (var enemy in Enemies.GetAllRegisteredEnemies())
                {
                    yield return (enemy.Key, enemy.Value);
                }

                yield break;
            }

            foreach (var enemy in EnemyManager.Instance.enemies)
            {
                yield return (enemy.Key, enemy.Value);
            }
        }

        private static bool IsBig(Enemy enemy) => enemy.IsBoss() || enemy.IsStageBoss() || enemy.IsFinalBoss();

        /// <summary>From its edge: close by, an enemy fills more of the screen.</summary>
        private static float AngleTo(Enemy enemy, Vector3 from, Vector3 forward)
        {
            var to = enemy.GetCenterPosition() - from;
            return Vector3.Angle(forward, to) - (Mathf.Atan2(enemy.GetHeight() / 2f, to.magnitude) * Mathf.Rad2Deg);
        }

        private static bool IsInSight(Enemy enemy, Vector3 from)
        {
            var to = enemy.GetCenterPosition() - from;
            return to.magnitude < Range && !Physics.Raycast(from, to, to.magnitude, GameManager.Instance.whatIsGround);
        }

        /// <param name="id">The team's number for it. The game's own is another one.</param>
        private static void Mark(Enemy enemy, uint id)
        {
            (target, targetId) = (enemy, enemy == null ? 0 : enemy.id);
            seenAt = markedAt = Time.unscaledTime;
            if (id != sentId)
            {
                sentId = id;
                if (Plugin.Services.GetRequiredService<ISynchronizationService>().IsServerMode() == false)
                {
                    Plugin.Services.GetRequiredService<INetTransport>().SendToHost(new PlayerAimed { EnemyId = id }, NetDelivery.ReliableOrdered);
                }
            }
        }

        /// <summary>The game's setting is one or the other. Here a long press ends with the button, also when a tap would turn it on for good.</summary>
        private static void LetGo(PlayerInput input)
        {
            if (input == null || IsOriginal)
            {
                pressedAt = 0f;
                return;
            }

            if (TeamVote.OwnsRightHold)
            {
                pressedAt = 0f;
                return;
            }

            if (MyInputManager.GetButton(MyInputManager.Aim))
            {
                pressedAt = pressedAt > 0f || MyTime.paused ? pressedAt : Time.unscaledTime; // a click in a menu is not one
                if (pressedAt > 0f && !MyTime.paused && Time.unscaledTime > pressedAt + HoldSeconds && !input.aiming)
                {
                    input.aiming = wasAiming = true; // it was on already, and the press turned it off
                }

                return;
            }

            if (pressedAt > 0f && Time.unscaledTime > pressedAt + HoldSeconds)
            {
                input.aiming = wasAiming = false;
            }

            pressedAt = 0f;
        }

        /// <summary>With votes on the mouse, holding for no is the aim button too, and must not aim. A click does, once it is over: <see cref="Tap"/>.</summary>
        private static void KeepThroughVote(PlayerInput input)
        {
            if (input == null)
            {
                return;
            }

            if (TeamVote.OwnsRightHold || (TeamVote.TakesRightClick && TeamVote.IsRightHeld()))
            {
                isHeldBack &= clickFrame >= Time.frameCount - 1;
                clickFrame = Time.frameCount;
            }

            var isClick = Time.frameCount <= clickFrame + 2; // the game may turn it on after this, and by the next frame a quick click is over
            var isChanged = (TeamVote.TakesRightClick || isClick) && input.aiming != wasAiming;
            if (isChanged && isClick)
            {
                input.aiming = wasAiming;
                isHeldBack = true;
            }
            else if (!isChanged || wasChanged) // the game may hear of the button a frame earlier; with another aim button it never comes
            {
                wasAiming = input.aiming;
                isChanged = false;
            }

            wasChanged = isChanged;
        }

        /// <summary>The right button was let go too soon for a vote, so it was a click like any other.</summary>
        internal static void Tap()
        {
            var input = GameManager.Instance.player.playerInput;
            if (isHeldBack && input != null) // not with aiming on another button
            {
                input.aiming = wasAiming = !wasAiming;
                clickFrame = -10;
            }

            isHeldBack = false;
        }

        private static void ShowCorners(bool isShown)
        {
            if (corners == null)
            {
                var menu = SelectionArrow.Instance == null ? null : SelectionArrow.Instance.renderer;
                if (!isShown || menu == null)
                {
                    return;
                }

                corners = new GameObject("TeamBonkAim").AddComponent<Image>();
                corners.sprite = menu.sprite;
                corners.type = menu.type;
                corners.pixelsPerUnitMultiplier = menu.pixelsPerUnitMultiplier;
                corners.raycastTarget = false;
                corners.rectTransform.SetParent(UiManager.Instance.encounterWindows.transform.parent, false);
                corners.rectTransform.SetAsFirstSibling(); // under windows
                corners.rectTransform.anchorMin = corners.rectTransform.anchorMax = corners.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            }

            var camera = GameManager.Instance.playerCamera.camera;
            var at = isShown ? camera.WorldToScreenPoint(target.GetCenterPosition()) : default;
            isShown &= at.z > 0f;
            if (corners.gameObject.activeSelf != isShown)
            {
                corners.gameObject.SetActive(isShown);
            }

            if (!isShown)
            {
                return;
            }

            var pixels = target.GetHeight() / at.z * (Screen.height / (2f * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad)));
            var size = Mathf.Clamp(pixels * 1080f / Screen.height * 1.15f, 56f, 460f);
            corners.rectTransform.sizeDelta = Vector2.one * size;
            corners.rectTransform.position = new Vector3(at.x, at.y, 0f);
            corners.color = MenuKit.Yellow;
            var age = (Time.unscaledTime - markedAt) / PopSeconds;
            corners.rectTransform.localScale = Vector3.one * (age >= 1f ? 1f : Mathf.Lerp(1.7f, 1f, 1f - ((1f - age) * (1f - age)))); // closes in on the enemy
        }
    }
}
