// Debug-only test tooling. See docs/netplay/05-local-testing.md.
#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Utility;
using TeamBonk.Helpers;
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>TB_LAB=seconds: that long into the run the host lists what is in the scene, then switches one thing at a time off and on again
    /// and writes down what it costs per frame.</summary>
    public partial class BotController
    {
        private static readonly float lab = float.TryParse(Environment.GetEnvironmentVariable("TB_LAB"), out var at) ? at : 0f;
        private bool labStarted;

        private void TickLab()
        {
            if (lab > 0f && !labStarted && IsAutoHost && TeamVote.IsPlaying() && MyTime.runTimer > lab)
            {
                labStarted = true;
                CoroutineRunner.Instance.Run(Lab());
            }
        }

        private static string KindOf(Component c) => ((Il2CppSystem.Object)(object)c).GetIl2CppType().Name;

        [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
        private static IEnumerator Lab()
        {
            static void List<T>(string what, Func<T, bool> which, Func<T, string> name) where T : UnityEngine.Object
            {
                var all = Il2CppFindHelper.FindAll<T>().Where(which).ToList();
                Plugin.Log.LogInfo($"[lab] {all.Count} {what}: {string.Join(", ", all.GroupBy(name).OrderByDescending(g => g.Count()).Take(45).Select(g => $"{g.Key} {g.Count()}"))}");
            }

            List<MonoBehaviour>("scripts", b => b.isActiveAndEnabled, KindOf);
            List<Renderer>("renderers", r => r.enabled && r.gameObject.activeInHierarchy, r => $"{KindOf(r)}/{r.gameObject.name}");
            List<Renderer>("visible", r => r.isVisible, r => $"{KindOf(r)}/{r.gameObject.name}");
            List<Renderer>("casting shadows", r => r.isVisible && r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off, KindOf);
            List<ParticleSystem>("particle systems", p => p.gameObject.activeInHierarchy, p => p.gameObject.name + (p.isPlaying ? "" : " (done)"));
            List<Animator>("animators", a => a.isActiveAndEnabled, a => $"{a.gameObject.name} {a.cullingMode}");
            List<Collider>("colliders", c => c.enabled && c.gameObject.activeInHierarchy, c => $"{KindOf(c)} layer {c.gameObject.layer}{(c.isTrigger ? " trigger" : "")}");
            List<Rigidbody>("bodies", b => b.gameObject.activeInHierarchy, b => $"layer {b.gameObject.layer}{(b.isKinematic ? " kinematic" : "")} {b.interpolation} {b.collisionDetectionMode}");
            List<Light>("lights", l => l.isActiveAndEnabled, l => $"{l.gameObject.name} {l.type} {l.shadows}");
            List<ReflectionProbe>("probes", p => p.isActiveAndEnabled, p => $"{p.gameObject.name} {p.mode} {p.refreshMode} {p.timeSlicingMode} {p.resolution}");
            List<Camera>("cameras", c => c.isActiveAndEnabled, c => $"{c.gameObject.name} mask {c.cullingMask:x} far {c.farClipPlane} {(c.targetTexture != null ? c.targetTexture.width + "px" : "screen")}");
            List<Canvas>("canvases", c => c.isActiveAndEnabled, c => $"{c.gameObject.name} {(c.isRootCanvas ? "root" : "")}{c.renderMode}");
            Plugin.Log.LogInfo($"[lab] shadows {QualitySettings.shadows} {QualitySettings.shadowDistance} {QualitySettings.shadowCascades} {QualitySettings.shadowResolution}, realtime probes {QualitySettings.realtimeReflectionProbes}, "
                + $"lod {QualitySettings.lodBias}, aa {QualitySettings.antiAliasing}, skin {QualitySettings.skinWeights}, autosync {Physics.autoSyncTransforms}, reuse {Physics.reuseCollisionCallbacks}, solver {Physics.defaultSolverIterations}, {Screen.width}x{Screen.height}");

            static (string, Func<Action>) Off<T>(string what, Func<T, bool> which) where T : Behaviour => (what, () =>
            {
                var them = Il2CppFindHelper.FindAll<T>().Where(b => b.isActiveAndEnabled && which(b)).ToList();
                them.ForEach(b => b.enabled = false);
                return () => them.ForEach(b => { if (b != null) b.enabled = true; });
            });
            static (string, Func<Action>) Hide(string what, Func<Renderer, bool> which) => (what, () =>
            {
                var them = Il2CppFindHelper.FindAll<Renderer>().Where(r => r.enabled && r.gameObject.activeInHierarchy && which(r)).ToList();
                them.ForEach(r => r.enabled = false);
                return () => them.ForEach(r => { if (r != null) r.enabled = true; });
            });

            var tests = new List<(string What, Func<Action> Do)>
            {
                ("nothing", () => () => { }),
                ("everything drawn", () =>
                {
                    var them = Il2CppFindHelper.FindAll<Camera>().Where(c => c.isActiveAndEnabled).Select(c => (c, c.cullingMask)).ToList();
                    them.ForEach(t => t.c.cullingMask = 0);
                    return () => them.ForEach(t => t.c.cullingMask = t.cullingMask);
                }),
                Off<Camera>("cameras into textures", c => c.targetTexture != null),
                Off<ReflectionProbe>("reflection probes", _ => true),
                Off<Light>("lights", l => l.shadows != LightShadows.None),
                ("shadows", () => { var was = QualitySettings.shadowDistance; QualitySettings.shadowDistance = 0f; return () => QualitySettings.shadowDistance = was; }),
                Off<MonoBehaviour>("post processing", b => KindOf(b) == "PostProcessLayer"),
                Off<Canvas>("canvases", c => c.isRootCanvas),
                Hide("particle drawing", r => KindOf(r) == "ParticleSystemRenderer"),
                ("particle simulation", () =>
                {
                    var them = Il2CppFindHelper.FindAll<ParticleSystem>().Where(p => p.isPlaying).ToList();
                    them.ForEach(p => p.Pause(false));
                    return () => them.ForEach(p => { if (p != null) p.Play(false); });
                }),
                Hide("skinned meshes", r => KindOf(r) == "SkinnedMeshRenderer"),
                Hide("meshes", r => KindOf(r) == "MeshRenderer"),
                Off<Animator>("animators", _ => true),
                ("physics", () => { var was = Time.fixedDeltaTime; Time.fixedDeltaTime = 1f; return () => Time.fixedDeltaTime = was; }),
            };
            static (string, Func<Action>) Bodies(string what, Action<Rigidbody> change, Action<Rigidbody> back) => (what, () =>
            {
                var them = Il2CppFindHelper.FindAll<Rigidbody>().Where(b => b.gameObject.layer == 6).ToList();
                them.ForEach(change);
                return () => them.ForEach(b => { if (b != null) back(b); });
            });
            static (string, Func<Action>) Apart(int layer) => ($"enemies against layer {layer} {LayerMask.LayerToName(layer)}", () =>
            {
                var was = Physics.GetIgnoreLayerCollision(6, layer);
                Physics.IgnoreLayerCollision(6, layer, true);
                return () => Physics.IgnoreLayerCollision(6, layer, was);
            });

            if (Environment.GetEnvironmentVariable("TB_LABSET") == "physics")
            {
                Plugin.Log.LogInfo($"[lab] layers {string.Join(", ", Enumerable.Range(0, 32).Select(l => $"{l} {LayerMask.LayerToName(l)}{(Physics.GetIgnoreLayerCollision(6, l) ? "" : " (hit by enemies)")}"))}; offset {Physics.defaultContactOffset}, sleep {Physics.sleepThreshold}, bounce {Physics.bounceThreshold}, velocity iterations {Physics.defaultSolverVelocityIterations}");
                tests.RemoveRange(0, tests.Count - 1);
                tests.Add(("simulation", () => { Physics.simulationMode = SimulationMode.Script; return () => Physics.simulationMode = SimulationMode.FixedUpdate; }));
                foreach (var layer in Enumerable.Range(0, 32).Where(l => LayerMask.LayerToName(l) != "" && !Physics.GetIgnoreLayerCollision(6, l)))
                {
                    tests.Add(Apart(layer));
                }

                tests.Add(Bodies("interpolation of enemies", b => b.interpolation = RigidbodyInterpolation.None, b => b.interpolation = RigidbodyInterpolation.Interpolate));
                tests.Add(Bodies("solver passes 4 to 1", b => b.solverIterations = 1, b => b.solverIterations = 4));
                tests.Add(Bodies("rotation by physics", b => b.freezeRotation = true, b => b.freezeRotation = false));
            }

            foreach (var kind in (Environment.GetEnvironmentVariable("TB_LABSCRIPTS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                tests.Add(Off<MonoBehaviour>(kind, b => KindOf(b) == kind));
            }

            foreach (var (what, run) in tests)
            {
                while (Assets.Scripts.Managers.EnemyManager.Instance.numEnemies < Configuration.ModConfig.TestSpawnEnemies.Value * 0.8f) yield return null;
                var (on, off, onFrames, offFrames) = (0f, 0f, 0, 0);
                for (var round = 0; round < 3; round++)
                {
                    for (var until = Time.realtimeSinceStartup + 0.6f; Time.realtimeSinceStartup < until; onFrames++)
                    {
                        yield return null;
                        while (MyTime.paused) yield return null;
                        on += Time.unscaledDeltaTime;
                    }

                    Action back = null;
                    try
                    {
                        back = run();
                    }
                    catch (Exception ex)
                    {
                        Plugin.Log.LogWarning($"[lab] {what}: {ex.Message}");
                    }

                    yield return null;
                    yield return null;
                    for (var until = Time.realtimeSinceStartup + 0.6f; Time.realtimeSinceStartup < until; offFrames++)
                    {
                        yield return null;
                        while (MyTime.paused) yield return null;
                        off += Time.unscaledDeltaTime;
                    }

                    back?.Invoke();
                    yield return null;
                    yield return null;
                }

                Plugin.Log.LogInfo($"[lab] {what}: {on / onFrames * 1000f:F2} ms with, {off / offFrames * 1000f:F2} ms without, costs {(on / onFrames - off / offFrames) * 1000f:F2} ms.");
            }

            Plugin.Log.LogInfo("[lab] done.");
        }
    }
}
#endif
