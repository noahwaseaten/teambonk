using System;
using System.Collections.Generic;
using System.Linq;
using TeamBonk.Configuration;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// The optional look that sets the attacks of teammates apart from your own: all still there, but dimmer and bluish. Only this
    /// machine's picture changes. The colours lie on top of the material (a property block), so taking them off again is exact: the
    /// game uses the same objects again and again, for everyone's attacks.
    /// </summary>
    internal static class TeammateLook
    {
        private static readonly Color Tint = new(0.45f, 0.65f, 1f);
        private const float Opacity = 0.5f;
        private const int FirstTransparentQueue = 2501;

        /// <summary>What the game's shaders call the colours that light up an effect.</summary>
        private static readonly string[] ColourNames =
        [
            "_Color", "_TintColor", "_Tint", "_MainColor", "_AlbedoColor", "_EmissionColor", "_GoochBrightColor", "_GoochDarkColor",
            "_TopColor", "_MidColor", "_BottomColor", "_RimBrightColor", "_RimDarkColor", "_RimColor",
        ];

        private static readonly HashSet<int> changed = [];
        private static int[] colours;
        private static MaterialPropertyBlock block;
        private static bool failed;

        private static IPlayerManagerService Players => Plugin.Services.GetRequiredService<IPlayerManagerService>();

        internal static void Apply(GameObject effect, uint owner)
        {
            if (failed || effect == null || !ModConfig.TintTeammateAttacks.Value)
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
                colours ??= ColourNames.Select(Shader.PropertyToID).ToArray();
                block ??= new MaterialPropertyBlock();
                changed.Add(effect.GetInstanceID());
                foreach (var renderer in effect.RuntimeGetComponentsInChildren<Renderer>(true))
                {
                    TintOne(renderer);
                }
            }
            catch (Exception ex)
            {
                // Only looks: never in the way of the attack itself, and not once per projectile in the log.
                failed = true;
                Plugin.Log.LogWarning($"[look] teammates' attacks keep their own colours: {ex}");
            }
        }

        private static void TintOne(Renderer renderer)
        {
            var material = renderer.RuntimeGetSharedMaterial();
            if (material == null)
            {
                return;
            }

            // Less opacity on a solid thing does nothing, or cuts it away altogether.
            var opacity = material.renderQueue >= FirstTransparentQueue ? Opacity : 1f;
            block.Clear();
            foreach (var id in colours)
            {
                if (material.HasProperty(id))
                {
                    var colour = material.GetColor(id);
                    block.SetColor(id, new Color(colour.r * Tint.r, colour.g * Tint.g, colour.b * Tint.b, colour.a * opacity));
                }
            }

            renderer.SetPropertyBlock(block);
        }

        /// <summary>Back in the pool, or taken from it: the next one to use it may be you.</summary>
        internal static void Clear(GameObject effect)
        {
            if (changed.Count == 0 || effect == null || !changed.Remove(effect.GetInstanceID()))
            {
                return;
            }

            foreach (var renderer in effect.RuntimeGetComponentsInChildren<Renderer>(true))
            {
                renderer.SetPropertyBlock(null);
            }
        }

        /// <summary>The next stage: every object is new.</summary>
        internal static void Reset() => changed.Clear();
    }
}
