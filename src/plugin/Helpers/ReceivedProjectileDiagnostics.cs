using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Services;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>OB-66 (Debug only): describes the first received copy per weapon and its first snapshots. Main thread only.</summary>
    internal static class ReceivedProjectileDiagnostics
    {
        private const int TRACED_SNAPSHOTS = 12;

        private static readonly HashSet<int> described = [];
        private static readonly Dictionary<uint, (int weapon, int left, StringBuilder text)> traced = [];

        private static readonly SortedDictionary<(uint owner, int weapon), int> tally = [];
        private static float nextReport;

        private static readonly SortedDictionary<(uint owner, string source), float> damage = [];

        /// <summary>Host: a weapon that shows on every screen but is missing here for one player hits nothing.</summary>
        [System.Diagnostics.Conditional("DEBUG")]
        internal static void Hit(uint owner, string source, float amount)
            => damage[(owner, source ?? "?")] = damage.GetValueOrDefault((owner, source ?? "?")) + amount;

        /// <summary>
        /// Host: projectiles sent. Client: copies drawn. The two logs must list the same owners and weapons with the same
        /// counts, or a player is missing somebody's attack.
        /// </summary>
        [System.Diagnostics.Conditional("DEBUG")]
        internal static void Count(uint owner, int weapon)
        {
            tally[(owner, weapon)] = tally.GetValueOrDefault((owner, weapon)) + 1;
            if (Time.unscaledTime < nextReport)
            {
                return;
            }

            nextReport = Time.unscaledTime + 30f;
            Plugin.Log.LogInfo("[visuals] projectiles: " + string.Join(", ", tally.Select(t => $"{t.Key.owner}/{(EWeapon)t.Key.weapon}={t.Value}")));
            Plugin.Log.LogInfo("[visuals] damage: " + string.Join(", ", damage.Select(d => $"{d.Key.owner}/{d.Key.source}={d.Value:F0}")));
            ReportConstantAttacks();
        }

        /// <summary>Auras, shields and beams, the local player's included, so both logs can be compared. Slow: test loadouts only.</summary>
        private static void ReportConstantAttacks()
        {
#if DEBUG
            if (string.IsNullOrWhiteSpace(Configuration.ModConfig.TestWeapons?.Value))
            {
                return;
            }

            var players = Plugin.Services.GetService<IPlayerManagerService>();
            foreach (var found in Il2CppFindHelper.FindAllGameObjects())
            {
                var attack = found.GetComponent<Assets.Scripts.Game.Combat.ConstantAttacks.ConstantAttack>();
                if (attack == null || attack.weaponBase == null)
                {
                    continue;
                }

                var renderers = found.RuntimeGetComponentsInChildren<Renderer>(false);
                var at = found.transform.position;
                Plugin.Log.LogInfo($"[visuals] constant: owner {players.GetWeaponOwnerId(attack.weaponBase)?.ToString() ?? "me"} {attack.weaponBase.weaponData.eWeapon} "
                    + $"scale {found.transform.lossyScale.x:F2} renderers {renderers.Count(r => r.enabled && r.isVisible)}/{renderers.Count()} at {at.x:F0},{at.y:F0},{at.z:F0}");
            }
#endif
        }

        [System.Diagnostics.Conditional("DEBUG")]
        internal static void Describe(int weapon, uint id, GameObject projectile)
        {
            if (projectile == null || !described.Add(weapon))
            {
                return;
            }

            // Never let a diagnostic break the spawn it is called from.
            try
            {
                var text = new StringBuilder();
                foreach (var component in projectile.RuntimeGetComponentsInChildren<UnityEngine.Component>(true))
                {
                    // The wrapper's own type is just Component; the runtime class names the real one.
                    var type = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_name(
                        Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(((Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase)(object)component).Pointer));
                    text.Append(text.Length == 0 ? "" : ", ")
                        .Append(component.transform == projectile.transform ? "" : component.gameObject.name + "/")
                        .Append(System.Runtime.InteropServices.Marshal.PtrToStringAnsi(type));
                }

                Plugin.Log.LogInfo($"[proj-diag] weapon {(EWeapon)weapon} received copy '{projectile.name}': {text}.");
                traced[id] = (weapon, TRACED_SNAPSHOTS, new StringBuilder());
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning($"[proj-diag] could not describe weapon {weapon}: {ex.Message}");
            }
        }

        [System.Diagnostics.Conditional("DEBUG")]
        internal static void Snapshot(uint id, Vector3 position, Vector3 forward)
        {
            if (traced.Count == 0 || !traced.TryGetValue(id, out var trace))
            {
                return;
            }

            trace.text.Append(trace.text.Length == 0 ? "" : " | ")
                .Append($"pos {position.x:F1},{position.z:F1} fwd {forward.x:F2},{forward.y:F2},{forward.z:F2}");

            if (--trace.left > 0)
            {
                traced[id] = trace;
                return;
            }

            traced.Remove(id);
            Plugin.Log.LogInfo($"[proj-diag] weapon {(EWeapon)trace.weapon} first {TRACED_SNAPSHOTS} snapshots: {trace.text}.");
        }
    }
}
