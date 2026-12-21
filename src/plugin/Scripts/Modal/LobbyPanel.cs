using Assets.Scripts.Managers;
using TeamBonk.Configuration;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Button;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Components;
using UnityEngine.UI;

namespace TeamBonk.Scripts.Modal
{
    /// <summary>Buttons clone the game's PLAY button: <c>Window</c> only focuses <c>MyButton</c>s. See <c>docs/ui/</c>.</summary>
    internal class LobbyPanel : MonoBehaviour
    {
        private const string PrefabPath = "Assets/Prefabs/LobbyPanel.prefab";

        /// <summary>Resolved in Awake, not statically: IL2CPP registration runs the static ctor before DI exists.</summary>
        private ILobbyViewService lobbyViewService;

        private IUiAssetService uiAssetService;

        private INetplaySessionService sessionService;

        private NetTransportService transport;

        private enum View { Home, Entry, Working, Lobby, Options }

        /// <summary>What the text entry is for.</summary>
        private enum Entry { Join, Name, Server }

        private View view = View.Home;
        private Entry entry;
        private string entryText = "";

        /// <summary>So a status repeated every refresh does not reset its own hold timer.</summary>
        private string shownSessionMessage = "";

        /// <summary>Rebuilt on a timer, not per frame: each rebuild allocates and touches TMP.</summary>
        private const float RefreshIntervalSeconds = 0.5f;

        private float refreshAccumulator;

        /// <summary>Label height + 2 x padding = 52 units: ButtonTextWrapper.Refresh sizes the background from the label rect.</summary>
        private const float ButtonLabelFontSize = 30f;

        private const float ButtonLabelHeight = 40f;

        private const int ButtonLabelPaddingY = 6;

        private const float StatusHoldSeconds = 4f;

        private float statusClearAt;

        private MainMenu mainMenu;

        private GameObject root;

        /// <summary>Teardown destroys this, not the prefab, or an empty canvas leaks per open.</summary>
        private GameObject canvasObject;

        /// <summary>Groups, not SetActive: see <see cref="HideMainMenuChrome"/>.</summary>
        private readonly List<CanvasGroup> hiddenMenuGroups = [];

        private TextMeshProUGUI titleText;
        private TextMeshProUGUI codeText;
        private TextMeshProUGUI statusTextField;
        private Transform memberListRoot;
        private GameObject memberRowTemplate;
        private Transform buttonContainer;

        private readonly List<GameObject> memberRows = [];

        private bool warnedAboutButtonOverflow;

        private readonly List<CustomButton> buttons = [];

        // Home
        private CustomButton hostButton;
        private CustomButton joinButton;
        private readonly CustomButton[] lanButtons = new CustomButton[3];
        private IReadOnlyList<Common.Net.LanGame> lanGames = [];
        private CustomButton nameButton;
        private CustomButton serverButton;
        private CustomButton backToMenuButton;

        // Text entry
        private CustomButton confirmButton;
        private CustomButton addLetterButton, nextLetterButton, previousLetterButton, deleteLetterButton;
        private CustomButton pasteButton;
        private CustomButton cancelEntryButton;

        // Working
        private CustomButton stopButton;

        // Lobby
        private CustomButton copyInviteButton;
        private CustomButton readyButton;
        private CustomButton startButton;
        private CustomButton optionsButton;
        private CustomButton leaveLobbyButton;

        // Options
        private CustomButton saveToggleButton;
        private CustomButton sharedExpToggleButton;
        private CustomButton projectileCapToggleButton;
        private CustomButton enemyCapToggleButton;
        private CustomButton chestSkipToggleButton;
        private CustomButton duoShrineToggleButton;
        private CustomButton endlessToggleButton;
        private CustomButton optionsBackButton;

        /// <summary>The options view replaces the lobby view until Back.</summary>
        private bool showingOptions;

        // Prefab column offsets, saved so the lobby view can restore them exactly.
        private bool columnLayoutSaved;
        private bool columnInOptionsLayout;
        private Vector2 columnOffsetMin;
        private Vector2 columnOffsetMax;

        /// <summary>Added <b>after</b> the buttons exist; see <see cref="Build"/>.</summary>
        private Window lobbyWindow;

        internal Action OnClosed { get; set; }

        internal Action OnContinueRequested { get; set; }

        /// <summary>Unity null on purpose: a destroyed panel reads as null.</summary>
        internal static LobbyPanel Current { get; private set; }

        /// <summary>Does not start a session; the caller does.</summary>
        internal static LobbyPanel Open(MainMenu menu)
        {
            if (Current != null)
            {
                return Current;
            }

            var panelObj = new GameObject("LobbyPanel");
            var panel = panelObj.AddComponent<LobbyPanel>();

            // Before the component builds itself in Start.
            panel.Initialize(menu);

            panel.OnContinueRequested = () => GoToCharacterSelection(menu);
            return panel;
        }

