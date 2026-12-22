using Assets.Scripts.Objects.Particles___Effects.ParticleOpacity;
using HarmonyLib;
using TeamBonk.Helpers;

namespace TeamBonk.Patches.Projectiles
{
    /// <summary>The game sets the opacity of an effect from the player's own setting; for a teammate's model that setting counts for less.</summary>
    [HarmonyPatch(typeof(ParticleOpacity), "Refresh", typeof(bool))]
    internal static class TeammateOpacityPatch
    {
        private static void Prefix(ParticleOpacity __instance, out float __state)
        {
            __state = -1f;
            if (TeammateLook.IsFaded(__instance))
            {
                var visuals = SaveManager.Instance.config.cfVisualsSettings;
                __state = visuals.particle_opacity;
                visuals.particle_opacity = __state * TeammateLook.Opacity;
            }
        }

        private static void Finalizer(float __state)
        {
            if (__state >= 0f)
            {
                SaveManager.Instance.config.cfVisualsSettings.particle_opacity = __state;
            }
        }
    }
}
