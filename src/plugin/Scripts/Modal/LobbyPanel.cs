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
    internal class LobbyPanel : MonoBehaviour
    {
        private enum View { Home, Entry, Working, Lobby, Options, OwnOptions }

        /// <summary>What the text entry is for.</summary>
        private enum Entry { Join, Name, Server }

        /// <summary>Which of the game's own screens is open in place of the lobby.</summary>
        private enum Away { No, Preparing, Character, Map, Menu }

        /// <summary>Unity null on purpose: a destroyed panel reads as null.</summary>
        internal static LobbyPanel Current { get; private set; }

        private const float RefreshIntervalSeconds = 0.25f;
        private const float StatusHoldSeconds = 5f;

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
        private bool showingOptions;
        private Away away = Away.No;
        private bool returning;
        private int preparedFrames;
        private bool prepared;
        private bool wasInLobby;
        private int seenRoster;
        private float nextRefresh;

        private string notice = "";
        private float noticeUntil;
        private string shownSessionMessage = "";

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

            BuildHome();
            BuildEntry();
            BuildWorking();
            BuildLobby();
            BuildOptions();
            VotePanel.Prepare(kit, root.transform);

            HideMainMenu();

            // After the buttons exist: Window lists them at once.
            window = root.AddComponent<Window>();

            // Once, unseen: the character screen is what loads the player's last character, its skin and the model on stage.
            away = Away.Preparing;
            Hidden(mainMenu.tabCharacters, true);
            mainMenu.GoToCharacterSelection();
            root.SetActive(false);
            Plugin.Log.LogInfo("[lobby] Opened.");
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

        private void HideMainMenu()
        {
            foreach (var part in new[] { mainMenu.tabMenu, mainMenu.leaderboards, mainMenu.quickQuests })
            {
                if (part != null && part.activeSelf)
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
            root.SetActive(false);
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
            root.SetActive(false);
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
            if (CharacterMenu.selectedCharacter == chosenCharacter)
            {
                return;
            }

            var menu = mainMenu.tabCharacters.GetComponentInChildren<CharacterMenu>(true);
            foreach (var button in menu.characterButtons)
            {
                if (button.characterData.eCharacter == chosenCharacter)
                {
                    menu.OnSelectCharacter(button);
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

        // ---------------------------------------------------------------- home

        private readonly CustomButton[] lanButtons = new CustomButton[4];
        private IReadOnlyList<LanGame> lanGames = [];
        private CustomButton hostButton, nameButton, serverButton;
        private TextMeshProUGUI nameLabel, serverLabel, lanLabel, homeStatus;

        private void BuildHome()
        {
            var screen = Screen(View.Home);
            var left = kit.Window(screen, "Multiplayer", -575f, 0f, 605f, 720f, Leave, out _);
            hostButton = Add(kit.Button(left, "HostButton", "Host Game", 302f, 30f, () => session.Host(), primary: true, fontSize: 40f));
            kit.Label(left, "Open a lobby and invite your friends.", 20f, 125f, 565f, 34f, 24f, MenuKit.Soft, TextAlignmentOptions.Top);
            Add(kit.Button(left, "JoinButton", "Join Game", 302f, 185f, () => OpenEntry(Entry.Join, ""), fontSize: 40f));
            kit.Label(left, "Enter a friend's code or address.", 20f, 280f, 565f, 34f, 24f, MenuKit.Soft, TextAlignmentOptions.Top);

            MenuKit.Box(left, "Rule", 30f, 345f, 545f, 2f, new Color(1f, 1f, 1f, 0.12f));
            kit.Label(left, "Your name", 35f, 368f, 350f, 30f, 22f, MenuKit.Yellow);
            nameLabel = kit.Label(left, "", 35f, 398f, 340f, 36f, 28f, Color.white);
            nameButton = Add(kit.Button(left, "NameButton", "Change", 480f, 362f, () => OpenEntry(Entry.Name, ModConfig.PlayerName.Value), fontSize: 24f));
            kit.Label(left, "Online server", 35f, 461f, 350f, 30f, 22f, MenuKit.Yellow);
            serverLabel = kit.Label(left, "", 35f, 491f, 340f, 36f, 24f, Color.white);
            serverButton = Add(kit.Button(left, "ServerButton", "Change", 480f, 455f, () => OpenEntry(Entry.Server, ServerSetting()), fontSize: 24f));
            homeStatus = kit.Label(left, "", 25f, 552f, 555f, 80f, 24f, MenuKit.Orange, TextAlignmentOptions.Center);

            var right = kit.Panel(screen, "Nearby", 600f, 0f, 500f, 560f);
            kit.Label(right, "Games on your network", 25f, 22f, 450f, 36f, 28f, MenuKit.Yellow);
            lanLabel = kit.Label(right, "", 25f, 70f, 450f, 80f, 24f, MenuKit.Soft);
            for (var i = 0; i < lanButtons.Length; i++)
            {
                var slot = i;
                lanButtons[i] = Add(kit.Button(right, $"LanGame{i}", "-", 250f, 90f + i * 100f, () => JoinLan(slot)));
            }
        }

        private void RefreshHome()
        {
            transport.Session.SearchLan();
            lanGames = transport.Session.LanGames;

            Text(nameLabel, ModConfig.PlayerName.Value);
            Text(serverLabel, ServerSetting().Length == 0 ? "None" : ServerSetting());
            Text(lanLabel, lanGames.Count > 0 ? "" : "Looking for games...");

            if (session.StatusMessage != shownSessionMessage)
            {
                shownSessionMessage = session.StatusMessage;
                Notice(shownSessionMessage);
            }

            Text(homeStatus, notice.Length > 0 ? notice : session.StatusMessage ?? ""); // why the last session ended stays readable

            for (var i = 0; i < lanButtons.Length; i++)
            {
                var shown = i < lanGames.Count;
                Show(lanButtons[i], shown);
                if (shown)
                {
                    var game = lanGames[i];
                    MenuKit.SetLabel(lanButtons[i], !game.SameVersion ? $"{game.HostName} (other version)"
                        : !game.Joinable ? $"{game.HostName} (full or playing)"
                        : $"{game.HostName}  {game.Players}/{game.MaxPlayers}");
                    Enable(lanButtons[i], game.SameVersion && game.Joinable);
                }
            }
        }

        private void JoinLan(int slot)
        {
            if (slot < lanGames.Count)
            {
                session.Join($"{lanGames[slot].Address}:{lanGames[slot].Port}");
                Refresh();
            }
        }

        private static string ServerSetting() =>
            ModConfig.ServerAddress.Value.Length == 0 ? "" : $"{ModConfig.ServerAddress.Value}:{ModConfig.ServerPort.Value}";

        // ---------------------------------------------------------------- lobby

        private sealed class Row
        {
            public GameObject Root;
            public GameObject Filled;
            public RawImage Portrait, RankFrame, RankIcon;
            public TextMeshProUGUI Name, Character, Rank, Status, Ping, Empty;
            public int ShownRank = -1;
            public CustomButton Remove;
            public uint Id;
        }

        private readonly List<Row> rows = [];
        private TextMeshProUGUI codeCaption, codeLabel, codeHint, rulesLabel, lobbyStatus;
        private CustomButton copyButton, replyButton, characterButton, readyButton, mapButton, optionsButton;
        private uint removeArmed;

        private void BuildLobby()
        {
            var screen = Screen(View.Lobby);
            var left = kit.Window(screen, "Lobby", -575f, 0f, 605f, 820f, LeaveLobby, out _);
            for (var i = 0; i < transport.Session.MaxPlayers; i++)
            {
                rows.Add(BuildRow(left, 15f + i * 121f));
            }

            var right = kit.Panel(screen, "Details", 600f, 0f, 500f, 800f);
            codeCaption = kit.Label(right, "", 20f, 20f, 460f, 32f, 24f, MenuKit.Yellow, TextAlignmentOptions.Top);
            codeLabel = kit.Label(right, "", 10f, 52f, 480f, 80f, 68f, Color.white, TextAlignmentOptions.Center);
            codeHint = kit.Label(right, "", 25f, 136f, 450f, 58f, 20f, MenuKit.Soft, TextAlignmentOptions.Top);
            copyButton = Add(kit.Button(right, "CopyInviteButton", "Copy", 250f, 190f, CopyInvite, fontSize: 26f, width: 215f));
            replyButton = Add(kit.Button(right, "PasteReplyButton", "Paste Reply", 362.5f, 190f, PasteReply, fontSize: 26f, width: 215f));

            MenuKit.Box(right, "Rule", 30f, 283f, 440f, 2f, new Color(1f, 1f, 1f, 0.12f));
            kit.Label(right, "This run", 30f, 300f, 250f, 32f, 24f, MenuKit.Yellow);
            rulesLabel = kit.Label(right, "", 30f, 334f, 440f, 100f, 20f, Color.white);

            menuAlerts = UnityEngine.Object.FindObjectOfType<MenuAlerts>(true);

            // One grid, 440 wide: two, three, one. What the team waits for stands right above the button it is about.
            characterButton = Add(kit.Button(right, "CharacterButton", "Character", 137.5f, 445f, ChooseCharacter, fontSize: 28f, width: 215f));
            optionsButton = Add(kit.Button(right, "NetplayOptionsButton", "Options", 362.5f, 445f, () => SetOptions(true), fontSize: 28f, width: 215f));
            var unlocks = Add(kit.Button(right, "UnlocksButton", "Unlocks", 100f, 525f, () => Visit(mainMenu.GoToUnlocks), fontSize: 20f, width: 140f));
            var quests = Add(kit.Button(right, "QuestsButton", "Quests", 250f, 525f, () => Visit(mainMenu.GoToQuests), fontSize: 20f, width: 140f));
            var shop = Add(kit.Button(right, "ShopButton", "Shop", 400f, 525f, () => Visit(mainMenu.GoToShop), fontSize: 20f, width: 140f));
            if (menuAlerts != null)
            {
                unlocksAlert = AddAlert(unlocks, menuAlerts.alertUnlocks);
                questsAlert = AddAlert(quests, menuAlerts.alertQuests);
                shopAlert = AddAlert(shop, menuAlerts.alertShop);
            }

            lobbyStatus = kit.Label(right, "", 25f, 600f, 450f, 72f, 24f, MenuKit.Green, TextAlignmentOptions.Center);
            readyButton = Add(kit.Button(right, "LobbyReadyButton", "Ready", 250f, 688f, ToggleReady, primary: true, fontSize: 40f, width: 440f));
            mapButton = Add(kit.Button(right, "ChooseMapButton", "Choose Map", 250f, 688f, ChooseMap, primary: true, fontSize: 40f, width: 440f));
        }

        private MenuAlerts menuAlerts;
        private GameObject unlocksAlert, questsAlert, shopAlert;

        /// <summary>A copy of the main menu's "!".</summary>
        [HideFromIl2Cpp]
        private static GameObject AddAlert(CustomButton button, GameObject original)
        {
            // Beside the button, not in it: a button cuts off whatever stands out over its edge.
            var copy = UnityEngine.Object.Instantiate(original, button.transform.parent, false);
            copy.name = "Alert";
            copy.SetActive(false);
            copy.GetComponent<RawImage>().raycastTarget = false; // it lies over the button
            var place = copy.GetComponent<RectTransform>();
            place.anchorMin = place.anchorMax = new Vector2(0f, 1f);
            place.pivot = new Vector2(0.5f, 0.5f);
            place.anchoredPosition = button.GetComponent<RectTransform>().anchoredPosition + new Vector2((button.Width / 2f) - 6f, -4f);
            place.sizeDelta = new Vector2(48f, 48f);
            place.localRotation = Quaternion.identity; // it was copied in the middle of its wobble
            var wobble = copy.GetComponent<AlertIcon>();
            if (wobble != null)
            {
                wobble.defaultZRot = original.GetComponent<AlertIcon>().defaultZRot;
            }

            return copy;
        }

        private void ShowAlerts()
        {
            if (unlocksAlert != null)
            {
                unlocksAlert.SetActive(MenuNews.Unlocks(menuAlerts.alertUnlocks, mainMenu.tabUnlocks));
                questsAlert.SetActive(MenuNews.Quests(menuAlerts.alertQuests));
                shopAlert.SetActive(MenuNews.Shop(menuAlerts.alertShop));
            }
        }

        [HideFromIl2Cpp]
        private Row BuildRow(Transform parent, float y)
        {
            var row = new Row();
            var box = MenuKit.Box(parent, "Player", 15f, y, 575f, 111f, new Color(0f, 0f, 0f, 0.5f));
            row.Root = box.gameObject;
            row.Empty = kit.Label(box, "", 20f, 0f, 535f, 111f, 24f, new Color(1f, 1f, 1f, 0.35f), TextAlignmentOptions.Center);
            row.Filled = MenuKit.Group(box, "Filled");
            var filled = row.Filled.transform;
            row.Portrait = kit.Portrait(filled, 8f, 8f, 95f);
            row.Name = kit.Label(filled, "", 120f, 16f, 270f, 40f, 30f, Color.white);
            row.Name.enableWordWrapping = false;
            row.Name.overflowMode = TextOverflowModes.Ellipsis;
            row.Character = kit.Label(filled, "", 120f, 60f, 270f, 34f, 24f, MenuKit.Soft);
            row.RankFrame = MenuKit.Box(filled, "RankFrame", 0f, 57f, 28f, 32f, Color.white).GetComponent<RawImage>();
            row.RankIcon = MenuKit.Box(row.RankFrame.transform, "RankIcon", 4f, 6f, 20f, 20f, Color.white).GetComponent<RawImage>();
            row.Rank = kit.Label(filled, "", 0f, 60f, 110f, 34f, 24f, Color.white);
            row.Status = kit.Label(filled, "", 350f, 18f, 210f, 34f, 24f, Color.white, TextAlignmentOptions.TopRight);
            row.Ping = kit.Label(filled, "", 390f, 62f, 130f, 30f, 20f, MenuKit.Soft, TextAlignmentOptions.TopRight);
            row.Remove = Add(kit.Cross(filled, 530f, 62f, () => RemovePlayer(row.Id)));
            return row;
        }

        private void RefreshLobby()
        {
            var isHost = lobby.IsLocalPlayerHost;
            var members = lobby.GetMembers();
            var host = members.FirstOrDefault(m => m.IsHost);

            for (var i = 0; i < rows.Count; i++)
            {
                // One free place is shown, not five.
                var row = rows[i];
                Active(row.Root, i <= members.Count);
                Active(row.Filled, i < members.Count);
                Text(row.Empty, i == members.Count ? "Waiting for another player..." : "");
                if (i < members.Count)
                {
                    RefreshRow(row, members[i], isHost);
                }
            }

            var code = lobby.LobbyCode;
            var invite = isHost && code.Length == 0 && transport.Session.PublicCode.Length > 0;
            Text(codeCaption, !isHost ? "Hosted by" : code.Length > 0 ? "Room code" : invite ? "Invite code" : "Your address");
            Text(codeLabel, !isHost ? host.Name ?? "" : code.Length > 0 ? code : lobby.Invite);
            codeLabel.fontSize = isHost && code.Length > 0 ? 68f : 34f;
            Text(codeHint, !isHost ? transport.Session.State == SessionState.Reconnecting ? "Connection lost. Reconnecting..."
                    : transport.Session.LinkKind(host.ConnectionId) == "relay" ? "Connected through the online server" : "Connected directly"
                : code.Length > 0 ? ""
                : ServerSetting().Length > 0 ? transport.Session.ServerStatus
                : invite && transport.Session.IsHardToReach ? "Your internet connection may block this. If it fails, let a friend host."
                : invite ? "Copy this code and send it to your friends. They paste it under Multiplayer > Join Game."
                : "Friends on your network see this lobby by themselves.");
            Show(copyButton, isHost);

            // Only in the rare case that a friend had to send their reply code by hand.
            var hasReply = invite && ReadClipboard().StartsWith("RE-", StringComparison.OrdinalIgnoreCase);
            Show(replyButton, hasReply);
            copyButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(hasReply ? 137.5f : 250f, -190f);

            var shared = isHost ? ModConfig.EnabledSharedExperience.Value : Plugin.Instance.Mode.EnabledSharedExperience ?? true;
            var sameStart = isHost ? ModConfig.SameStart.Value : Plugin.Services.GetRequiredService<ILobbySettingsService>().SameStart;
            Text(rulesLabel, $"{(shared ? "Shared XP and gold: you level up together" : "Each player levels up alone")}\nEveryone picks their own weapons and items\nWhat one player unlocked, everyone can find{(shared && sameStart ? "\nStage 1: same level-up choices for everyone" : "")}");

            Show(mapButton, isHost);
            Enable(mapButton, lobby.AreGuestsReady);
            Show(readyButton, !isHost);
            MenuKit.SetLabel(readyButton, lobby.IsLocalPlayerReady ? "Not Ready" : "Ready");

            var waitingFor = members.Where(m => !m.IsHost && !m.IsReady).Select(m => m.Name).ToList();
            var (text, color) = notice.Length > 0 ? (notice, MenuKit.Orange)
                : isHost && members.Count < 2 ? ("Invite a friend to begin.", Color.white)
                : isHost && waitingFor.Count > 0 ? ($"Waiting for {string.Join(", ", waitingFor)} to press Ready", Color.white)
                : isHost ? ("Everyone is ready!", MenuKit.Green)
                : host.IsReady ? ($"{host.Name} is choosing the map", MenuKit.Green)
                : !lobby.IsLocalPlayerReady ? ("Pick your character, then press Ready.", Color.white)
                : waitingFor.Count > 0 ? ($"Waiting for {string.Join(", ", waitingFor)} to press Ready", Color.white)
                : ($"Waiting for {host.Name} to choose the map", Color.white);
            Text(lobbyStatus, text);
            lobbyStatus.color = color;
        }

        [HideFromIl2Cpp]
        private void RefreshRow(Row row, LobbyMemberView member, bool isHost)
        {
            row.Id = member.ConnectionId;
            Text(row.Name, member.IsLocal ? $"{member.Name} (you)" : member.Name);
            row.Name.color = Helpers.PlayerColours.Of(member.ConnectionId);

            var data = DataManager.Instance.GetCharacterData((ECharacter)member.Character);
            if (data != null)
            {
                row.Portrait.texture = Helpers.Skins.Icon((ECharacter)member.Character);
                Text(row.Character, data.GetName());
            }

            ShowRank(row, member.IsLocal ? PlayerStatsSyncService.OwnRank() : (int)(stats.GetRemoteStat(member.ConnectionId, PlayerStatsSyncService.RankKey) ?? 0f));

            var suspended = transport.IsSuspended(member.ConnectionId);
            var (status, color) = suspended ? ("RECONNECTING", MenuKit.Orange)
                : member.IsHost ? member.IsReady ? ("CHOOSING MAP", MenuKit.Blue) : ("HOST", MenuKit.Yellow)
                : member.IsReady ? ("READY", MenuKit.Green)
                : ("NOT READY", MenuKit.Soft);
            Text(row.Status, status);
            row.Status.color = color;

            var ping = member.IsLocal ? -1 : transport.GetLatency(member.ConnectionId);
            Text(row.Ping, ping < 0 ? "" : $"{ping} ms");
            Show(row.Remove, isHost && !member.IsLocal);
        }

        /// <summary>Right after the character's name, with the game's own badge. 0: not known (an older version of the mod).</summary>
        [HideFromIl2Cpp]
        private static void ShowRank(Row row, int rank)
        {
            Active(row.RankFrame.gameObject, rank > 0);
            Text(row.Rank, rank > 0 ? $"Rank {rank}" : "");
            if (rank <= 0)
            {
                return;
            }

            var x = 120f + row.Character.preferredWidth + 16f;
            row.RankFrame.rectTransform.anchoredPosition = new Vector2(x, -57f);
            row.Rank.rectTransform.anchoredPosition = new Vector2(x + 36f, -60f);
            if (row.ShownRank != rank)
            {
                row.ShownRank = rank;
                Assets.Scripts.Menu.Shop.Rank.Ranks.GetRankTextures(rank, out var frame, out var icon, out var iconColour, out var frameColour);
                row.RankFrame.texture = frame;
                row.RankFrame.color = frameColour;
                row.RankIcon.texture = icon;
                row.RankIcon.color = iconColour;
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

        private void ToggleReady()
        {
            lobby.ToggleLocalReady();
            Refresh();
        }

        /// <summary>Twice, so that a slip does not throw a friend out.</summary>
        private void RemovePlayer(uint id)
        {
            if (removeArmed != id || notice.Length == 0)
            {
                removeArmed = id;
                Notice($"Press X again to remove {transport.Session.NameOf(id)}");
            }
            else
            {
                removeArmed = 0;
                Notice("");
                transport.Session.Kick(id, "The host removed you from this lobby.");
            }

            Refresh();
        }

        /// <summary>Invites without a server: the friend's answer opens our router for them.</summary>
        private void PasteReply()
        {
            Notice(transport.Session.AcceptReply(ReadClipboard())
                ? "Letting your friend in. This can take a few seconds."
                : "Copy your friend's reply code first. It starts with RE-");
            Refresh();
        }

        private void CopyInvite() => Copy(lobby.Invite, "Copied. Send it to your friends!");

        private void Copy(string text, string done)
        {
            try
            {
                GUIUtility.systemCopyBuffer = text;
                Notice(done);
            }
            catch (Exception ex)
            {
                // Another program can hold the clipboard.
                Plugin.Log.LogWarning($"[lobby] Could not copy the invite: {ex.GetType().Name}: {ex.Message}");
                Notice("Could not copy. Please type it out.");
            }

            Refresh();
        }

        /// <summary>Twice while others are there: Escape or the X by accident would end it for them too.</summary>
        private void LeaveLobby()
        {
            var ask = lobby.IsLocalPlayerHost ? "Press again to close the lobby for everyone" : "Press again to leave the lobby";
            if (lobby.IsInLobby && lobby.GetMembers().Count > 1 && notice != ask)
            {
                Notice(ask);
                Refresh();
                return;
            }

            Notice("");
            session.Cancel();
            Refresh();
        }

        // ---------------------------------------------------------------- options

        private readonly List<(CustomButton Button, BepInEx.Configuration.ConfigEntry<bool> Setting)> toggles = [];

        /// <summary>For the host the rules of the run and their own settings; for guests only their own.</summary>
        private void BuildOptions()
        {
            var body = kit.Window(Screen(View.Options), "Lobby Options", 0f, 0f, 760f, 965f, () => SetOptions(false), out _);
            var y = 20f;
            void Toggle(string name, string title, string help, BepInEx.Configuration.ConfigEntry<bool> setting)
            {
                var row = MenuKit.Box(body, name, 20f, y, 720f, 88f, new Color(0f, 0f, 0f, 0.35f));
                kit.Label(row, title, 20f, 8f, 540f, 32f, 26f, Color.white);
                kit.Label(row, help, 20f, 39f, 560f, 46f, 19f, MenuKit.Soft);
                toggles.Add((Add(kit.Button(row, name, "ON", 640f, 8f, () =>
                {
                    setting.Value = !setting.Value;
                    ModConfig.Save(); // on every press, or quitting before a run would revert it
                    Refresh();
                }, fontSize: 24f, width: 110f)), setting));
                y += 95f;
            }

            void OwnToggles()
            {
                Toggle("SaveToggleButton", "Save progress", "Only for you: keep the quests and silver you earn in team runs. Your friends have their own switch.",
                    ModConfig.AllowSavesDuringNetplay);
                Toggle("FadeTeammatesToggleButton", "Fade teammates' attacks", "Only for you: your teammates' attacks become see-through, so that your own stand out.",
                    ModConfig.FadeTeammateAttacks);
            }

            Toggle("SharedExpToggleButton", "Shared XP", "You all get the same XP and gold and level up together. The game waits while you pick. Off: everyone levels alone.", ModConfig.EnabledSharedExperience);
            Toggle("SameStartToggleButton", "Same start", "In stage 1 you all get the same level-up and shrine choices. Chests stay random. Needs Shared XP.", ModConfig.SameStart);
            Toggle("DuoShrineToggleButton", "Duo shrines", "A charge shrine or a final boss's pylon fills twice as fast while two players stand in it. A third player adds nothing.", ModConfig.ShrineDuoBoost);
            Toggle("EndlessToggleButton", "Endless", "The run has no last stage: new ones keep coming, each harder than the last, with a boss after every three, until the whole team is down.", ModConfig.EndlessRun);
            Toggle("ChestSkipToggleButton", "Instant chests", "Chest items go straight into your build, without a window and without stopping the game.", ModConfig.SkipChestAnimation);
            Toggle("ProjectileCapToggleButton", "No projectile limit", "A weapon can fire more than 80 projectiles at once. Only very strong builds get there. Can cost frame rate.", ModConfig.NoProjectileCap);
            Toggle("EnemyCapToggleButton", "No enemy limit", "More than the usual 500 to 600 enemies can be alive at once. Harder, and can cost a lot of frame rate.", ModConfig.NoEnemyCap);
            OwnToggles();

            body = kit.Window(Screen(View.OwnOptions), "Your Options", 0f, 0f, 760f, 310f, () => SetOptions(false), out _);
            y = 20f;
            OwnToggles();
        }

        private void RefreshOptions()
        {
            foreach (var (button, setting) in toggles)
            {
                MenuKit.SetLabel(button, setting.Value ? "ON" : "OFF");
                kit.SetBlue(button, setting.Value);
            }
        }

        internal void SetOptions(bool show)
        {
            showingOptions = show;
            Refresh();
        }

        // ---------------------------------------------------------------- joining

        private TextMeshProUGUI workingLabel;

        private void BuildWorking()
        {
            var body = kit.Window(Screen(View.Working), "Multiplayer", 0f, 0f, 760f, 430f, () => session.Cancel(), out _);
            workingLabel = kit.Label(body, "", 20f, 20f, 720f, 60f, 28f, Color.white, TextAlignmentOptions.Center);
            replyLabel = kit.Label(body, "", 20f, 85f, 720f, 70f, 52f, MenuKit.Yellow, TextAlignmentOptions.Center);
            replyHint = kit.Label(body, "", 20f, 160f, 720f, 60f, 22f, MenuKit.Soft, TextAlignmentOptions.Top);
            copyReplyButton = Add(kit.Button(body, "CopyReplyButton", "Copy", 250f, 235f, () => Copy(transport.Session.PublicCode, "")));
            cancelButton = Add(kit.Button(body, "LobbyStopButton", "Cancel", 510f, 235f, () => session.Cancel()));
        }

        private TextMeshProUGUI replyLabel, replyHint;
        private CustomButton copyReplyButton, cancelButton;

        private void RefreshWorking()
        {
            var reply = transport.Session.NeedsReplyByHand ? transport.Session.PublicCode : "";
            Text(workingLabel, reply.Length > 0 ? "Still trying. This reply code can help:" : session.StatusMessage);
            Text(replyLabel, reply);
            Text(replyHint, reply.Length == 0 ? ""
                : transport.Session.IsHardToReach ? "Your internet connection may block this. If it fails, host the game yourself."
                : "Copy it and send it to the host. A Paste Reply button appears in their lobby.");
            Show(copyReplyButton, reply.Length > 0);
            cancelButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(reply.Length > 0 ? 510f : 380f, -235f);
        }

        // ---------------------------------------------------------------- text entry

        private const int MaxEntryLength = 64;

        /// <summary>For players without a keyboard: pick one character at a time.</summary>
        private const string Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.:-";

        private Entry entry;
        private string entryText = "";
        private int letter;
        private TextMeshProUGUI entryTitle, entryLabel, entryHint, entryStatus;
        private RectTransform entryWindow;
        private CustomButton pasteButton, confirmButton, addButton, nextButton, previousButton, deleteButton;

        private void BuildEntry()
        {
            var body = kit.Window(Screen(View.Entry), "Join Game", 0f, 0f, 760f, 560f, () => SetView(View.Home), out entryTitle);
            entryHint = kit.Label(body, "", 20f, 25f, 720f, 34f, 24f, MenuKit.Soft, TextAlignmentOptions.Top);
            var box = MenuKit.Box(body, "Input", 60f, 75f, 640f, 90f, new Color(0f, 0f, 0f, 0.55f));
            entryLabel = kit.Label(box, "", 10f, 0f, 620f, 90f, 44f, Color.white, TextAlignmentOptions.Center);
            entryStatus = kit.Label(body, "", 20f, 172f, 720f, 34f, 22f, MenuKit.Orange, TextAlignmentOptions.Top);

            previousButton = Add(kit.Button(body, "EntryPreviousLetterButton", "<", 130f, 215f, () => StepLetter(-1)));
            addButton = Add(kit.Button(body, "EntryAddLetterButton", "A", 290f, 215f, AddLetter));
            nextButton = Add(kit.Button(body, "EntryNextLetterButton", ">", 450f, 215f, () => StepLetter(1)));
            deleteButton = Add(kit.Button(body, "EntryDeleteLetterButton", "Delete", 620f, 215f, DeleteLetter));

            pasteButton = Add(kit.Button(body, "EntryPasteButton", "Paste", 250f, 215f, Paste));
            confirmButton = Add(kit.Button(body, "EntryConfirmButton", "Join", 510f, 215f, ConfirmEntry, primary: true));
            entryWindow = body.parent.GetComponent<RectTransform>();
        }

        private void OpenEntry(Entry kind, string text)
        {
            entry = kind;
            entryText = text;
            Notice("");
            SetView(View.Entry);
        }

        private void RefreshEntry()
        {
            Text(entryTitle, entry switch { Entry.Join => "Join Game", Entry.Name => "Your Name", _ => "Online Server" });
            Text(entryHint, entry switch
            {
                Entry.Join => "Type or paste your friend's invite code, room code or address",
                Entry.Name => "What your friends will see",
                _ => "Address of a TeamBonk server, for room codes over the internet",
            });
            Text(entryLabel, entryText + (Time.unscaledTime % 1f < 0.5f ? "_" : " "));
            Text(entryStatus, notice);
            MenuKit.SetLabel(confirmButton, entry == Entry.Join ? "Join" : "Save");

            var controller = MyInputManager.IsUsingController();
            foreach (var button in new[] { previousButton, addButton, nextButton, deleteButton })
            {
                Show(button, controller);
            }

            // The letters take a row of their own above the other two.
            entryWindow.sizeDelta = new Vector2(760f, controller ? 480f : 390f);
            var y = controller ? -305f : -215f;
            pasteButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(250f, y);
            confirmButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(510f, y);

            MenuKit.SetLabel(previousButton, $"< {LetterAt(-1)}");
            MenuKit.SetLabel(addButton, $"Add {LetterAt(0)}");
            MenuKit.SetLabel(nextButton, $"{LetterAt(1)} >");
        }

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
                Paste();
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

            // W, A, S and D also move the selection; keep Enter on JOIN.
            ButtonManager.ForceHoverButton(confirmButton);
        }

        private static string ReadClipboard()
        {
            try
            {
                return GUIUtility.systemCopyBuffer?.Trim() ?? "";
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[lobby] Could not read the clipboard: {ex.GetType().Name}: {ex.Message}");
                return "";
            }
        }

        private void Paste()
        {
            var text = ReadClipboard();
            if (text.Length == 0)
            {
                Notice("The clipboard is empty");
            }
            else
            {
                entryText = text.Length > MaxEntryLength ? text[..MaxEntryLength] : text;
            }

            RefreshEntry();
        }

        private void ConfirmEntry()
        {
            var text = entryText.Trim();
            switch (entry)
            {
                case Entry.Join:
                    if (text.Length == 0)
                    {
                        Notice("Enter a room code or an address first");
                        return;
                    }

                    view = View.Home;
                    session.Join(text);
                    Refresh();
                    return;

                case Entry.Name:
                    ModConfig.PlayerName.Value = SessionTransport.CleanName(text);
                    break;

                case Entry.Server when text.Length == 0:
                    ModConfig.ServerAddress.Value = "";
                    break;

                case Entry.Server:
                    if (!SessionTransport.TryParseAddress(text, out var host, out var port, RelayServer.DefaultPort))
                    {
                        Notice("That is not an address. Example: play.example.org:27100");
                        return;
                    }

                    ModConfig.ServerAddress.Value = host;
                    ModConfig.ServerPort.Value = port;
                    break;
            }

            ModConfig.Save();
            SetView(View.Home);
        }

        // ---------------------------------------------------------------- views

        private View CurrentView() =>
            session.IsBusy ? View.Working
            : lobby.IsInLobby ? !showingOptions ? View.Lobby : lobby.IsLocalPlayerHost ? View.Options : View.OwnOptions
            : view == View.Entry ? View.Entry
            : View.Home;

        public void Update()
        {
            if (root == null)
            {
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
        }

        private void GoBack()
        {
            switch (view)
            {
                case View.Home: Leave(); break;
                case View.Entry: SetView(View.Home); break;
                case View.Options or View.OwnOptions: SetOptions(false); break;
                case View.Working: session.Cancel(); break;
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

            var inLobby = lobby.IsInLobby;
            if (inLobby && (!wasInLobby || seenRoster != lobby.RosterVersion))
            {
                seenRoster = lobby.RosterVersion;
                showingOptions &= wasInLobby;
                if (prepared)
                {
                    TellCharacter();
                }
            }

            wasInLobby = inLobby;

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
            if (selected == null || !selected.transform.IsChildOf(root.transform))
            {
                Focus();
            }
        }

        private void SetView(View next)
        {
            view = next;
            foreach (var (kind, screen) in screens)
            {
                Active(screen, kind == view);
            }

            RefreshView();
            Focus();
        }

        /// <summary>Keyboard and controller need a selected button on every screen.</summary>
        private void Focus()
        {
            var focus = view switch
            {
                View.Home => hostButton,
                View.Entry => MyInputManager.IsUsingController() ? addButton : confirmButton,
                View.Lobby => characterButton,
                View.Options => toggles[0].Button,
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
                case View.Options or View.OwnOptions: RefreshOptions(); break;
                case View.Working: RefreshWorking(); break;
            }

            // The window keeps a list, in which hidden buttons would stay selectable.
            window?.FindAllButtonsInWindow();
        }

        [HideFromIl2Cpp]
        private Transform Screen(View kind)
        {
            var screen = MenuKit.Group(root.transform, kind.ToString());
            screens[kind] = screen;
            return screen.transform;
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

            Destroy(root);
            root = null;

            if (hiddenMenuGroups.Count > 0 && mainMenu != null)
            {
                ShowMainMenu();
                mainMenu.menuCamera.GoToMain();
            }
        }

#if DEBUG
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