        private static void GoToCharacterSelection(MainMenu menu)
        {
            menu.GoToCharacterSelection();

            var characterMenu = Helpers.WindowCast.AsCharacterMenu(WindowManager.activeWindow);
            if (characterMenu == null || characterMenu.characterButtons == null)
            {
                return;
            }

            if (characterMenu.characterButtons.Count > 0)
            {
                characterMenu.selectedButton = characterMenu.characterButtons[0];
            }

            if (characterMenu.b_confirm != null)
            {
                characterMenu.b_confirm.SetInteractable(false);
            }
        }

        /// <summary>Call before the component's Start.</summary>
        internal void Initialize(MainMenu menu)
        {
            mainMenu = menu;
        }

        public void Awake()
        {
            Current = this;

            lobbyViewService = Plugin.Services.GetService<ILobbyViewService>();
            uiAssetService = Plugin.Services.GetService<IUiAssetService>();
            sessionService = Plugin.Services.GetService<INetplaySessionService>();
            transport = Plugin.Services.GetService<NetTransportService>();

            // Unconditional on purpose: tells "never ran" from "ran but invisible".
            Plugin.Log.LogInfo(
                $"[lobby] LobbyPanel.Awake; lobby service: {lobbyViewService != null}, "
                + $"asset service: {uiAssetService != null}");
        }

        public void Start()
        {
            Build();
        }

        /// <summary>Buttons first: adding <c>Window</c> caches <c>allButtons</c> immediately.</summary>
        private void Build()
        {
            if (uiAssetService == null)
            {
                Plugin.Log.LogError("[lobby] No UI asset service; the lobby panel cannot be shown.");
                return;
            }

            // Async: the sync entry points cannot marshal the asset name. Callback fires exactly once.
            uiAssetService.RequestPrefab(PrefabPath, BuildFromPrefab);
        }

        private void BuildFromPrefab(GameObject prefab)
        {
            // The panel may be destroyed while the load is in flight.
            if (this == null || prefab == null)
            {
                if (prefab == null)
                {
                    Plugin.Log.LogError("[lobby] UI bundle unavailable; the lobby panel cannot be shown.");
                }

                return;
            }

            root = Instantiate(prefab);
            root.name = "MTLobbyPanel";
            canvasObject = CreateCanvas();
            root.transform.SetParent(canvasObject.transform, false);

            if (!BindPrefabChildren())
            {
                return;
            }

            ApplyGameFont();
            HideMainMenuChrome();

            EventManager.SubscribeLobbyStartRequestedEvents(OnLobbyStartRequested);

            CreateButtons();

            lobbyWindow = root.AddComponent<Window>();

            Refresh();

            Plugin.Log.LogInfo("[lobby] LobbyPanel built from prefab and refreshed.");
        }

        /// <summary>Own canvas with a high sortingOrder, so the game's canvas cannot reorder us.</summary>
        private GameObject CreateCanvas()
        {
            var canvasObj = new GameObject("MTLobbyCanvas");

            var canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            // Well clear of the game's canvases, not just one above.
            canvas.sortingOrder = 1000;

            var scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;

            // Height only: a width blend overflows the card vertically on ultrawide screens.
            scaler.matchWidthOrHeight = 1f;

            canvasObj.AddComponent<GraphicRaycaster>();

            return canvasObj;
        }

        /// <summary>Child names are the prefab contract; a missing one fails loudly.</summary>
        private bool BindPrefabChildren()
        {
            titleText = FindText("Panel/Title");
            codeText = FindText("Panel/Subtitle");
            statusTextField = FindText("Panel/Status");
            memberListRoot = root.transform.Find("Panel/Members");
            buttonContainer = root.transform.Find("Panel/Buttons");

            memberRowTemplate = memberListRoot == null
                ? null
                : memberListRoot.Find("MemberRow")?.gameObject;

            if (titleText == null || memberListRoot == null || buttonContainer == null || memberRowTemplate == null)
            {
                Plugin.Log.LogError(
                    "[lobby] Prefab contract broken - missing Title, Members, Buttons or MemberRow. "
                    + "See docs/ui/01-ui-asset-bundle.md; child names are API.");
                return false;
            }

            memberRowTemplate.SetActive(false);
            return true;
        }

        private TextMeshProUGUI FindText(string path)
        {
            var child = root.transform.Find(path);
            return child == null ? null : child.GetComponent<TextMeshProUGUI>();
        }

        /// <summary>The bundle ships no font; every TMP label uses the game's.</summary>
        private void ApplyGameFont()
        {
            var source = GameFontSource();
            if (source == null)
            {
                Plugin.Log.LogWarning("[lobby] No game font found to apply; the panel will use the bundle's default.");
                return;
            }

            // IL2CPP: the generic GetComponentsInChildren<T> does not bind; use the wrapper.
            foreach (var label in root.RuntimeGetComponentsInChildren<TextMeshProUGUI>(true))
            {
                label.font = source.font;
                label.fontSharedMaterial = source.fontSharedMaterial;
            }
        }

