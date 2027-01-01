using Assets.Scripts.Saves___Serialization.Progression.Stats;
using HarmonyLib;
using TeamBonk.Helpers;

namespace TeamBonk.Patches
{
    /// <summary>The game has no name and no picture for the Team Bonk in the damage list of the end screen.</summary>
    [HarmonyPatch(typeof(DamageSourceEntry), nameof(DamageSourceEntry.Set))]
    internal static class DamageSourceEntryPatches
    {
        [HarmonyPostfix]
        public static void Set_Postfix(DamageSourceEntry __instance, DamageSource dmgSource)
        {
            if (dmgSource?.damageSource == BigBonk.Source)
            {
                __instance.t_sourceName.text = BigBonk.Source;
                __instance.icon.texture = BigBonk.Icon;
            }
        }
    }
}
