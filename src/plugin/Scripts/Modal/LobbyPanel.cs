using Assets.Scripts.Managers;
using TeamBonk.Common.Net;
using TeamBonk.Configuration;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Button;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using Il2CppInterop.Runtime.Attributes;
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Scripts.Modal
{
    /// <summary>
    /// Everything between MULTIPLAYER and the start of a run. The lobby is where players meet: from it each opens the game's own
    /// character selection and comes back, and the host opens the game's own map selection, whose CONFIRM starts the run.
    /// </summary>
    internal partial class LobbyPanel : MonoBehaviour
    {
        private enum View { Home, Entry, Working, Lobby, Invite, Options, Runs, Problem }

        /// <summary>What the text entry is for.</summary>
        private enum Entry { Join, Name, Server }

        /// <summary>Which of the game's own screens is open in place of the lobby.</summary>
        private enum Away { No, Preparing, Character, Map, Menu }

        /// <summary>Unity null on purpose: a destroyed panel reads as null.</summary>
        internal static LobbyPanel Current { get; private set; }

        private const float RefreshIntervalSeconds = 0.25f;
        private const float StatusHoldSeconds = 5f;
        private const double BuildMilliseconds = 4;

        // Resolved in Awake, not statically: IL2CPP registration runs the static ctor before DI exists.
        private ILobbyViewService lobby;
        private INetplaySessionService session;
        private NetTransportService transport;
        private ISynchronizationService synchronization;
        private IPlayerStatsSyncService stats;

        private MainMenu mainMenu;
        private MenuKit kit;
        private GameObject root;
        private Window window;

        /// <summary>Groups, not SetActive: disabling a Window makes the game hide the cursor.</summary>
        private readonly List<CanvasGroup> hiddenMenuGroups = [];

        private readonly Dictionary<View, GameObject> screens = [];
        private readonly List<CustomButton> buttons = [];

        private View view = View.Home;

        /// <summary>The lobby itself, or the window that is open over it.</summary>
        private View inLobbyView = View.Lobby;
        private Away away = Away.No;
        private bool returning;
        private int preparedFrames;
        private bool prepared;
        private bool wasInLobby;
        private int seenRoster, toldRules;
        private float nextRefresh;

        private string notice = "";
        private float noticeUntil;

        internal static LobbyPanel Open(MainMenu menu)
        {
            if (Current == null)
            {
                var panel = new GameObject("LobbyPanel").AddComponent<LobbyPanel>();
                panel.mainMenu = menu;
            }

            return Current;
        }

        /// <summary>The run is over and the lobby is about to open again.</summary>
        internal static bool Reopening { get; private set; }

        internal static void Reopen()
        {
            Reopening = true;
            CoroutineRunner.Instance.Run(OpenWhenMenuIsReady());
        }

        internal static void Tell(string text)
        {
            Current?.Notice(text);
            Current?.Refresh();
        }

        /// <summary>A friend's invite was accepted in Steam.</summary>
        internal static void JoinFriend(ulong friend)
        {
            if (Current != null && Current.lobby.IsInLobby && Current.lobby.GetMembers().Count > 1)
            {
                Current.Notice($"Leave this lobby first to join {SteamFriends.Instance.NameOf(friend)}");
                Current.Refresh();
                return;
            }

            CoroutineRunner.Instance.Run(Join());

            System.Collections.IEnumerator Join()
            {
                if (Current == null)
                {
                    for (var frames = 0; frames < 10; frames++)
                    {
                        yield return null;
                    }

                    Open(Plugin.Instance.GetMainMenu());
                    yield return null;
                }

                Current.session.JoinFriend(friend);
            }
        }

        private static System.Collections.IEnumerator OpenWhenMenuIsReady()
        {
            // The menu's own first frames: its buttons, camera and character stage.
            for (var frames = 0; frames < 10; frames++)
            {
                yield return null;
            }

            Reopening = false;
            Open(Plugin.Instance.GetMainMenu());
        }

        public void Awake()
        {
            Current = this;
            lobby = Plugin.Services.GetService<ILobbyViewService>();
            session = Plugin.Services.GetService<INetplaySessionService>();
            transport = Plugin.Services.GetService<NetTransportService>();
            synchronization = Plugin.Services.GetService<ISynchronizationService>();
            stats = Plugin.Services.GetService<IPlayerStatsSyncService>();
        }

        public void Start()
        {
            kit = new MenuKit(mainMenu);

            // Beside the game's own screens, in its canvas: its selection marker is drawn there, and must not end up behind us.
            root = MenuKit.Group(mainMenu.tabCharacters.transform.parent, "TeamBonkLobby");

            stage = new LobbyStage(mainMenu);
            away = Away.Preparing;
            Hidden(root, true); // the main menu stays in view until everything is there
            opening = Opening().GetEnumerator();
        }

        private IEnumerator<string> opening;
        private float longestFrame;
        private double builtIn;

        /// <summary>
        /// All screens at once were one long frame, which showed as a freeze after the click on Multiplayer. Now each frame does as many
        /// steps as fit into a few milliseconds.
        /// </summary>
        [HideFromIl2Cpp]
        private void Build()
        {
            // Off again before the frame ends, as it always was after building: laid out while they are new, the buttons shrink to their labels.
            var frame = System.Diagnostics.Stopwatch.StartNew();
            root.SetActive(true);
            do
            {
                var before = frame.Elapsed.TotalMilliseconds;
                try
                {
                    if (!opening.MoveNext())
                    {
                        opening = null;
                        return;
                    }
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogError($"[lobby] Could not open: {ex}");
                    opening = null;
                    Close();
                    return;
                }

                var took = frame.Elapsed.TotalMilliseconds - before;
                if (took > 12)
                {
                    Plugin.Log.LogInfo($"[lobby] Opening: {opening.Current} took {took:F0} ms.");
                }
            }
            while (frame.Elapsed.TotalMilliseconds < BuildMilliseconds);

            root.SetActive(false);
            builtIn += frame.Elapsed.TotalMilliseconds;
        }

        [HideFromIl2Cpp]
        private IEnumerable<string> Opening()
        {
            foreach (var step in BuildHome())
            {
                yield return step;
            }

            BuildEntry();
            yield return "text entry";
            BuildWorking();
            yield return "joining";
            BuildProblem();
            yield return "problems";
            foreach (var step in BuildLobby())
            {
                yield return step;
            }

            BuildInvite();
            yield return "invite";
            foreach (var step in BuildOptions())
            {
                yield return step;
            }

            BuildRuns();
            yield return "past runs";
            VotePanel.Prepare(kit, root.transform);
            yield return "votes";
            if (!lobby.IsInLobby) // back from a run, the session stays as it was made: also the ban on direct routes
            {
                SteamFriends.Instance.Prepare();
                transport.Session.AccountsOnly = ModConfig.SteamOnly.Value;
            }

            yield return "Steam";

            transport.Session.SearchLan();
            yield return "network";

            HideMainMenu();

            // After the buttons exist: Window lists them at once.
            window = root.AddComponent<Window>();

            // Once, unseen: the character screen is what loads the player's last character, its skin and the model on stage.
            Hidden(mainMenu.tabCharacters, true);
            mainMenu.GoToCharacterSelection();
            LeaveStage();
            Hidden(root, false);

            // No step after this one: it would switch the panel on again under the main menu, which then keeps the focus, and every button is dead.
        }

        // ---------------------------------------------------------------- main menu behind us

        private static CanvasGroup Hidden(GameObject target, bool hidden)
        {
            var group = target.GetComponent<CanvasGroup>() ?? target.AddComponent<CanvasGroup>();
            group.alpha = hidden ? 0f : 1f;
            group.interactable = !hidden;
            group.blocksRaycasts = !hidden;
            return group;
        }

        /// <summary>Also what is switched off at this moment: it comes back on with the menu, and would then show behind the lobby.</summary>
        private void HideMainMenu()
        {
            foreach (var part in new[] { mainMenu.tabMenu, mainMenu.leaderboards, mainMenu.quickQuests })
            {
                if (part != null)
                {
                    hiddenMenuGroups.Add(Hidden(part, true));
                }
            }
        }

        private void ShowMainMenu()
        {
            foreach (var group in hiddenMenuGroups)
            {
                if (group != null)
                {
                    Hidden(group.gameObject, false);
                }
            }

            hiddenMenuGroups.Clear();
        }

        // ---------------------------------------------------------------- the game's own screens

        /// <summary>True while a game screen stands in for the lobby, so the main menu opening is not "the player left".</summary>
        internal bool IsAway => away != Away.No;

        internal bool IsChoosingMap => away == Away.Map;

        /// <summary>Changing character takes READY back: nobody starts while a player is still looking.</summary>
        internal void ChooseCharacter()
        {
            if (away != Away.No || !lobby.IsInLobby)
            {
                return;
            }

            if (!lobby.IsLocalPlayerHost && lobby.IsLocalPlayerReady)
            {
                lobby.ToggleLocalReady();
            }

            away = Away.Character;
            chosenCharacter = CharacterMenu.selectedCharacter;
            mainMenu.GoToCharacterSelection();
            LeaveStage();
            ShowRanksToChooseFrom();
        }

        internal void ChooseMap()
        {
            if (away != Away.No || !lobby.IsLocalPlayerHost || !lobby.AreGuestsReady)
            {
                return;
            }

            away = Away.Map;
            lobby.SetChoosingMap(true);
            mainMenu.GoToMapSelection();
            LeaveStage();
        }

        /// <summary>
        /// Something to do while the others get ready. READY stays: if the host starts meanwhile, the run begins from there.
        /// </summary>
        [HideFromIl2Cpp]
        private void Visit(Action open)
        {
            if (away != Away.No || !lobby.IsInLobby)
            {
                return;
            }

            away = Away.Menu;
            open();
            LeaveStage();
        }

        /// <summary>One of the game's own screens opens in place of the lobby.</summary>
        private void LeaveStage()
        {
            stage.Clear();
            root.SetActive(false);
        }

        private ECharacter chosenCharacter;

        /// <summary>CONFIRM on the character screen.</summary>
        internal void CharacterConfirmed() => chosenCharacter = CharacterMenu.selectedCharacter;

        /// <summary>The main menu opened behind us. Acted on next frame: the game is still in the middle of switching.</summary>
        internal void ReturnRequested() => returning = true;

        private void ComeBack()
        {
            returning = false;
            var from = away;
            away = Away.No;

            root.SetActive(true);
            mainMenu.menuCamera.GoToCharacters();
            ShowAlerts();

            if (from == Away.Preparing)
            {
                Hidden(mainMenu.tabCharacters, false);
                prepared = true;
                Plugin.Log.LogInfo($"[lobby] Opened, longest frame {longestFrame * 1000f:F0} ms, {builtIn:F0} ms of building.");
            }
            else if (from == Away.Character)
            {
                RestoreCharacter();
            }
            else if (from == Away.Map)
            {
                lobby.SetChoosingMap(false);
            }

            if (lobby.IsInLobby)
            {
                TellCharacter();
            }

            SetView(CurrentView());
        }

        /// <summary>Left with the X: whatever was only looked at does not count, and leaves the stage again.</summary>
        private void RestoreCharacter()
        {
            // A locked character or skin is only shown, as a black figure, and never selected: what stands on the stage counts too.
            var shown = FindObjectOfType<CharacterDisplay>();
            var isShown = shown == null || shown.currentCharacter == null || (shown.currentCharacter.eCharacter == chosenCharacter && !shown.usingNonOwnedSkin);
            if (CharacterMenu.selectedCharacter == chosenCharacter && isShown)
            {
                return;
            }

            var menu = mainMenu.tabCharacters.GetComponentInChildren<CharacterMenu>(true);
            foreach (var button in menu.characterButtons)
            {
                if (button.characterData.eCharacter == chosenCharacter)
                {
                    menu.OnSelectCharacter(button);
                    if (shown != null)
                    {
                        shown.OnCharacterSelected(button); // the menu alone does not change the figure
                    }
                }
            }

            CharacterMenu.selectedCharacter = chosenCharacter;
        }

        /// <summary>The run is starting: nothing of the menu may show again.</summary>
        internal static void CloseForRun()
        {
            if (Current != null)
            {
                Current.hiddenMenuGroups.Clear();
                Current.Close();
            }
        }

        private void TellCharacter()
        {
            synchronization.OnSelectedCharacter();
            stats.SendRank();
        }

        /// <summary>The number in the corner of every character this player has. The game has a label for it, but leaves it switched off.</summary>
        private void ShowRanksToChooseFrom()
        {
            foreach (var button in mainMenu.tabCharacters.GetComponentInChildren<CharacterMenu>(true).characterButtons)
            {
                var label = button.transform.Find("T_Rank");
                if (label == null || button.characterData == null)
                {
                    continue;
                }

                label.gameObject.SetActive(button.canUseCharacter);
                var text = label.GetComponent<TextMeshProUGUI>();
                text.text = button.characterData.GetDisplayRank().ToString();
                text.fontSize = 24f;
                text.rectTransform.anchoredPosition = new Vector2(-45f, 46f);
            }
        }

        // ---------------------------------------------------------------- views

        private View CurrentView() =>
            session.IsBusy ? View.Working
            : session.Problem != null ? View.Problem
            : lobby.IsInLobby ? inLobbyView
            : view is View.Entry or View.Runs ? view
            : View.Home;

        public void Update()
        {
            if (root == null)
            {
                return;
            }

            if (!prepared)
            {
                longestFrame = Mathf.Max(longestFrame, Time.unscaledDeltaTime);
                if (Time.unscaledDeltaTime > 0.025f)
                {
                    Plugin.Log.LogInfo($"[lobby] Opening: a frame of {Time.unscaledDeltaTime * 1000f:F0} ms before {opening?.Current ?? "the first screen"}.");
                }
            }

            if (opening != null)
            {
                Build();
                return;
            }

            if (returning)
            {
                ComeBack();
                return;
            }

            if (away == Away.Preparing)
            {
                // One frame, so that the character screen has really been open.
                if (++preparedFrames == 2)
                {
                    mainMenu.GoToMenu();
                }

                return;
            }

            if (away != Away.No)
            {
                // The host left, or the connection is gone: come back and say why.
                if (!lobby.IsInLobby && !session.IsBusy)
                {
                    mainMenu.GoToMenu();
                }

                return;
            }

            if (view == View.Entry)
            {
                ReadTyping();
            }

            if (Input.GetKeyDown(KeyCode.Escape) || (MyInputManager.IsUsingController() && MyInputManager.GetButtonDown(MyInputManager.UICancel)))
            {
                GoBack();
                return;
            }

            if (notice.Length > 0 && Time.unscaledTime >= noticeUntil)
            {
                notice = "";
            }

            if (Time.unscaledTime >= nextRefresh)
            {
                Refresh();
            }

            MoveTeam();
            Animate();
        }

        private void GoBack()
        {
            switch (view)
            {
                case View.Home: Leave(); break;
                case View.Entry or View.Runs: SetView(View.Home); break;
                case View.Options or View.Invite: Open(View.Lobby); break;
                case View.Working or View.Problem: session.Cancel(); break;
                case View.Lobby: LeaveLobby(); break;
            }
        }

        private void Refresh()
        {
            if (root == null || away != Away.No)
            {
                return;
            }

            nextRefresh = Time.unscaledTime + RefreshIntervalSeconds;
            if (session.Problem is { WasAccepted: true })
            {
                session.TryAgain(true);
            }

            var inLobby = lobby.IsInLobby;
            if (inLobby && (!wasInLobby || seenRoster != lobby.RosterVersion))
            {
                seenRoster = lobby.RosterVersion;
                inLobbyView = wasInLobby ? inLobbyView : View.Lobby;
                if (prepared)
                {
                    TellCharacter();
                }

                showsCode &= wasInLobby;
            }

            if (inLobby && lobby.IsLocalPlayerHost && toldRules != transport.Session.PeerIds.Count())
            {
                toldRules = transport.Session.PeerIds.Count(); // somebody new does not know them yet
                TellRules();
            }

            wasInLobby = inLobby;
            if (inLobby && Rematch.Tick(lobby))
            {
                return; // the run starts, and this window is gone
            }

            if (inLobby && RunReturn.HasToWait)
            {
                Notice("You're back in when your team reaches the next stage");
            }

            var next = CurrentView();
            if (next != view)
            {
                SetView(next);
            }
            else
            {
                RefreshView();
            }

            // The main menu behind us takes the selection a moment after it has opened.
            var selected = ButtonManager.selectedButton2;
            if (selected == null || !selected.gameObject.activeInHierarchy || !selected.transform.IsChildOf(root.transform))
            {
                Focus();
            }
        }

        private void SetView(View next)
        {
            var pressed = ButtonManager.selectedButton2;
            Vector3? source = pressed != null && pressed.gameObject.activeInHierarchy && pressed.transform.IsChildOf(root.transform) ? pressed.transform.position : null;
            view = next;
            foreach (var (kind, screen) in screens)
            {
                Active(screen, kind == view);
            }

            BeginOpening(screens[view], source);

            RefreshView();
            Focus();
        }

        /// <summary>Keyboard and controller need a selected button on every screen.</summary>
        private void Focus()
        {
            var focus = view switch
            {
                View.Home => OwnRunFile.Exists ? backToRunButton : hostButton,
                View.Entry => MyInputManager.IsUsingController() ? addButton : confirmButton,
                View.Lobby => lobby.IsLocalPlayerHost && !lobby.AreGuestsReady ? characterButton : lobby.IsLocalPlayerHost ? mapButton : RunReturn.HasToWait ? characterButton : readyButton,
                _ => buttons.FirstOrDefault(b => b.gameObject.activeInHierarchy),
            };
            if (focus != null)
            {
                ButtonManager.ForceHoverButton(focus);
            }
        }

        private void RefreshView()
        {
            switch (view)
            {
                case View.Home: RefreshHome(); break;
                case View.Entry: RefreshEntry(); break;
                case View.Lobby: RefreshLobby(); break;
                case View.Invite: RefreshLobby(); RefreshInvite(); break;
                case View.Options: RefreshLobby(); RefreshOptions(); break;
                case View.Working: RefreshWorking(); break;
                case View.Problem: RefreshProblem(); break;
            }

            if (!lobby.IsInLobby)
            {
                stage.Show([new(LobbyStage.Me, default, "", HomeX)]);
            }

            // The window keeps a list, in which hidden buttons would stay selectable.
            window?.FindAllButtonsInWindow();
        }

        [HideFromIl2Cpp]
        private Transform Screen(View kind)
        {
            var screen = MenuKit.Group(root.transform, kind.ToString());
            foreach (var finished in screens.Values)
            {
                Active(finished, false); // or every further frame of the opening wakes them all again
            }

            screens[kind] = screen;
            return screen.transform;
        }

        /// <summary>For a window over the team, which stays on its stage.</summary>
        [HideFromIl2Cpp]
        private Transform Dimmed(View kind)
        {
            var screen = Screen(kind);
            MenuKit.Fill(screen, new Color(0f, 0f, 0f, 0.55f));
            return screen;
        }

        private void Open(View next)
        {
            inLobbyView = next;
            Refresh();
        }

        internal void SetOptions(bool show) => Open(show ? View.Options : View.Lobby);

        private static void OneLine(TextMeshProUGUI label)
        {
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
        }

        [HideFromIl2Cpp]
        private static void ShrinkToFit(TextMeshProUGUI label, float smallest)
        {
            OneLine(label);
            label.enableAutoSizing = true;
            label.fontSizeMin = smallest;
            label.fontSizeMax = label.fontSize;
        }

        [HideFromIl2Cpp]
        private CustomButton Add(CustomButton button)
        {
            buttons.Add(button);
            return button;
        }

        private void Notice(string text)
        {
            notice = text ?? "";
            noticeUntil = Time.unscaledTime + StatusHoldSeconds;
        }

        private static void Text(TextMeshProUGUI label, string text)
        {
            if (label.text != text)
            {
                label.text = text;
            }
        }

        private static void Active(GameObject target, bool active)
        {
            if (target.activeSelf != active)
            {
                target.SetActive(active);
            }
        }

        private static void Show(CustomButton button, bool visible) => Active(button.gameObject, visible);

        private static void Enable(CustomButton button, bool enabled)
        {
            var state = enabled ? MyButton.EButtonState.Active : MyButton.EButtonState.Inactive;
            if (button.state != state)
            {
                button.SetInteractable(enabled);
            }
        }

        // ---------------------------------------------------------------- closing

        private void Leave()
        {
            session.Cancel();
            Close();
        }

        private void Close()
        {
            DestroyUi();
            Destroy(gameObject);
        }

        public void OnDestroy()
        {
            // ReferenceEquals: destroy is deferred, so a new panel may already be Current.
            if (ReferenceEquals(Current, this))
            {
                Current = null;
            }

            DestroyUi();
        }

        /// <summary>Window.OnDisable then returns focus and cursor to the game.</summary>
        private void DestroyUi()
        {
            if (root == null)
            {
                return;
            }

            stage?.Clear();
            Destroy(root);
            root = null;

            if (hiddenMenuGroups.Count > 0 && mainMenu != null)
            {
                ShowMainMenu();
                mainMenu.menuCamera.GoToMain();
            }
        }

#if DEBUG
        private static readonly List<OpenLobby> TestLobbies = [];

        /// <summary>Test harness only: friends who are not there, to look at the screens with.</summary>
        internal static bool TestScreens;

        internal static void TestShowLobbies()
        {
            TestScreens = true;
            foreach (var (name, players, max, same) in new[] { ("Theo", 2, 6, true), ("A very long player name", 6, 6, true), ("Mia", 1, 6, false) })
            {
                TestLobbies.Add(new(name, name != "Mia", players, max, players < max, same, 0, () => { }));
            }
        }

        internal string TestView => view.ToString();

        /// <summary>Everything that could be on the screen, and how visible it is.</summary>
        internal string TestLook()
        {
            static string Of(GameObject part) => part == null ? "none" : !part.activeInHierarchy ? "off" : $"{(part.GetComponent<CanvasGroup>()?.alpha ?? 1f):0.#}";
            var shown = string.Join(",", screens.Where(s => s.Value != null && s.Value.activeInHierarchy).Select(s => s.Key));
            return $"panel {Of(root)} [{shown}], menu {Of(mainMenu.tabMenu)}, characters {Of(mainMenu.tabCharacters)}, maps {Of(mainMenu.tabMaps)}, window {WindowManager.activeWindow?.name}, away {away}";
        }

        /// <summary>As the mouse does it: through the game's own button, which refuses when a group above it is switched off.</summary>
        internal void TestPress(string name)
        {
            foreach (var button in buttons.Where(b => b != null && b.gameObject.activeInHierarchy))
            {
                var inner = button.GetButton();
                Plugin.Log.LogInfo($"[press] {button.name}: {(inner == null ? "no button" : inner.IsInteractable() ? "can be pressed" : "DEAD")}, itself {inner?.interactable}, {button.state}");
                if (button.name == name && inner != null && inner.IsInteractable())
                {
                    inner.onClick.Invoke();
                }
            }
        }

        internal void TestOpen(int step)
        {
            switch (step)
            {
                case 0: OpenEntry(Entry.Join, "TB-ABCD-EFGH-JKMN-PQRS"); break;
                case 1: SetView(View.Home); break;
                case 2: showsCode = !showsCode; Refresh(); break;
                case 3: SetOptions(true); break;
                case 4: SetOptions(false); break;
                case 6: Open(View.Invite); break;
                case 5: ChooseCharacter(); break;
                case 7: OpenRuns(); break;
            }
        }

        internal void TestRun(int index) => ShowRun(index);

        internal void TestLeave()
        {
            Notice(""); // twice: the first only asks
            GoBack();
            if (lobby.IsInLobby)
            {
                GoBack();
            }
        }

        internal void TestRemove(uint id)
        {
            RemovePlayer(id);
            RemovePlayer(id);
        }

        /// <summary>Test harness only: a guest on this PC has put its reply on the clipboard.</summary>
        internal void TestPasteReply()
        {
            if (ReadClipboard().StartsWith("RE-"))
            {
                PasteReply();
                Plugin.Log.LogInfo($"[bot] Paste Reply: {notice}");
            }
        }

        /// <summary>Test harness only: checks the invite survives a clipboard round trip.</summary>
        internal void TestClipboardRoundTrip()
        {
            var before = GUIUtility.systemCopyBuffer;
            CopyInvite();
            var read = GUIUtility.systemCopyBuffer;
            GUIUtility.systemCopyBuffer = before ?? string.Empty;
            Plugin.Log.LogInfo($"[clipboard] round trip {(read == lobby.Invite ? "ok" : "FAILED")}: '{read}'.");
        }
#endif
    }
}