        private TextMeshProUGUI GameFontSource()
        {
            var source = mainMenu == null || mainMenu.btnPlay == null
                ? null
                : mainMenu.btnPlay.GetComponentInChildren<TextMeshProUGUI>();

            return source == null || source.font == null ? null : source;
        }

        /// <summary>CanvasGroup, never SetActive(false): disabling a Window makes the game hide the cursor.</summary>
        private void HideMainMenuChrome()
        {
            if (mainMenu == null)
            {
                return;
            }

            foreach (var menuRoot in new[] { mainMenu.tabMenu, mainMenu.leaderboards, mainMenu.quickQuests })
            {
                if (menuRoot == null || !menuRoot.activeSelf)
                {
                    continue;
                }

                var group = menuRoot.GetComponent<CanvasGroup>() ?? menuRoot.AddComponent<CanvasGroup>();
                group.alpha = 0f;
                group.interactable = false;
                group.blocksRaycasts = false;
                hiddenMenuGroups.Add(group);
            }
        }

        private void RestoreMainMenuChrome()
        {
            foreach (var group in hiddenMenuGroups)
            {
                if (group != null)
                {
                    group.alpha = 1f;
                    group.interactable = true;
                    group.blocksRaycasts = true;
                }
            }

            hiddenMenuGroups.Clear();
        }

        private void CreateButtons()
        {
            // DestroyImmediate: the column is measured later this frame.
            for (var i = buttonContainer.childCount - 1; i >= 0; i--)
            {
                DestroyImmediate(buttonContainer.GetChild(i).gameObject);
            }

            hostButton = CreateButton("HostButton", "Host Game", () => sessionService.Host());
            joinButton = CreateButton("JoinButton", "Join by Code or IP", () => OpenEntry(Entry.Join, ""));
            for (var i = 0; i < lanButtons.Length; i++)
            {
                var slot = i;
                lanButtons[i] = CreateButton($"LanGame{i}", "", () => JoinLan(slot));
            }

            nameButton = CreateButton("NameButton", "", () => OpenEntry(Entry.Name, ModConfig.PlayerName.Value));
            serverButton = CreateButton("ServerButton", "", () => OpenEntry(Entry.Server, ServerSetting()));
            backToMenuButton = CreateButton("BackToMenuButton", "Back", Leave);

            addLetterButton = CreateButton("EntryAddLetterButton", "", AddLetter);
            nextLetterButton = CreateButton("EntryNextLetterButton", "", () => StepLetter(1));
            previousLetterButton = CreateButton("EntryPreviousLetterButton", "", () => StepLetter(-1));
            deleteLetterButton = CreateButton("EntryDeleteLetterButton", "Delete", DeleteLetter);
            confirmButton = CreateButton("EntryConfirmButton", "OK", ConfirmEntry);
            pasteButton = CreateButton("EntryPasteButton", "Paste", PasteEntry);
            cancelEntryButton = CreateButton("EntryCancelButton", "Cancel", () => SetView(View.Home));

            stopButton = CreateButton("LobbyStopButton", "Stop", () => sessionService.Cancel());

            copyInviteButton = CreateButton("CopyInviteButton", "Copy Invite", OnCopyInviteClicked);
            readyButton = CreateButton("LobbyReadyButton", "Ready", OnReadyClicked);
            startButton = CreateButton("LobbyStartButton", "Start", OnStartClicked);
            optionsButton = CreateButton("NetplayOptionsButton", "Options", () => SetShowingOptions(true));
            leaveLobbyButton = CreateButton("LeaveLobbyButton", "Leave Lobby", () => sessionService.Cancel());

            saveToggleButton = CreateToggle("SaveToggleButton", ModConfig.AllowSavesDuringNetplay);
            sharedExpToggleButton = CreateToggle("SharedExpToggleButton", ModConfig.EnabledSharedExperience);
            projectileCapToggleButton = CreateToggle("ProjectileCapToggleButton", ModConfig.NoProjectileCap);
            enemyCapToggleButton = CreateToggle("EnemyCapToggleButton", ModConfig.NoEnemyCap);
            chestSkipToggleButton = CreateToggle("ChestSkipToggleButton", ModConfig.SkipChestAnimation);
            duoShrineToggleButton = CreateToggle("DuoShrineToggleButton", ModConfig.ShrineDuoBoost);
            endlessToggleButton = CreateToggle("EndlessToggleButton", ModConfig.EndlessRun);
            optionsBackButton = CreateButton("OptionsBackButton", "Back", () => SetShowingOptions(false));
        }

        // ---------------------------------------------------------------- views

        /// <summary>The session decides the view, except for the text entry and the options the player opened.</summary>
        private void Refresh()
        {
            if (lobbyViewService == null || memberListRoot == null)
            {
                return;
            }

            var next = sessionService.IsBusy ? View.Working
                : lobbyViewService.IsInLobby ? showingOptions ? View.Options : View.Lobby
                : view == View.Entry ? View.Entry
                : View.Home;

            if (next != view)
            {
                SetView(next);
                return;
            }

            RefreshView();
        }

