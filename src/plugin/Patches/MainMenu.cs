using HarmonyLib;
using TeamBonk.Common;
using TeamBonk.Configuration;
using TeamBonk.Helpers;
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

        private const string ButtonLabel = "Multiplayer";

        [HarmonyPrefix]
        [HarmonyPatch(nameof(MainMenu.Awake))]
        public static void Awake_Prefix() => SaveManagerPatches.OnMainMenu();

        // First: an exception in another mod's postfix ends the ones after it, and with them the way into a lobby.
        [HarmonyPostfix, HarmonyPriority(Priority.First)]
        [HarmonyPatch(nameof(MainMenu.Start))]
        public static void Start_Postfix(MainMenu __instance)
        {
            Pictures.Prepare();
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
            textWrapper.t_text.text = ButtonLabel;

            // Under PLAY, in the size and colour of the buttons below it. worldPositionStays: false, or it comes out larger.
            var sample = __instance.btnUnlocks.GetComponent<ButtonTextWrapper>().t_text;
            textWrapper.t_text.fontSize = sample.fontSize;
            textWrapper.t_text.transform.localScale = UnityEngine.Vector3.one;
            go.name = "B_Multiplayer";
            go.transform.SetParent(playBtn.transform.parent, false);
            go.transform.SetSiblingIndex(playBtn.transform.GetSiblingIndex() + 1);

            Plugin.Instance.PlayTogetherButton = customButton;
            Plugin.Instance.SetMainMenu(__instance);
            SteamFriends.Instance.ChooseMode();
            SteamInvites.Follow();
            UpdateCheck.OnMainMenu();
            CoroutineRunner.Instance.Run(MarkUpdate(go.transform));
        }

        /// <summary>The game's own "!" on our button while a newer version is out. Goes again when betas are switched off.</summary>
        private static System.Collections.IEnumerator MarkUpdate(UnityEngine.Transform button)
        {
            UnityEngine.GameObject mark = null;
            while (button != null)
            {
                var isOut = UpdateCheck.State != UpdateCheck.Step.None;
                if (isOut && mark == null && UnityEngine.Object.FindObjectOfType<MenuAlerts>(true) is { } alerts)
                {
                    mark = UnityEngine.Object.Instantiate(alerts.alertUnlocks, button, false);
                    mark.name = "Alert";
                }

                if (mark != null && mark.activeSelf != isOut)
                {
                    mark.SetActive(isOut);
                }

                yield return new UnityEngine.WaitForSeconds(1f);
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(MainMenu.GoToMapSelection))]
        public static bool GoToMapSelection_Prefix(MainMenu __instance)
        {
            if (!Plugin.Instance.NetworkHandler.HasSession)
            {
                return true;
            }

            if (synchronizationService.IsLoading())
            {
                return false;
            }

            var lobby = LobbyPanel.Current;
            if (lobby == null || lobby.IsChoosingMap)
            {
                return true;
            }

            // CONFIRM on the character screen, which leads back to the lobby here.
            lobby.CharacterConfirmed();
            __instance.GoToMenu();
            return false;
        }

        /// <summary>The X of the map screen leads back to the lobby, not to the character screen.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(MainMenu.GoToCharacterSelection))]
        public static bool GoToCharacterSelection_Prefix(MainMenu __instance)
        {
            if (LobbyPanel.Current == null || !LobbyPanel.Current.IsChoosingMap)
            {
                return true;
            }

            __instance.GoToMenu();
            return false;
        }

        /// <summary>Restores the button text, which otherwise disappears.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(MainMenu.GoToMenu))]
        public static void GoToMenu_Postfix()
        {
            if (Plugin.Instance.PlayTogetherButton != null)
            {
                var textWrapper = Plugin.Instance.PlayTogetherButton.GetComponent<ButtonTextWrapper>();
                textWrapper.t_text.text = ButtonLabel;
            }
        }
    }
}
