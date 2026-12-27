// Debug-only test tooling. See docs/netplay/05-local-testing.md.
#if DEBUG
using Actors.Enemies;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Actors.Player;
using Assets.Scripts.Inventory__Items__Pickups.Weapons;
using Assets.Scripts.Inventory__Items__Pickups.Weapons.Projectiles;
using TeamBonk.Helpers;
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>TB_AIM=1: the host stands still, presses the game's aim button now and then, and writes down where its shots go.</summary>
    public partial class BotController
    {
        private static readonly bool aimTour = System.Environment.GetEnvironmentVariable("TB_AIM") == "1";
        private const float AimPhaseSeconds = 14f;
        private const int AimPhases = 4;

        private int aimPhase = -1;
        private float aimPhaseAt;
        private bool wasAiming;
        private int aimFrames, rightFrames;
        private Enemy aimAt;

        private sealed class Shot
        {
            public ProjectileBase Projectile;
            public Vector3 From, Camera, Nearest, Wanted;
            public int Frames;
            public string Weapon;
        }

        private readonly Dictionary<int, Shot> shots = [];
        private readonly List<string> shotLines = [];

        [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
        private bool TickAimTour(MyPlayer me)
        {
            if (!aimTour || aimPhase >= AimPhases || Time.timeSinceLevelLoad < 14f)
            {
                return false;
            }

            var input = me.playerInput;
            if (aimPhase < 0)
            {
                var settings = SaveManager.Instance.config;
                Plugin.Log.LogInfo($"[aim-tour] hold_aim {settings.cfControlSettings.hold_aim}, targeting {settings.cfGameSettings.enemy_targeting_mode}, random {settings.cfGameSettings.random_enemy_targeting}.");
                foreach (var weapon in DataManager.Instance.unsortedWeapons)
                {
                    Plugin.Log.LogInfo($"[aim-tour] {weapon.eWeapon}: crosshair {weapon.hasCrosshair}, needs sight {weapon.useVision}, attack {weapon.attack?.name}");
                }
            }

            if (Time.time > aimPhaseAt + AimPhaseSeconds)
            {
                foreach (var weapon in shotLines.GroupBy(l => l.Split('|')[0]))
                {
                    Plugin.Log.LogInfo($"[aim-tour] phase {aimPhase}, aiming {input.aiming}/{input.IsAiming()}, {weapon.Key}, {weapon.Count()} shots: {string.Join(" ", weapon.Select(l => l.Split('|')[1]).Take(14))}");
                }

                Plugin.Log.LogInfo($"[aim-tour] phase {aimPhase}, who chose the targets: {string.Join(", ", TargetingWatch.Calls.Select(c => $"{c.Key} {c.Value}"))}.");
                Plugin.Log.LogInfo($"[aim-tour] phase {aimPhase}, asked for the marked one: {string.Join(", ", AimLock.Answers.Select(c => $"{c.Key} {c.Value}"))}; frames marked right {rightFrames} of {aimFrames}.");
                AimLock.Answers.Clear();
                rightFrames = aimFrames = 0;
                TargetingWatch.Calls.Clear();
                shotLines.Clear();
                shots.Clear();
                aimPhase++;
                aimPhaseAt = Time.time;
                if (aimPhase >= AimPhases)
                {
                    BotInput.Hold(MyInputManager.Aim, 0f);
                    return false;
                }

                if (aimPhase == 1)
                {
                    BotInput.Hold(MyInputManager.Aim, 0.1f); // a tap
                }
                else if (aimPhase == 2)
                {
                    // Held for the whole phase while it is already on, with a boss there.
                    CoroutineRunner.Instance.Run(HoldLater());
                }

                static System.Collections.IEnumerator HoldLater()
                {
                    yield return new WaitForSeconds(1f);
                    BotInput.Hold(MyInputManager.Aim, AimPhaseSeconds - 2f);
                    if (IsAutoHost)
                    {
                        var me = GameManager.Instance.player.transform;
                        Assets.Scripts.Managers.EnemyManager.Instance.SpawnBoss(EEnemy.Ent1, 0, EEnemyFlag.SummonerMiniboss, me.position + (me.forward * 18f), 1f);
                    }
                }

                CoroutineRunner.Instance.Run(Look());

                System.Collections.IEnumerator Look()
                {
                    yield return new WaitForSeconds(3f);
                    var crosshair = Object.FindObjectOfType<CrosshairUi>();
                    var camera = GameManager.Instance.playerCamera;
                    Plugin.Log.LogInfo($"[aim-tour] phase {aimPhase}: aiming {input.aiming}/{input.IsAiming()}, crosshair visible {crosshair?.isVisible}, group {crosshair?.group?.alpha}, size {crosshair?.desiredSize}, "
                        + $"outer {crosshair?.crosshairOuter?.color}, inner {crosshair?.crosshairInner?.color}, aimable {me.inventory.weaponInventory.hasAimableWeapon}, zoom {camera.currentZ:F2}, fov {camera.camera.fieldOfView:F0}, state {camera.cameraState}.");
                    OwnShot.Take($"aim-{(IsAutoHost ? "host" : "guest")}-{aimPhase}");
                    yield return new WaitForSeconds(4f);
                    OwnShot.Take($"aim-{(IsAutoHost ? "host" : "guest")}-{aimPhase}b");
                }
            }

            if (input.aiming != wasAiming)
            {
                wasAiming = input.aiming;
                Plugin.Log.LogInfo($"[aim-tour] aiming is {wasAiming} now, {Time.time - aimPhaseAt:F2} s into phase {aimPhase}.");
            }

            BotInput.Move = Vector2.zero;
            var from = me.transform.position;

            // The camera stays on one enemy, never the closest one.
            var boss = Il2CppFindHelper.FindAll<Enemy>().FirstOrDefault(e => e.enemyData?.enemyName == EEnemy.Ent1 && !e.IsDead());
            aimAt = boss != null ? boss : aimAt;
            if (aimAt == null || !aimAt.gameObject.activeInHierarchy || aimAt.IsDead())
            {
                aimAt = Il2CppFindHelper.FindAll<Enemy>()
                    .Where(e => !e.IsDead() && Vector3.Distance(e.transform.position, from) is > 7f and < 24f
                        && !Physics.Linecast(GameManager.Instance.playerCamera.camera.transform.position, e.GetCenterPosition(), GameManager.Instance.whatIsGround))
                    .OrderBy(e => Vector3.Distance(e.transform.position, from)).LastOrDefault();
            }

            TargetingWatch.Wanted = aimAt;
            aimFrames += aimAt == null ? 0 : 1;
            rightFrames += AimLock.Target != null && AimLock.Target == aimAt ? 1 : 0;
            if (aimAt != null)
            {
                var look = Quaternion.LookRotation(aimAt.GetCenterPosition() - GameManager.Instance.playerCamera.camera.transform.position).eulerAngles;
                look.x = (look.x > 180f ? look.x - 360f : look.x) + 15.4f; // the crosshair is that far above the middle
                input.desiredCameraRotation = input.cameraRotation = look;
            }

            var forward = GameManager.Instance.playerCamera.camera.transform.forward;
            var seen = new HashSet<int>();
            foreach (var projectile in Il2CppFindHelper.FindAll<ProjectileBase>())
            {
                var id = projectile.GetInstanceID();
                seen.Add(id);
                if (!shots.TryGetValue(id, out var shot))
                {
                    var data = projectile.weaponBase?.weaponData;
                    if (data == null || Vector3.Distance(projectile.transform.position, from) > 12f)
                    {
                        continue;
                    }

                    Vector3 To(Enemy enemy) => enemy == null ? Vector3.zero : enemy.GetCenterPosition() - from;
                    Enemy nearest = null;
                    var best = float.MaxValue;
                    foreach (var enemy in Il2CppFindHelper.FindAll<Enemy>())
                    {
                        var distance = Vector3.Distance(enemy.transform.position, from);
                        if (!enemy.IsDead() && distance < best)
                        {
                            (best, nearest) = (distance, enemy);
                        }
                    }

                    shots[id] = new Shot
                    {
                        Projectile = projectile, From = projectile.transform.position, Camera = forward, Nearest = To(nearest), Weapon = data.eWeapon.ToString(),
                        Wanted = To(AimLock.Target),
                    };
                }
                else if (++shot.Frames == 2)
                {
                    static string Angle(Vector3 a, Vector3 b) => a == Vector3.zero || b == Vector3.zero ? "-" : Vector3.Angle(new(a.x, 0f, a.z), new(b.x, 0f, b.z)).ToString("F0");
                    var went = projectile.transform.position - shot.From;
                    shotLines.Add($"{shot.Weapon}|cam{Angle(went, shot.Camera)},near{Angle(went, shot.Nearest)},wanted{Angle(went, shot.Wanted)}");
                }
            }

            foreach (var gone in shots.Keys.Where(id => !seen.Contains(id)).ToList())
            {
                shots.Remove(gone);
            }

            return true;
        }
    }

    /// <summary>Which of the game's ways of choosing an enemy runs, and how often it is the one the camera looks at.</summary>
    [HarmonyLib.HarmonyPatch(typeof(EnemyTargeting))]
    internal static class TargetingWatch
    {
        internal static readonly Dictionary<string, int> Calls = [];
        internal static Enemy Wanted;

        private static void Count(string who, Enemy result)
        {
            var key = $"{who} {(result == null ? "none" : result == Wanted ? "wanted" : "other")}";
            Calls[key] = Calls.GetValueOrDefault(key) + 1;
        }

        [HarmonyLib.HarmonyPostfix, HarmonyLib.HarmonyPatch(nameof(EnemyTargeting.GetEnemy))]
        public static void GetEnemy_Postfix(int projectileIndex, Enemy __result) => Count($"GetEnemy#{System.Math.Min(projectileIndex, 2)}", __result);

        [HarmonyLib.HarmonyPostfix, HarmonyLib.HarmonyPatch(nameof(EnemyTargeting.GetTargetedEnemy))]
        public static void GetTargetedEnemy_Postfix(Enemy __result) => Count("Targeted", __result);

        [HarmonyLib.HarmonyPostfix, HarmonyLib.HarmonyPatch(nameof(EnemyTargeting.GetSmartEnemy))]
        public static void GetSmartEnemy_Postfix(Enemy __result) => Count("Smart", __result);

        [HarmonyLib.HarmonyPostfix, HarmonyLib.HarmonyPatch(nameof(EnemyTargeting.GetRandomEnemy))]
        public static void GetRandomEnemy_Postfix(Enemy __result) => Count("Random", __result);
    }
}
#endif