        private void SetView(View next)
        {
            view = next;
            warnedAboutButtonOverflow = false;
            RefreshView();

            // Controllers and keyboards need a selected button on every screen.
            foreach (var button in buttons)
            {
                if (button != null && button.gameObject.activeSelf && button.state == MyButton.EButtonState.Active)
                {
                    ButtonManager.ForceHoverButton(button);
                    break;
                }
            }
        }

        private void RefreshView()
        {
            var inLobby = view == View.Lobby;
            if (memberListRoot.gameObject.activeSelf != inLobby)
            {
                memberListRoot.gameObject.SetActive(inLobby);
            }

            // These need the full height for their buttons.
            SetOptionsColumnLayout(view is View.Home or View.Options or View.Entry);

            switch (view)
            {
                case View.Home: RefreshHome(); break;
                case View.Entry: RefreshEntry(); break;
                case View.Lobby: RefreshLobby(); break;
                case View.Options: RefreshOptions(); break;
                case View.Working:
                    SetTexts("Play Together", sessionService.StatusMessage);
                    ShowOnly(stopButton);
                    break;
            }

            // Last: the registry is a snapshot, so hidden buttons would stay focusable.
            lobbyWindow?.FindAllButtonsInWindow();

            WarnIfButtonColumnOverflows();
        }

        private void RefreshHome()
        {
            transport.Session.SearchLan();
            lanGames = transport.Session.LanGames;

            SetTexts("Play Together", lanGames.Count > 0 ? "Games on your network are listed below" : "Looking for games on your network...");
            ShowSessionStatus();

            for (var i = 0; i < lanButtons.Length; i++)
            {
                if (i < lanGames.Count)
                {
                    var game = lanGames[i];
                    SetButtonLabel(lanButtons[i], !game.SameVersion ? $"{game.HostName} (other version)"
                        : !game.Joinable ? $"{game.HostName} (in a run or full)"
                        : $"Join {game.HostName} ({game.Players}/{game.MaxPlayers})");
                    SetButtonInteractable(lanButtons[i], game.SameVersion && game.Joinable);
                }
            }

            SetButtonLabel(nameButton, $"Name: {ModConfig.PlayerName.Value}");
            SetButtonLabel(serverButton, $"Server: {(ServerSetting().Length == 0 ? "none" : ServerSetting())}");

            ShowOnly(
                hostButton, joinButton,
                lanGames.Count > 0 ? lanButtons[0] : null, lanGames.Count > 1 ? lanButtons[1] : null, lanGames.Count > 2 ? lanButtons[2] : null,
                nameButton, serverButton, backToMenuButton);
        }

        private void RefreshLobby()
        {
            var isHost = lobbyViewService.IsLocalPlayerHost;
            var code = lobbyViewService.LobbyCode;
            var members = lobbyViewService.GetMembers();

            SetTexts(isHost ? "Your Lobby" : "Lobby", !isHost ? $"{members.Count} players"
                : code.Length > 0 ? $"Code: {code}"
                : $"Address: {lobbyViewService.Invite}");

            // Why there is no room code, when a server is configured but not answering.
            if (isHost && code.Length == 0 && ServerSetting().Length > 0)
            {
                SetStatusText(transport.Session.ServerStatus);
            }

            SetButtonInteractable(startButton, lobbyViewService.AreAllMembersReady && members.Count > 1);
            SetButtonLabel(readyButton, lobbyViewService.IsLocalPlayerReady ? "Not Ready" : "Ready");
            ShowOnly(readyButton, isHost ? startButton : null, isHost ? copyInviteButton : null, isHost ? optionsButton : null, leaveLobbyButton);

            foreach (var row in memberRows)
            {
                if (row != null)
                {
                    Destroy(row);
                }
            }

            memberRows.Clear();
            foreach (var member in members)
            {
                memberRows.Add(CreateMemberRow(member));
            }
        }

        /// <summary>Settings of the lobby as label-carrying toggle buttons. Host only: nobody else's count.</summary>
        private void RefreshOptions()
        {
            SetTexts("Lobby Options", "");
            static string Label(string name, bool on) => $"{name}: {(on ? "ON" : "OFF")}";
            SetButtonLabel(sharedExpToggleButton, Label("Shared XP", ModConfig.EnabledSharedExperience.Value));
            SetButtonLabel(saveToggleButton, Label("Saves", ModConfig.AllowSavesDuringNetplay.Value));
            SetButtonLabel(projectileCapToggleButton, Label("No Proj. Cap", ModConfig.NoProjectileCap.Value));
            SetButtonLabel(enemyCapToggleButton, Label("No Enemy Cap", ModConfig.NoEnemyCap.Value));
            SetButtonLabel(chestSkipToggleButton, Label("Skip Chest Anim", ModConfig.SkipChestAnimation.Value));
            SetButtonLabel(duoShrineToggleButton, Label("Duo Shrines", ModConfig.ShrineDuoBoost.Value));
            SetButtonLabel(endlessToggleButton, Label("Endless", ModConfig.EndlessRun.Value));
            ShowOnly(sharedExpToggleButton, saveToggleButton, projectileCapToggleButton, enemyCapToggleButton,
                chestSkipToggleButton, duoShrineToggleButton, endlessToggleButton, optionsBackButton);
        }

