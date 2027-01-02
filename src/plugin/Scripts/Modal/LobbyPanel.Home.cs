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
    /// The multiplayer screen, laid out like the game's own main menu: big buttons in the middle, small ones in the corner. The
    /// player already stands on the stage, to the left, where the lobby then fills up beside them.
    /// </summary>
    internal partial class LobbyPanel
    {
        private const float HomeX = -500f;

        /// <summary>A lobby that can be joined with one press: a friend's on Steam, or one on this network.</summary>
        private sealed record OpenLobby(string Name, bool IsOnSteam, int Players, int MaxPlayers, bool Joinable, bool SameVersion, ulong Friend, Action Join);

        private sealed class LobbyLine
        {
            public GameObject Root;
            public RawImage Picture, Steam;
            public TextMeshProUGUI Name, Where;
            public CustomButton Join;
        }

        /// <summary>Steam's own icon, next to what goes through Steam. It stands alone and unchanged, as Valve wants it.</summary>
        [HideFromIl2Cpp]
        private static RawImage SteamIcon(Transform parent, float x, float y, float size)
        {
            var icon = MenuKit.Box(parent, "Steam", x, y, size, size, Color.white).GetComponent<RawImage>();
            icon.texture = Pictures.Steam;
            icon.gameObject.SetActive(false);
            return icon;
        }

        /// <summary>Shows it or not, and moves the text beside it. Without Steam on this computer there is no icon to show.</summary>
        [HideFromIl2Cpp]
        private static void ShowSteam(RawImage icon, bool shown, TextMeshProUGUI text, float left, float right)
        {
            shown &= Pictures.Steam != null;
            Active(icon.gameObject, shown);
            var from = shown ? left + icon.rectTransform.sizeDelta.x + 8f : left;
            text.rectTransform.anchoredPosition = new Vector2(from, text.rectTransform.anchoredPosition.y);
            text.rectTransform.sizeDelta = new Vector2(right - from, text.rectTransform.sizeDelta.y);
        }

        private readonly LobbyLine[] lines = new LobbyLine[5];
        private List<OpenLobby> openLobbies = [];
        private readonly Dictionary<ulong, Texture2D> pictures = [];
        private CustomButton hostButton, serverButton, nameButton, updateButton;
        private GameObject updateCard, nobodyCard, homeStatusBox;
        private RawImage mySteam;
        private TextMeshProUGUI nameLabel, homeStatus, updateLabel;

        [HideFromIl2Cpp]
        private IEnumerable<string> BuildHome()
        {
            var screen = Screen(View.Home);
            Wordmark(screen);
            yield return "title";

            var middle = MenuKit.Pinned(screen, "Buttons", 0.5f, 0.5f, 0f, 170f, 520f, 420f, Color.clear);
            homeButtons = middle;
            backToRunButton = Add(kit.Button(middle, "BackToRunButton", "Back to the Run", 260f, -105f, BackToRun, primary: true, fontSize: 42f, width: 420f));
            hostButton = Add(kit.Button(middle, "HostButton", "Host Game", 260f, 0f, () => session.Host(), primary: true, fontSize: 42f, width: 420f));
            Add(kit.Button(middle, "JoinButton", "Join With Code", 260f, 105f, () => OpenEntry(Entry.Join, ""), fontSize: 42f, width: 420f));
            Add(kit.Button(middle, "BackButton", "Back", 260f, 210f, Leave, fontSize: 32f, width: 240f));
            homeStatusBox = kit.Card(middle, "Status", 0f, 310f, 520f, 90f).gameObject;
            homeStatus = kit.Label(homeStatusBox.transform, "", 15f, 0f, 490f, 90f, 24f, MenuKit.Orange, TextAlignmentOptions.Center);

            yield return "home";

            var me = MenuKit.Pinned(screen, "Me", 0.5f, 0.5f, HomeX, CardTop, 240f, 132f, Color.clear);
            var myCard = kit.Card(me, "Card", 0f, 0f, 240f, 56f);
            nameLabel = kit.Label(myCard, "", 12f, 0f, 216f, 56f, 28f, MenuKit.Yellow, TextAlignmentOptions.Center);
            mySteam = SteamIcon(myCard, 12f, 14f, 28f);
            ShrinkToFit(nameLabel, 18f);
            nameButton = Add(kit.Button(me, "NameButton", "Change Name", 120f, 66f, () => OpenEntry(Entry.Name, ModConfig.PlayerName.Value), fontSize: 22f, width: 200f));

            var right = MenuKit.Pinned(screen, "FriendsToJoin", 1f, 0.5f, -60f, 215f, 480f, 600f, Color.clear);
            kit.Heading(right, "Join a friend", 4f, 0f, 476f, 40f, 32f, TextAlignmentOptions.Left);
            for (var i = 0; i < lines.Length; i++)
            {
                var slot = i;
                var card = kit.Card(right, $"Friend{i}", 0f, 50f + (i * 104f), 480f, 96f);
                lines[i] = new LobbyLine
                {
                    Root = card.gameObject,
                    Picture = kit.Portrait(card, 10f, 10f, 76f),
                    Name = kit.Label(card, "", 100f, 16f, 235f, 36f, 28f, Color.white),
                    Where = kit.Label(card, "", 100f, 54f, 235f, 30f, 21f, MenuKit.Soft),
                    Steam = SteamIcon(card, 100f, 53f, 24f),
                    Join = Add(kit.Button(card, $"JoinLobby{i}", "Join", 408f, 17f, () => JoinLobby(slot), primary: true, fontSize: 26f, width: 116f)),
                };
                ShrinkToFit(lines[i].Name, 18f);
                yield return "friends";
            }

            nobodyCard = kit.Card(right, "Nobody", 0f, 50f, 480f, 64f).gameObject;
            kit.Label(nobodyCard.transform, "Nobody is hosting right now", 15f, 0f, 450f, 64f, 23f, MenuKit.Soft, TextAlignmentOptions.Center);

            var corner = MenuKit.Pinned(screen, "Corner", 0f, 0f, 40f, 190f, 260f, 150f, Color.clear);
            serverButton = Add(kit.Button(corner, "ServerButton", "Server", 130f, 0f, () => OpenEntry(Entry.Server, ServerSetting()), fontSize: 26f, width: 260f));
            runsButton = Add(kit.Button(corner, "RunsButton", "Past Runs", 130f, 80f, OpenRuns, fontSize: 26f, width: 260f));

            var update = MenuKit.Pinned(screen, "Update", 0f, 1f, 40f, -40f, 470f, 90f, Color.clear);
            updateCard = update.gameObject;
            var note = kit.Card(update, "Card", 0f, 0f, 470f, 90f);
            updateLabel = kit.Label(note, "", 20f, 0f, 275f, 90f, 26f, MenuKit.Yellow, TextAlignmentOptions.Left);
            updateButton = Add(kit.Button(note, "UpdateButton", "Update", 380f, 15f, UpdateCheck.Press, fontSize: 24f, width: 150f));
        }

        private static void ShowUpdate(GameObject card, TextMeshProUGUI label, CustomButton button)
        {
            Active(card, UpdateCheck.State != UpdateCheck.Step.None);
            var (text, press) = UpdateCheck.Note();
            Text(label, text);
            MenuKit.SetLabel(button, press);
        }

        private RectTransform homeButtons;
        private CustomButton backToRunButton;
        private bool wantsBack;

        /// <summary>For whoever dropped out of one: the game crashed, or the connection was gone.</summary>
        private void BackToRun()
        {
            var saved = OwnRunFile.Read();
            if (saved != null)
            {
                wantsBack = true;
                session.JoinAgain(saved.Invite);
            }
        }

        [HideFromIl2Cpp]
        private static void Wordmark(Transform screen)
        {
            var texture = Pictures.Wordmark;
            if (texture != null)
            {
                MenuKit.Pinned(screen, "Wordmark", 0.5f, 0.5f, 0f, 500f, 760f, 760f * texture.height / texture.width, Color.white).GetComponent<RawImage>().texture = texture;
            }
        }

        private void RefreshHome()
        {
            Suggestions.Reset();
            transport.Session.SearchLan();
            openLobbies = SteamFriends.Instance.Lobbies()
                .Select(l => new OpenLobby(l.Name, true, l.Players, l.MaxPlayers, l.Joinable, l.SameVersion, l.Friend, () => session.JoinFriend(l.Friend)))
                .Concat(transport.Session.LanGames
                    .Select(g => new OpenLobby(g.HostName, false, g.Players, g.MaxPlayers, g.Joinable, g.SameVersion, 0, () => session.Join($"{g.Address}:{g.Port}"))))
                .OrderByDescending(l => l.Joinable && l.SameVersion)
                .ToList();
#if DEBUG
            openLobbies.AddRange(TestLobbies);
#endif

            Text(nameLabel, SteamFriends.Instance.OwnName);
            var viaSteam = SteamFriends.Instance.IsAvailable;
#if DEBUG
            viaSteam |= TestScreens;
#endif
            ShowSteam(mySteam, viaSteam, nameLabel, 12f, 228f);
            Show(nameButton, !viaSteam);
            var isNameless = ModConfig.PlayerName.Value == (string)ModConfig.PlayerName.DefaultValue; // or the others play with "Player"
            MenuKit.SetLabel(nameButton, isNameless ? "Pick a Name" : "Change Name");
            kit.SetBlue(nameButton, isNameless);
            Show(serverButton, !ModConfig.SteamOnly.Value);
            MenuKit.SetLabel(serverButton, ServerSetting().Length == 0 ? "Server: Off" : "Server: On");
            Show(runsButton, PastRuns.All.Count > 0);
            Active(nobodyCard, openLobbies.Count == 0);
            ShowUpdate(updateCard, updateLabel, updateButton);

            var canGoBack = OwnRunFile.Exists;
            Show(backToRunButton, canGoBack);
            kit.SetBlue(hostButton, !canGoBack);
            homeButtons.anchoredPosition = new Vector2(0f, canGoBack ? 95f : 170f);

            Text(homeStatus, notice);
            Active(homeStatusBox, homeStatus.text.Length > 0);

            for (var i = 0; i < lines.Length; i++)
            {
                var shown = i < openLobbies.Count;
                Active(lines[i].Root, shown);
                if (shown)
                {
                    var one = openLobbies[i];
                    lines[i].Picture.texture = one.Friend != 0 ? Picture(one.Friend) : Pictures.Icon;
                    Text(lines[i].Name, one.Name);
                    Text(lines[i].Where, !one.SameVersion ? "Different version"
                        : one.Players >= one.MaxPlayers ? "Lobby is full"
                        : !one.Joinable ? "Already in a run"
                        : $"{one.Players} of {one.MaxPlayers} players");
                    ShowSteam(lines[i].Steam, one.IsOnSteam, lines[i].Where, 100f, 335f);
                    Enable(lines[i].Join, one.SameVersion && one.Joinable);
                }
            }
        }

        private readonly Dictionary<ulong, float> nextPictureTry = [];
        private const float PictureRetrySeconds = 2f;

        /// <summary>Somebody's picture on Steam, through the game's own loader for its leaderboards. Those of strangers take a moment to arrive.</summary>
        private Texture Picture(ulong friend)
        {
            pictures.TryGetValue(friend, out var picture);
            if (picture == null && Time.unscaledTime >= nextPictureTry.GetValueOrDefault(friend))
            {
                nextPictureTry[friend] = Time.unscaledTime + PictureRetrySeconds;
                try
                {
                    SteamFriends.Instance.AskAbout(friend);
                    picture = Assets.Scripts.Steam.SteamUtility.LoadAvatar(friend, 1);
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogDebug($"[steam] no picture yet: {ex.Message}");
                }

                pictures[friend] = picture;
            }

            return picture != null ? picture : Pictures.Icon;
        }

        private void JoinLobby(int slot)
        {
            if (slot < openLobbies.Count)
            {
                openLobbies[slot].Join();
                Refresh();
            }
        }

        private static string ServerSetting() =>
            ModConfig.ServerAddress.Value.Length == 0 ? "" : $"{ModConfig.ServerAddress.Value}:{ModConfig.ServerPort.Value}";

        // ---------------------------------------------------------------- lobby

        // ---------------------------------------------------------------- joining

        private TextMeshProUGUI workingLabel;

        private void BuildWorking()
        {
            var body = kit.Window(Dimmed(View.Working), "Multiplayer", 0f, 0f, 760f, 430f, () => session.Cancel(), out _);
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
            var body = kit.Window(Dimmed(View.Entry), "Join Game", 0f, 0f, 760f, 560f, () => SetView(View.Home), out entryTitle);
            entryHint = kit.Label(body, "", 20f, 25f, 720f, 34f, 24f, MenuKit.Soft, TextAlignmentOptions.Top);
            var box = MenuKit.Box(body, "Input", 60f, 75f, 640f, 90f, new Color(0f, 0f, 0f, 0.55f));
            entryLabel = kit.Label(box, "", 10f, 0f, 620f, 90f, 44f, Color.white, TextAlignmentOptions.Center);
            entryStatus = kit.Label(body, "", 20f, 172f, 720f, 34f, 22f, MenuKit.Orange, TextAlignmentOptions.Top);

            previousButton = Add(kit.Button(body, "EntryPreviousLetterButton", "<", 130f, 215f, () => StepLetter(-1)));
            addButton = Add(kit.Button(body, "EntryAddLetterButton", "A", 290f, 215f, AddLetter));
            nextButton = Add(kit.Button(body, "EntryNextLetterButton", ">", 450f, 215f, () => StepLetter(1)));
            deleteButton = Add(kit.Button(body, "EntryDeleteLetterButton", "Delete", 620f, 215f, DeleteLetter));

            pasteButton = Add(kit.Button(body, "EntryPasteButton", "Paste", 260f, 215f, Paste, fontSize: 32f, width: 220f));
            confirmButton = Add(kit.Button(body, "EntryConfirmButton", "Join", 500f, 215f, ConfirmEntry, primary: true, fontSize: 32f, width: 220f));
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
                Entry.Join => "Type or paste the code that your friend sent you",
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
            pasteButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(260f, y);
            confirmButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(500f, y);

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

        /// <summary>
        /// The game presses the selected button with E and space too, and those belong to the text here: a name could not have an E in it.
        /// While it is typed only the mouse and Enter press buttons.
        /// </summary>
        internal static bool IsTyping => Current != null && Current.root != null && Current.view == View.Entry && !MyInputManager.IsUsingController()
            && !(Input.GetMouseButton(0) || Input.GetMouseButtonUp(0) || Input.GetKey(KeyCode.Return) || Input.GetKey(KeyCode.KeypadEnter));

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
            text = entry == Entry.Join ? InviteCode.FindIn(text) : text; // people copy the whole message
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
                        Notice("That's not an address. Example: play.example.org:27100");
                        return;
                    }

                    ModConfig.ServerAddress.Value = host;
                    ModConfig.ServerPort.Value = port;
                    break;
            }

            ModConfig.Save();
            SetView(View.Home);
        }
    }
}
