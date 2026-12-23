using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Objects.Particles___Effects.ParticleOpacity;
using TeamBonk.Configuration;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// The optional look that sets the attacks of teammates apart from your own: the same colours, but see-through. Only this machine's
    /// picture changes. Their effects get see-through copies of their materials. The game uses the same objects again for everyone's
    /// attacks, so all of it is taken off when one goes back to its pool.
    /// </summary>
    internal static class TeammateLook
    {
        private const int FirstTransparentQueue = 2501;
        private const int TransparentQueue = 3000;
        private const float One = 1f, SrcAlpha = 5f, OneMinusSrcAlpha = 10f; // UnityEngine.Rendering.BlendMode

        /// <summary>What the game's shaders call the colour that holds the opacity.</summary>
        private static readonly string[] ColourNames = ["_Color", "_TintColor", "_Tint", "_MainColor", "_AlbedoColor"];

        private static readonly HashSet<int> changed = [];
        private static readonly Dictionary<int, Material[]> originals = [];
        private static readonly Dictionary<(int, float), Material> seeThrough = [];
        /// <summary>The game's particle shaders. In them opacity only takes pixels away, and what is left stays solid.</summary>
        private const string PixelShaders = "Archanor VFX/";
        private const string PixelTexture = "_TextureSample";

        /// <summary>Whose attack is being drawn right now, for effects that the game itself takes from a pool.</summary>
        internal static uint? DrawingFor { get; set; }

        /// <summary>The <c>ParticleOpacity</c> components that hold a model: see <see cref="Apply"/>.</summary>
        private static readonly HashSet<int> faded = [];

        private static bool failed;

        private static IPlayerManagerService Players => Plugin.Services.GetRequiredService<IPlayerManagerService>();

        internal static float Opacity => Mathf.Clamp(ModConfig.TeammateAttackOpacity.Value, 0.1f, 1f);

        internal static bool IsFaded(ParticleOpacity effect) => faded.Count > 0 && faded.Contains(effect.GetInstanceID());

        internal static void Apply(GameObject effect, uint owner)
        {
            if (failed || effect == null || !ModConfig.FadeTeammateAttacks.Value)
            {
                return;
            }

            if (Players.IsLocalConnectionId(owner))
            {
                Clear(effect);
                return;
            }

            try
            {
                changed.Add(effect.GetInstanceID());
                var byGame = new HashSet<int>();
                foreach (var opacity in effect.RuntimeGetComponentsInChildren<ParticleOpacity>(true))
                {
                    // The game keeps writing the opacity of models, so there it has to come from the game (TeammateOpacityPatch).
                    if (opacity.meshRenderer != null && opacity.meshRenderer.Length > 0)
                    {
                        faded.Add(opacity.GetInstanceID());
                        Collect(byGame, opacity.meshRenderer);
                        Collect(byGame, opacity.particleSystems);
                        Collect(byGame, opacity.trails);
                        Collect(byGame, opacity.lines);
                        opacity.Refresh(true);
                    }
                }

                foreach (var renderer in effect.RuntimeGetComponentsInChildren<Renderer>(true))
                {
                    Fade(renderer, byGame.Contains(renderer.gameObject.GetInstanceID()) ? 1f : Opacity);
                }
            }
            catch (Exception ex)
            {
                // Only looks: never in the way of the attack itself, and not once per projectile in the log.
                failed = true;
                Plugin.Log.LogWarning($"[look] teammates' attacks stay as they are: {ex}");
            }
        }

        /// <summary>In the middle of a run: what lasts, like an aura, changes now, and everything else with the next attack.</summary>
        internal static void Switched()
        {
            foreach (var teammate in Players.GetAllSpawnedNetPlayers())
            {
                teammate.RefreshLook();
            }
        }

        private static void Collect<T>(HashSet<int> into, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase<T> parts) where T : Component
        {
            foreach (var part in parts ?? Enumerable.Empty<T>())
            {
                if (part != null)
                {
                    into.Add(part.gameObject.GetInstanceID());
                }
            }
        }

        private static void Fade(Renderer renderer, float opacity)
        {
            var id = renderer.GetInstanceID();
            if (originals.ContainsKey(id))
            {
                return;
            }

            var materials = renderer.RuntimeGetSharedMaterials();
            if (materials == null || materials.Length == 0)
            {
                return;
            }

            originals[id] = materials;
            renderer.RuntimeSetSharedMaterials(materials.Select(m => SeeThrough(m, opacity)).ToArray());
        }

        private static Material SeeThrough(Material material, float opacity)
        {
            if (material == null)
            {
                return null;
            }

            if (seeThrough.TryGetValue((material.GetInstanceID(), opacity), out var copy) && copy != null)
            {
                return copy;
            }

            if (material.shader.name.StartsWith(PixelShaders) && material.HasProperty(PixelTexture))
            {
                var tint = material.HasProperty("_Tint") ? material.GetColor("_Tint") : Color.white;
                copy = new Material(Shader.Find("Sprites/Default"))
                {
                    mainTexture = material.GetTexture(PixelTexture),
                    renderQueue = TransparentQueue,
                    hideFlags = HideFlags.DontUnloadUnusedAsset,
                    color = new Color(tint.r, tint.g, tint.b, tint.a * opacity),
                };
                seeThrough[(material.GetInstanceID(), opacity)] = copy;
#if DEBUG
                Plugin.Log.LogInfo($"[look] {material.name}: redrawn see-through, {opacity}");
#endif
                return copy;
            }

            copy = new Material(material) { hideFlags = HideFlags.DontUnloadUnusedAsset };
            var isSolid = material.renderQueue < FirstTransparentQueue;
            var isAdditive = !isSolid && Value(material, "_DstBlend", "_BlendDst") == One;
            if (isSolid)
            {
                Set(copy, "_Surface", 1f);
                Set(copy, "_Mode", 2f);
                Set(copy, "_SrcBlend", SrcAlpha);
                Set(copy, "_DstBlend", OneMinusSrcAlpha);
                Set(copy, "_BlendSrc", SrcAlpha);
                Set(copy, "_BlendDst", OneMinusSrcAlpha);
                copy.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                copy.EnableKeyword("_ALPHABLEND_ON");
                copy.renderQueue = TransparentQueue;
            }

            foreach (var name in ColourNames)
            {
                if (copy.HasProperty(name))
                {
                    var colour = copy.GetColor(name);
                    var light = isAdditive ? opacity : 1f; // added light has no opacity of its own
                    copy.SetColor(name, new Color(colour.r * light, colour.g * light, colour.b * light, colour.a * opacity));
                }
            }

            seeThrough[(material.GetInstanceID(), opacity)] = copy;
#if DEBUG
            Plugin.Log.LogInfo($"[look] {material.name}: shader {material.shader.name}, queue {material.renderQueue}, surface {Value(material, "_Surface", "_Mode")}, "
                + $"blend {Value(material, "_SrcBlend", "_BlendSrc")}/{Value(material, "_DstBlend", "_BlendDst")}, zwrite {Value(material, "_ZWrite", "_ZWrite")}, "
                + $"colours {string.Join(" ", ColourNames.Where(n => material.HasProperty(n)))}");
#endif
            return copy;
        }

        private static float Value(Material material, string name, string otherName) =>
            material.HasProperty(name) ? material.GetFloat(name) : material.HasProperty(otherName) ? material.GetFloat(otherName) : -1f;

        private static void Set(Material material, string name, float value)
        {
            if (material.HasProperty(name))
            {
                material.SetFloat(name, value);
            }
        }

        /// <summary>Back in the pool, or taken from it: the next one to use it may be you.</summary>
        internal static void Clear(GameObject effect)
        {
            if (changed.Count == 0 || effect == null || !changed.Remove(effect.GetInstanceID()))
            {
                return;
            }

            foreach (var opacity in effect.RuntimeGetComponentsInChildren<ParticleOpacity>(true))
            {
                if (faded.Remove(opacity.GetInstanceID()))
                {
                    opacity.Refresh(true);
                }
            }

            foreach (var renderer in effect.RuntimeGetComponentsInChildren<Renderer>(true))
            {
                if (originals.Remove(renderer.GetInstanceID(), out var materials))
                {
                    renderer.RuntimeSetSharedMaterials(materials);
                }
            }
        }

        /// <summary>The next stage: every object is new.</summary>
        internal static void Reset()
        {
            changed.Clear();
            faded.Clear();
            originals.Clear();
            foreach (var copy in seeThrough.Values)
            {
                if (copy != null)
                {
                    UnityEngine.Object.Destroy(copy);
                }
            }

            seeThrough.Clear();
        }
    }
}
