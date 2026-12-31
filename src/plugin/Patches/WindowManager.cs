using Assets.Scripts.Managers;
using HarmonyLib;
using TeamBonk.Common;
using TeamBonk.Common.Models;
using TeamBonk.Configuration;
using TeamBonk.Helpers;
using TeamBonk.Patches.Enemies;
using TeamBonk.Scripts.Button;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using System.Linq;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Components;

namespace TeamBonk.Patches
{
    [HarmonyPatch(typeof(WindowManager))]
    internal static class WindowManagerPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly ILobbyViewService lobbyViewService = Plugin.Services.GetService<ILobbyViewService>();
        // Must be INetTransport: the inactive transport answers "all ready" from an empty peer set.
        private static readonly INetTransport udpClientService = Plugin.Services.GetService<INetTransport>();
        private static GameObject readyStatusDisplay;
        private static int activeId;
        private static string activeName;

        [HarmonyPostfix]
        [HarmonyPatch(nameof(WindowManager.WindowOpened))]
        public static void WindowOpened_Postfix(Window newWindow)
        {
            if (newWindow.name == "Menu" && Scripts.Modal.LobbyPanel.Current?.IsAway == true)
            {
                Scripts.Modal.LobbyPanel.Current.ReturnRequested();
                return;
            }

            if (newWindow.name == "Menu" && !Scripts.Modal.LobbyPanel.Reopening)
            {
                var keepLobby = (synchronizationService.HasRunEnded() || Helpers.RunReturn.GoesToLobby) && udpClientService.HasAllPeersConnected();
                EnemyPatch.EnemiesDistanceThrottler.ClearAll();
                Plugin.Instance.NetworkHandler.ResetNetworking(keepLobby);
                Plugin.Instance.NetPlayersDisplayer.ResetCards();
                Plugin.Instance.ResetWorldSize();
                Plugin.Instance.CameraSwitcher.ResetToLocalPlayer();
                Plugin.Instance.ClearPrefabs();
                Plugin.Instance.RestoreDeath(false);

                // Destroying the panel is its whole teardown (OnDestroy).
                var lobbyPanel = Scripts.Modal.LobbyPanel.Current;
                if (lobbyPanel != null)
                {
                    GameObject.Destroy(lobbyPanel.gameObject);
                }

                if (SpawnPlayerPortalPatches.WaitForLobbyCoroutine != null)
                {
                    CoroutineRunner.Instance.Stop(SpawnPlayerPortalPatches.WaitForLobbyCoroutine);

                    // Left set, the next session would never report that it has loaded.
                    SpawnPlayerPortalPatches.WaitForLobbyCoroutine = null;
                }

                if (keepLobby)
                {
                    Scripts.Modal.LobbyPanel.Reopen();
                }
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(WindowManager.Update))]
        public static void Update_Postix()
        {
            var window = WindowManager.activeWindow;
            if (window == null)
            {
                return; // most of a run
            }

            var id = window.GetInstanceID();
            if (id != activeId)
            {
                activeId = id;
                activeName = window.name; // a new string from the game each time it is asked
            }

            if (activeName == "W_Character" && ButtonManager.selectedButton2 == Plugin.Instance.PlayTogetherButton)
            {
                Plugin.Log.LogInfo("Resetting selected button");
                ButtonManager.selectedButton2 = WindowManager.activeWindow.allButtons.Count > 0 ? WindowManager.activeWindow.allButtons[0] : null;
            }

            if (activeName == "Maps And Stats")
            {
                if (Plugin.Instance.Mode.Mode == NetworkModeType.Friendlies && Plugin.Instance.Mode.Role == Role.Host)
                {
                    var mainMenu = Plugin.Instance.GetMainMenu();

                    var confirmButton = mainMenu.mapSelectionUi.btnConfirm;

                    if (confirmButton == null) return;

                    if (!lobbyViewService.AreGuestsReady || udpClientService.IsHandlingConnection())
                    {
                        confirmButton.state = MyButton.EButtonState.Inactive;
                        confirmButton.RefreshState();

                        if (!readyStatusDisplay)
                        {
                            CreateReadyStatusDisplay(mainMenu.tabMaps.transform);
                        }

                        UpdateReadyStatusDisplay();
                    }
                    else
                    {
                        confirmButton.state = MyButton.EButtonState.Active;
                        confirmButton.RefreshState();

                        DestroyReadyStatusDisplay();
                    }
                }
                else
                {
                    if (readyStatusDisplay)
                    {
                        DestroyReadyStatusDisplay();
                    }
                }
            }
        }

        private static void CreateReadyStatusDisplay(Transform parent)
        {
            DestroyReadyStatusDisplay();

            readyStatusDisplay = new GameObject("ReadyStatusDisplay");
            readyStatusDisplay.transform.SetParent(parent, false);

            var rectTransform = readyStatusDisplay.AddComponent<RectTransform>();
            rectTransform.anchorMin = new Vector2(1f, 1f);
            rectTransform.anchorMax = new Vector2(1f, 1f);
            rectTransform.pivot = new Vector2(1f, 1f);
            rectTransform.anchoredPosition = new Vector2(-200f, -40f);
            rectTransform.sizeDelta = new Vector2(400f, 80f);

            readyStatusDisplay.transform.SetAsLastSibling();

            var textObj = new GameObject("StatusText");
            textObj.transform.SetParent(readyStatusDisplay.transform, false);

            var textRectTransform = textObj.AddComponent<RectTransform>();
            textRectTransform.anchorMin = new Vector2(0f, 1f);
            textRectTransform.anchorMax = new Vector2(1f, 1f);
            textRectTransform.pivot = new Vector2(1f, 1f);
            textRectTransform.anchoredPosition = new Vector2(0f, 0f);
            textRectTransform.sizeDelta = new Vector2(0f, 80f);

            var text = textObj.AddComponent<TextMeshProUGUI>();
            text.enableWordWrapping = false;
            text.alignment = TextAlignmentOptions.TopRight;
            text.fontSize = 36;
        }

        private static void UpdateReadyStatusDisplay()
        {
            if (!readyStatusDisplay) return;

            var textObj = readyStatusDisplay.transform.Find("StatusText");
            if (textObj == null) return;

            var text = textObj.GetComponent<TextMeshProUGUI>();
            if (text == null) return;

            var waitingFor = lobbyViewService.GetMembers().Where(m => !m.IsHost && !m.IsReady).Select(m => m.Name);
            text.text = $"Waiting for {string.Join(", ", waitingFor)}";
        }

        private static void DestroyReadyStatusDisplay()
        {
            if (readyStatusDisplay)
            {
                GameObject.Destroy(readyStatusDisplay);
                readyStatusDisplay = null;
            }
        }
    }
}
