using HarmonyLib;
using TeamBonk.Common;
using TeamBonk.Configuration;
using TeamBonk.Scripts.Button;
using TeamBonk.Scripts.Modal;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(MainMenu))]
    internal static class MainMenuPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetRequiredService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetRequiredService<IPlayerManagerService>();

        [HarmonyPostfix]
        [HarmonyPatch(nameof(MainMenu.Start))]
        public static void Start_Postfix(MainMenu __instance)
        {
            var playBtn = __instance.btnPlay;

            var go = UnityEngine.Object.Instantiate(playBtn.gameObject);

            // See Helpers/ButtonStyle: otherwise every hover throws.
            var style = TeamBonk.Helpers.ButtonStyle.CaptureAndRemove(go);

            UnityEngine.UI.Button button = go.GetComponentInChildren<UnityEngine.UI.Button>();
            if (button != null)
            {
                button.onClick = new();
            }

            var customButton = go.AddComponent<PlayTogetherButton>();
            style.ApplyTo(customButton);
            customButton.SetMainMenu(__instance);

            var textWrapper = go.GetComponent<ButtonTextWrapper>();
            textWrapper.t_text.text = TeamBonk.Helpers.ModVersionLabel.Name;

            var version = new UnityEngine.GameObject("VersionText");
            version.transform.SetParent(textWrapper.t_text.transform);
            version.transform.localPosition = new UnityEngine.Vector3(0, -35, 0);
            version.transform.localScale = UnityEngine.Vector3.one;

            var tmpText = textWrapper.t_text;
            var versionTmp = version.AddComponent<TMPro.TextMeshProUGUI>();
            versionTmp.font = tmpText.font;
            versionTmp.fontSize = tmpText.fontSize * 0.45f;
            versionTmp.alignment = tmpText.alignment;
            versionTmp.color = tmpText.color;


            var menuColumn = playBtn.transform.parent;
            AddSpacerAbove(menuColumn, go.transform, playBtn.transform);
            go.transform.SetParent(menuColumn);

            Plugin.Instance.PlayTogetherButton = customButton;
            Plugin.Instance.SetMainMenu(__instance);
        }

        /// <summary><c>SetParent</c> keeps world scale, so the clone is ~1.5x its rect (kept on purpose); the spacer absorbs the overhang.</summary>
        private static void AddSpacerAbove(UnityEngine.Transform menuColumn, UnityEngine.Transform button, UnityEngine.Transform reference)
        {
            var columnScale = menuColumn.lossyScale.y;
            var scaleRatio = columnScale > 0f ? button.lossyScale.y / columnScale / reference.localScale.y : 1f;

            var rect = button.GetComponent<UnityEngine.RectTransform>();
            var height = rect != null ? rect.rect.height : 0f;
            var pivotFromTop = rect != null ? 1f - rect.pivot.y : 0.5f;
            var overhang = (scaleRatio - 1f) * height * pivotFromTop;

            if (overhang <= 0.5f)
            {
                return;
            }

            var spacer = new UnityEngine.GameObject("TeamBonkSpacer");
            var spacerRect = spacer.AddComponent<UnityEngine.RectTransform>();
            spacer.transform.SetParent(menuColumn, false);
            spacerRect.sizeDelta = new UnityEngine.Vector2(0f, overhang);

            var element = spacer.AddComponent<UnityEngine.UI.LayoutElement>();
            element.minHeight = overhang;
            element.preferredHeight = overhang;
            element.flexibleHeight = 0f;
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(MainMenu.GoToMapSelection))]
        public static bool GoToMapSelection_Prefix()
        {
            if (!Plugin.Instance.NetworkHandler.HasSession)
            {
                return true;
            }

            if (synchronizationService.IsLoading())
            {
                return false;
            }

            synchronizationService.OnSelectedCharacter();

            var isHost = synchronizationService.IsServerMode() ?? false;
            if (!isHost)
            {
                Plugin.Instance.ShowModal("Waiting for the host...");
                return false;
            }

            return true;
        }

        /// <summary>Restores the button text, which otherwise disappears.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(MainMenu.GoToMenu))]
        public static void GoToMenu_Postfix()
        {
            if (Plugin.Instance.PlayTogetherButton != null)
            {
                var textWrapper = Plugin.Instance.PlayTogetherButton.GetComponent<ButtonTextWrapper>();
                textWrapper.t_text.text = TeamBonk.Helpers.ModVersionLabel.Name;
            }
        }
    }
}