        private void SetTexts(string title, string subtitle)
        {
            if (titleText != null && titleText.text != title)
            {
                titleText.text = title;
            }

            if (codeText != null && codeText.text != subtitle)
            {
                codeText.text = subtitle;
            }
        }

        private void ShowOnly(params CustomButton[] visible)
        {
            foreach (var button in buttons)
            {
                SetButtonVisible(button, Array.IndexOf(visible, button) >= 0);
            }
        }

        // ---------------------------------------------------------------- text entry

        private const int MaxEntryLength = 64;

        private void OpenEntry(Entry kind, string text)
        {
            entry = kind;
            entryText = text;
            SetView(View.Entry);
        }

        private void RefreshEntry()
        {
            SetTexts(
                entry switch { Entry.Join => "Room code or IP", Entry.Name => "Your name", _ => "Server address" },
                entryText + (Time.unscaledTime % 1f < 0.5f ? "_" : " "));
            SetButtonLabel(confirmButton, entry == Entry.Join ? "Join" : "Save");

            if (!MyInputManager.IsUsingController())
            {
                ShowOnly(confirmButton, pasteButton, cancelEntryButton);
                return;
            }

            SetButtonLabel(addLetterButton, $"Add {LetterAt(0)}");
            SetButtonLabel(nextLetterButton, $"Next: {LetterAt(1)}");
            SetButtonLabel(previousLetterButton, $"Previous: {LetterAt(-1)}");
            ShowOnly(addLetterButton, nextLetterButton, previousLetterButton, deleteLetterButton, confirmButton, pasteButton, cancelEntryButton);
        }

        /// <summary>For players without a keyboard: pick one character at a time.</summary>
        private const string Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.:-";

        private int letter;

        private char LetterAt(int step) => Letters[(letter + step + Letters.Length) % Letters.Length];

        private void StepLetter(int step)
        {
            letter = (letter + step + Letters.Length) % Letters.Length;
            RefreshEntry();
        }

        private void AddLetter()
        {
            if (entryText.Length < MaxEntryLength)
            {
                entryText += LetterAt(0);
                RefreshEntry();
            }
        }

        private void DeleteLetter()
        {
            entryText = entryText.Length > 0 ? entryText[..^1] : "";
            RefreshEntry();
        }

        /// <summary>Per frame, or fast typing loses characters.</summary>
        private void ReadTyping()
        {
            if ((Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) && Input.GetKeyDown(KeyCode.V))
            {
                PasteEntry();
                return;
            }

            var typed = Input.inputString;
            if (string.IsNullOrEmpty(typed))
            {
                return;
            }

            foreach (var c in typed)
            {
                if (c == '\b')
                {
                    DeleteLetter();
                }
                else if (!char.IsControl(c) && entryText.Length < MaxEntryLength)
                {
                    // Codes are upper case; addresses do not care.
                    entryText += entry == Entry.Join ? char.ToUpperInvariant(c) : c;
                }
            }

            RefreshEntry();
        }

        private void PasteEntry()
        {
            var text = ReadClipboard()?.Trim() ?? "";
            if (text.Length == 0)
            {
                SetStatusText("The clipboard is empty");
                return;
            }

            entryText = text.Length > MaxEntryLength ? text[..MaxEntryLength] : text;
            RefreshEntry();
        }

        private void ConfirmEntry()
        {
            var text = entryText.Trim();
            switch (entry)
            {
                case Entry.Join:
                    view = View.Home;
                    sessionService.Join(text);
                    Refresh();
                    return;

                case Entry.Name:
                    ModConfig.PlayerName.Value = Common.Net.SessionTransport.CleanName(text);
                    break;

                case Entry.Server when text.Length == 0:
                    ModConfig.ServerAddress.Value = "";
                    break;

                case Entry.Server:
                    if (!Common.Net.SessionTransport.TryParseAddress(text, out var host, out var port, Common.Net.RelayServer.DefaultPort))
                    {
                        SetStatusText("That is not an address. Example: play.example.org:27100");
                        return;
                    }

                    ModConfig.ServerAddress.Value = host;
                    ModConfig.ServerPort.Value = port;
                    break;
            }

            ModConfig.Save();
            SetView(View.Home);
        }

        private static string ServerSetting() =>
            ModConfig.ServerAddress.Value.Length == 0 ? "" : $"{ModConfig.ServerAddress.Value}:{ModConfig.ServerPort.Value}";

