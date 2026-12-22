using HarmonyLib;
using TeamBonk.Scripts.NetPlayer;

namespace TeamBonk.Patches
{
    /// <summary>
    /// The icons on a teammate's panel are the game's, and every one of them listens for weapons taken from this player. So the panel
    /// showed what the final boss took here, and not what it took from them. CustomInventoryHud tells them itself.
    /// </summary>
    [HarmonyPatch(typeof(InventoryItemPrefabUI))]
    internal static class InventoryItemPrefabUiPatches
    {
        [HarmonyPrefix]
        [HarmonyPatch(nameof(InventoryItemPrefabUI.OnWeaponToggled))]
        public static bool OnWeaponToggled_Prefix(InventoryItemPrefabUI __instance) => !__instance.gameObject.name.StartsWith(CustomInventoryHud.WeaponName);
    }
}