        private void JoinLan(int slot)
        {
            if (slot < lanGames.Count)
            {
                sessionService.Join($"{lanGames[slot].Address}:{lanGames[slot].Port}");
                Refresh();
            }
        }

        /// <summary>Moved, not re-aligned: that needs <c>TextAnchor</c> from an unreferenced Unity module.</summary>
        private void SetOptionsColumnLayout(bool options)
        {
            if (columnInOptionsLayout == options || buttonContainer == null || memberListRoot == null)
            {
                return;
            }

            // Marked first so a failure below does not repeat on every refresh.
            columnInOptionsLayout = options;
            try
            {
                ApplyOptionsColumnLayout(options);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[lobby] Could not move the options button column: {ex.Message}");
            }
        }

        private void ApplyOptionsColumnLayout(bool options)
        {
            // The rule would cut through the moved column. Optional in the prefab.
            buttonContainer.parent?.Find("FooterRule")?.gameObject.SetActive(!options);


            // GetComponent, not a cast: see WarnIfButtonColumnOverflows.
            var column = buttonContainer.GetComponent<RectTransform>();
            var members = memberListRoot.GetComponent<RectTransform>();
            if (column == null || members == null)
            {
                return;
            }

            if (!columnLayoutSaved)
            {
                columnOffsetMin = column.offsetMin;
                columnOffsetMax = column.offsetMax;
                columnLayoutSaved = true;
            }

            if (options)
            {
                // Sibling-local space. Not GetWorldCorners: MissingMethodException at runtime.
                var memberTop = members.localPosition.y + members.rect.yMax;
                var columnTop = column.localPosition.y + column.rect.yMax;

                // Only the top moves, so the column grows: 8 buttons need 486 units of the prefab's 430.
                var shift = new Vector2(0f, Mathf.Max(0f, memberTop - columnTop));
                column.offsetMin = columnOffsetMin;
                column.offsetMax = columnOffsetMax + shift;
            }
            else
            {
                column.offsetMin = columnOffsetMin;
                column.offsetMax = columnOffsetMax;
            }
        }

        /// <summary>Re-arms the column measurement: the two views hold different buttons.</summary>
        private void SetShowingOptions(bool show)
        {
            showingOptions = show;
            Refresh();
        }

#if DEBUG
        /// <summary>Test only (TestShowLobbyOptions): the auto-host's way into and out of the options view.</summary>
        internal void TestSetShowingOptions(bool show) => SetShowingOptions(show);
#endif

        /// <summary>Saved on every press, or quitting before a run would revert it.</summary>
        private CustomButton CreateToggle(string name, BepInEx.Configuration.ConfigEntry<bool> setting) =>
            CreateButton(name, "", () =>
            {
                setting.Value = !setting.Value;
                ModConfig.Save();
                Refresh();
            });

        /// <summary>Nothing clips a layout group, so overflow otherwise only shows in screenshots.</summary>
        private void WarnIfButtonColumnOverflows()
        {
            if (warnedAboutButtonOverflow || buttonContainer == null)
            {
                return;
            }

            // IL2CPP: GetComponent, not `as RectTransform`; `as` on the Transform wrapper always returns null.
            var container = buttonContainer.GetComponent<RectTransform>();
            var layout = buttonContainer.GetComponent<VerticalLayoutGroup>();
            if (container == null || layout == null)
            {
                Plugin.Log.LogWarning(
                    "[lobby] Cannot measure the button column: "
                    + $"RectTransform {(container == null ? "missing" : "found")}, "
                    + $"VerticalLayoutGroup {(layout == null ? "missing" : "found")}.");
                return;
            }

            var needed = 0f;
            var visible = 0;
            for (var i = 0; i < buttonContainer.childCount; i++)
            {
                var child = buttonContainer.GetChild(i);
                if (!child.gameObject.activeSelf)
                {
                    continue;
                }

                // GetComponent again: `is RectTransform` has the same wrapper defect.
                var childRect = child.GetComponent<RectTransform>();
                if (childRect == null)
                {
                    continue;
                }

                needed += childRect.rect.height;
                visible++;
            }

            if (visible == 0)
            {
                Plugin.Log.LogWarning("[lobby] Cannot measure the button column: no visible buttons found.");
                return;
            }

            needed += layout.spacing * (visible - 1) + layout.padding.top + layout.padding.bottom;

            warnedAboutButtonOverflow = true;

            if (needed <= container.rect.height)
            {
                // Logged when it fits too, so resizing the prefab is arithmetic, not guessing.
                Plugin.Log.LogInfo(
                    $"[lobby] Button column: {visible} buttons need {needed:F0} of the "
                    + $"{container.rect.height:F0} units reserved "
                    + $"({container.rect.height - needed:F0} spare).");
                return;
            }

            Plugin.Log.LogWarning(
                $"[lobby] The button column needs {needed:F0} units for {visible} buttons but the "
                + $"prefab reserves {container.rect.height:F0}. The last one is drawing past the "
                + "bottom of the card. Raise ButtonColumnHeight in unity-ui's ScaffoldLobbyPanel "
                + "and rebuild the bundle.");
        }

        /// <summary>Clones the prefab's MemberRow; the layout group positions it.</summary>
        private GameObject CreateMemberRow(LobbyMemberView member)
        {
            var row = Instantiate(memberRowTemplate, memberListRoot, false);
            row.name = $"Member_{member.ConnectionId}";
            row.SetActive(true);

            // Text, not glyphs: the game font has no crown character.
            var role = member.IsHost ? " (host)" : "";
            var you = member.IsLocal ? " (you)" : "";

            // The prefab's avatar slot has nothing to show without Steam.
            row.transform.Find("Avatar")?.gameObject.SetActive(false);

            var nameLabel = row.transform.Find("Name")?.GetComponent<TextMeshProUGUI>();
            if (nameLabel != null)
            {
                nameLabel.text = $"{member.Name}{role}{you}";
                nameLabel.color = member.IsLocal ? new Color(1f, 0.95f, 0.6f) : Color.white;
            }

            var readyLabel = row.transform.Find("Ready")?.GetComponent<TextMeshProUGUI>();
            if (readyLabel != null)
            {
                var suspended = transport.Session.IsSuspended(member.ConnectionId);
                readyLabel.text = suspended ? "RECONNECTING" : member.IsReady ? "READY" : "";
                readyLabel.color = suspended ? new Color(1f, 0.75f, 0.35f) : new Color(0.55f, 0.95f, 0.55f);
            }

            return row;
        }

        public void Update()
        {
            if (root == null)
            {
                return;
            }

            if (view == View.Entry)
            {
                ReadTyping();
            }

            if (statusClearAt > 0f && Time.unscaledTime >= statusClearAt)
            {
                statusClearAt = 0f;
                SetStatusText("");
            }

            refreshAccumulator += Time.unscaledDeltaTime;
            if (refreshAccumulator < RefreshIntervalSeconds)
            {
                return;
            }
            refreshAccumulator = 0f;

            Refresh();
        }

        private void ShowSessionStatus()
        {
            var message = sessionService?.StatusMessage ?? "";
            if (message == shownSessionMessage)
            {
                return;
            }

            shownSessionMessage = message;

            if (!string.IsNullOrEmpty(message))
            {
                SetStatusText(message);
            }
        }

        private void SetStatusText(string text)
        {
            if (statusTextField == null)
            {
                return;
            }

            statusTextField.text = text;
            statusClearAt = string.IsNullOrEmpty(text) ? 0f : Time.unscaledTime + StatusHoldSeconds;
        }

        private void OnCopyInviteClicked()
        {
            try
            {
                GUIUtility.systemCopyBuffer = lobbyViewService.Invite;
                SetStatusText("Invite copied. Send it to your friends.");
            }
            catch (Exception ex)
            {
                // Another process can hold the clipboard.
                Plugin.Log.LogWarning($"[lobby] Could not copy the invite: {ex.GetType().Name}: {ex.Message}");
                SetStatusText("Could not access the clipboard");
            }
        }

        private static string ReadClipboard()
        {
            try
            {
                return GUIUtility.systemCopyBuffer;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[lobby] Could not read the clipboard: {ex.GetType().Name}: {ex.Message}");
                return null;
            }
        }

#if DEBUG
        /// <summary>Test harness only: checks the lobby code survives a clipboard round trip.</summary>
        internal void TestClipboardRoundTrip()
        {
            var before = GUIUtility.systemCopyBuffer;
            OnCopyInviteClicked();
            var read = GUIUtility.systemCopyBuffer;
            var code = lobbyViewService?.Invite;
            GUIUtility.systemCopyBuffer = before ?? string.Empty;

            if (!string.IsNullOrEmpty(code) && read == code)
            {
                Plugin.Log.LogInfo($"[clipboard] round trip ok: copied and read back the lobby code {code}.");
            }
            else
            {
                Plugin.Log.LogWarning($"[clipboard] round trip FAILED: lobby code '{code}', clipboard read back '{read}'.");
            }
        }
#endif

        private void Leave()
        {
            sessionService.Cancel();
            Close();
        }

        private void OnReadyClicked()
        {
            lobbyViewService?.ToggleLocalReady();

            Refresh();
        }

        private void OnStartClicked()
        {
            // Host-gated inside the service too.
            lobbyViewService?.RequestStart();
        }

        /// <summary>Lobby ended: local Start or the host's advance, one path for both.</summary>
        private void OnLobbyStartRequested()
        {
            var advance = OnContinueRequested;
            Close();
            advance?.Invoke();
        }

        private void Close()
        {
            var closed = OnClosed;

            // Cleared first: a callback that reopens the panel must not re-enter this one.
            OnClosed = null;

            DestroyUi();
            Destroy(gameObject);
            closed?.Invoke();
        }

        public void OnDestroy()
        {
            // ReferenceEquals: destroy is deferred, so a new panel may already be Current.
            if (ReferenceEquals(Current, this))
            {
                Current = null;
            }

            // Here too, for teardown by scene change.
            RestoreMainMenuChrome();

            // Otherwise a second lobby would advance twice.
            EventManager.UnsubscribeLobbyStartRequestedEvents(OnLobbyStartRequested);

            memberRows.Clear();

            DestroyUi();
        }

        /// <summary>Window.OnDisable then returns focus and cursor to the game.</summary>
        private void DestroyUi()
        {
            if (canvasObject != null)
            {
                Destroy(canvasObject);
            }

            canvasObject = null;
            root = null;
        }

        #region Button helpers

        /// <summary>No position or size: the layout group owns both.</summary>
        private CustomButton CreateButton(string name, string label, Action onClick)
        {
            if (mainMenu == null || mainMenu.btnPlay == null)
            {
                Plugin.Log.LogWarning($"[lobby] MainMenu.btnPlay unavailable; '{label}' not created.");
                return null;
            }

            var buttonObj = Instantiate(mainMenu.btnPlay.gameObject);
            buttonObj.name = name;
            buttonObj.transform.SetParent(buttonContainer, false);

            var unityButton = buttonObj.GetComponentInChildren<UnityEngine.UI.Button>();
            if (unityButton != null)
            {
                StripPlayButtonHandlers(unityButton);
            }

            // The localiser would overwrite our label text.
            var localize = buttonObj.GetComponentInChildren<LocalizeStringEvent>();
            if (localize != null)
            {
                Destroy(localize);
            }

            var button = ReplaceWithCustomButton(buttonObj);
            if (button == null)
            {
                Plugin.Log.LogWarning($"[lobby] Cloned button '{label}' had no MyButtonNormal to replace.");
                return null;
            }

            button.SetOnClickAction(() =>
            {
                PlaySelectSfx();
                onClick();
            });
            SetButtonLabel(button, label);
            buttons.Add(button);
            return button;
        }

        /// <summary><c>RemoveAllListeners</c> misses persistent listeners, and PLAY's starts the game.</summary>
        private static void StripPlayButtonHandlers(UnityEngine.UI.Button button)
        {
            button.onClick.RemoveAllListeners();

            for (var i = button.onClick.GetPersistentEventCount() - 1; i >= 0; i--)
            {
                button.onClick.SetPersistentListenerState(i, UnityEngine.Events.UnityEventCallState.Off);
            }
        }

        /// <summary>Swaps in <c>CustomButton</c>: a managed <c>UnityAction</c> listener has no IL2CPP bridge.</summary>
        private static CustomButton ReplaceWithCustomButton(GameObject buttonObj)
        {
            var style = ButtonStyle.CaptureAndRemove(buttonObj);
            if (!style.Captured)
            {
                return null;
            }

            var button = buttonObj.AddComponent<CustomButton>();
            style.ApplyTo(button);

            return button;
        }

        private static void SetButtonLabel(MyButtonNormal button, string label)
        {
            if (button == null)
            {
                return;
            }

            var wrapper = button.gameObject.GetComponent<ButtonTextWrapper>();
            if (wrapper != null && wrapper.t_text != null && wrapper.t_text.text != label)
            {
                wrapper.t_text.text = label;
                ResizeButtonToLabel(wrapper, label);
            }
        }

        /// <summary>Decompiled: <c>ButtonTextWrapper.Refresh</c> sizes from the label's sizeDelta, which TMP never widens.</summary>
        private static void ResizeButtonToLabel(ButtonTextWrapper wrapper, string label)
        {
            var textRect = wrapper.t_text.rectTransform;
            if (textRect == null)
            {
                return;
            }

            // Before measuring: GetPreferredValues uses the current font size.
            wrapper.t_text.fontSize = ButtonLabelFontSize;
            wrapper.paddingY = ButtonLabelPaddingY;

            var preferred = wrapper.t_text.GetPreferredValues(label);
            if (preferred.x > 0f)
            {
                textRect.sizeDelta = new Vector2(preferred.x, ButtonLabelHeight);
            }

            wrapper.t_text.ForceMeshUpdate(false, false);
            LayoutRebuilder.ForceRebuildLayoutImmediate(textRect);
            wrapper.Refresh();
        }

        private static void SetButtonInteractable(MyButtonNormal button, bool interactable)
        {
            if (button == null)
            {
                return;
            }

            button.SetInteractable(interactable);
        }

        private static void SetButtonVisible(MyButtonNormal button, bool visible)
        {
            if (button != null && button.gameObject.activeSelf != visible)
            {
                button.gameObject.SetActive(visible);
            }
        }

        private static void PlaySelectSfx()
        {
            var audio = AudioManager.Instance;
            if (audio != null && audio.uiSelect != null && audio.uiSelect.sounds.Count > 0)
            {
                audio.PlaySfx(audio.uiSelect.sounds[0]);
            }
        }

        #endregion
    }
}
