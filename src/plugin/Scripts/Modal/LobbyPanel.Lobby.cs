using Assets.Scripts._Data.Tomes;
using Assets.Scripts.Inventory__Items__Pickups.Items;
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
    /// The lobby: the whole team side by side on the stage, what it is waiting for above them, and one bar of buttons below.
    /// Inviting and the options open over it.
    /// </summary>
    internal partial class LobbyPanel
    {
        /// <summary>Under everyone on the stage: who they are and whether they are ready. The free place has the invite.</summary>
        private sealed class NameCard
        {
            public RectTransform Root;
            public GameObject Filled, Free;
            public RawImage Picture, RankFrame, RankIcon, Steam;
            public TextMeshProUGUI Name, Character, Rank, Status;
            public int ShownRank = -1;
            public CustomButton Remove, Invite;
            public float Target;
            public uint Id;
        }

        /// <summary>One thing that can be on or off. The host decides about the run; the rest is everyone's own. <c>Fixed</c>: what another
        /// rule makes of it, or null while there is a choice.</summary>
        private sealed record Rule(string Title, string Help, Func<Texture> Icon, BepInEx.Configuration.ConfigEntry<bool> Setting, Func<bool> OfHost = null, Func<bool?> Fixed = null);

        private const float CardWidth = 210f, CardTop = -314f, CardHeight = 114f, WidestStep = 300f, ChipHeight = 52f, MenuLeft = 40f, SideWidth = 212f;

        private readonly List<NameCard> cards = [];
        private readonly List<(Rule Rule, RectTransform Box, TextMeshProUGUI Label)> chips = [];
        private readonly List<(Rule Rule, CustomButton Button, CustomButton Suggest, TextMeshProUGUI Title, TextMeshProUGUI State, TextMeshProUGUI Help)> toggles = [];
        private List<Rule> rules;
        private LobbyStage stage;
        private int toldMembers;
        private TextMeshProUGUI lobbyStatus;
        private CustomButton characterButton, readyButton, mapButton;
        private uint removeArmed;

        private GameObject lobbyUpdateCard;
        private TextMeshProUGUI lobbyUpdateLabel;
        private CustomButton lobbyUpdateButton;

        [HideFromIl2Cpp]
        private IEnumerable<string> BuildLobby()
        {
            rules = Rules(lobby);
            var screen = Screen(View.Lobby);
            for (var i = 0; i < transport.Session.MaxPlayers; i++)
            {
                cards.Add(BuildCard(screen));
                yield return "players";
            }

            lobbyStatus = kit.Heading(MenuKit.Pinned(screen, "Status", 0.5f, 1f, 0f, -36f, 1300f, 60f, Color.clear), "", 0f, 0f, 1300f, 60f, 44f, TextAlignmentOptions.Center);
            foreach (var rule in rules.Where(r => r.OfHost != null))
            {
                var box = kit.Card(screen, rule.Title, 0f, 0f, 200f, ChipHeight);
                box.anchorMin = box.anchorMax = box.pivot = new Vector2(0.5f, 1f);
                Icon(box, rule, 10f, 7f, 38f);
                chips.Add((rule, box, kit.Label(box, rule.Title, 58f, 0f, 300f, ChipHeight, 23f, Color.white, TextAlignmentOptions.Left)));
            }

            BuildSuggestion(screen);
            yield return "lobby";

            // Where the main menu has its side screens and Exit: the game's own screens, and the way out below them.
            var menu = MenuKit.Pinned(screen, "Menu", 0f, 0f, MenuLeft, 368f, SideWidth, 324f, Color.clear);
            CustomButton Side(Transform parent, string name, string label, float x, float y, Action onClick) => Add(kit.Button(parent, name, label, x, y, onClick, fontSize: 26f, width: SideWidth));

            var unlocks = Side(menu, "UnlocksButton", "Unlocks", SideWidth / 2f, 0f, () => Visit(mainMenu.GoToUnlocks));
            var quests = Side(menu, "QuestsButton", "Quests", SideWidth / 2f, 78f, () => Visit(mainMenu.GoToQuests));
            var shop = Side(menu, "ShopButton", "Shop", SideWidth / 2f, 156f, () => Visit(mainMenu.GoToShop));
            Side(menu, "LeaveButton", "Leave", SideWidth / 2f, 256f, LeaveLobby).SetColours(new Color32(0xB4, 0x2F, 0x2B, 0xFF), new Color32(0x90, 0x26, 0x22, 0xFF));

            // After a run the team is back here and not on the first page.
            var update = MenuKit.Pinned(screen, "Update", 0f, 0f, MenuLeft, 712f, SideWidth, 134f, Color.clear);
            lobbyUpdateCard = update.gameObject;
            var note = kit.Card(update, "Card", 0f, 0f, SideWidth, 134f);
            lobbyUpdateLabel = kit.Label(note, "", 12f, 12f, SideWidth - 24f, 36f, 23f, MenuKit.Yellow, TextAlignmentOptions.Center);
            ShrinkToFit(lobbyUpdateLabel, 16f);
            lobbyUpdateButton = Add(kit.Button(note, "LobbyUpdateButton", "Update", SideWidth / 2f, 56f, UpdateCheck.Press, fontSize: 24f, width: SideWidth - 40f));
            yield return "menu";

            // What the run needs, and nothing else: who you are, the way in, and its rules.
            var bar = MenuKit.Pinned(screen, "Buttons", 0.5f, 0f, 0f, 98f, 1000f, 98f, Color.clear);
            const float beside = 200f + 14f + (SideWidth / 2f);
            characterButton = Side(bar, "CharacterButton", "Character", 500f - beside, 17f, ChooseCharacter);
            readyButton = Add(kit.Button(bar, "LobbyReadyButton", "Ready", 500f, 8f, ToggleReady, primary: true, fontSize: 42f, width: 400f));
            mapButton = Add(kit.Button(bar, "ChooseMapButton", "Choose Map", 500f, 8f, ChooseMap, primary: true, fontSize: 42f, width: 400f));
            Side(bar, "NetplayOptionsButton", "Options", 500f + beside, 17f, () => Open(View.Options));
            yield return "start";

            menuAlerts = UnityEngine.Object.FindObjectOfType<MenuAlerts>(true);
            if (menuAlerts != null)
            {
                unlocksAlert = AddAlert(unlocks, menuAlerts.alertUnlocks);
                questsAlert = AddAlert(quests, menuAlerts.alertQuests);
                shopAlert = AddAlert(shop, menuAlerts.alertShop);
            }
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
        private NameCard BuildCard(Transform screen)
        {
            var card = new NameCard { Root = MenuKit.Pinned(screen, "Player", 0.5f, 0.5f, 0f, CardTop, CardWidth, CardHeight, Color.clear) };
            card.Filled = MenuKit.Group(card.Root, "Filled");
            Transform filled = kit.Card(card.Filled.transform, "Card", 0f, 0f, CardWidth, CardHeight);
            card.Picture = MenuKit.Box(filled, "Picture", 12f, 10f, 32f, 32f, Color.white).GetComponent<RawImage>();
            card.Name = kit.Label(filled, "", 12f, 9f, CardWidth - 24f, 34f, 27f, Color.white, TextAlignmentOptions.Center);
            ShrinkToFit(card.Name, 16f);
            card.Character = kit.Label(filled, "", 0f, 43f, CardWidth, 30f, 21f, Color.white, TextAlignmentOptions.Left);
            card.Character.enableWordWrapping = false;
            card.RankFrame = MenuKit.Box(filled, "RankFrame", 0f, 43f, 26f, 30f, Color.white).GetComponent<RawImage>();
            card.RankIcon = MenuKit.Box(card.RankFrame.transform, "RankIcon", 4f, 6f, 18f, 18f, Color.white).GetComponent<RawImage>();
            card.Rank = kit.Label(filled, "", 0f, 43f, 60f, 30f, 21f, Color.white, TextAlignmentOptions.Left);
            card.Status = kit.Label(filled, "", 0f, 74f, CardWidth, 30f, 22f, Color.white, TextAlignmentOptions.Center);
            card.Steam = SteamIcon(filled, 12f, 78f, 22f);
            ShrinkToFit(card.Status, 16f);
            card.Remove = Add(kit.Cross(filled, CardWidth - 22f, -8f, () => RemovePlayer(card.Id)));
            card.Free = MenuKit.Group(card.Root, "Free");
            card.Invite = Add(kit.Button(card.Free.transform, "InviteButton", "Invite", CardWidth / 2f, 28f, InviteOrPaste, primary: true, fontSize: 28f, width: 180f));
            return card;
        }

        private void RefreshLobby()
        {
            ShowUpdate(lobbyUpdateCard, lobbyUpdateLabel, lobbyUpdateButton);
            var isHost = lobby.IsLocalPlayerHost;
            var members = lobby.GetMembers();
            var host = members.FirstOrDefault(m => m.IsHost);
            transport.ShowToFriends();

            // One free place is shown, not five, and only to the one who can invite.
            var places = Math.Min(members.Count + (isHost ? 1 : 0), cards.Count);
            var width = root.GetComponent<RectTransform>().rect.width - CardWidth - (2f * (MenuLeft + SideWidth + 24f)); // between the buttons on the left and as much on the right
            var step = Math.Min(WidestStep, places > 1 ? width / (places - 1) : 0f);
            if (members.Count != toldMembers)
            {
                toldMembers = members.Count;
                stats.SendRank(); // somebody new has not heard it yet
            }

            var hasReply = HasReply; // reads the clipboard
            var showPictures = members.Any(m => transport.AccountOf(m.ConnectionId) != 0);
#if DEBUG
            showPictures |= TestScreens;
#endif
            var people = new List<LobbyStage.Person>();
            for (var i = 0; i < cards.Count; i++)
            {
                var card = cards[i];
                var isNew = !card.Root.gameObject.activeSelf;
                Active(card.Root.gameObject, i < places);
                if (i >= places)
                {
                    continue;
                }

                card.Target = (i - ((places - 1) / 2f)) * step;
                if (isNew)
                {
                    card.Root.anchoredPosition = new Vector2(card.Target, CardTop);
                }

                var filled = i < members.Count;
                Active(card.Filled, filled);
                Active(card.Free, !filled);
                if (filled)
                {
                    var member = members[i];
                    RefreshCard(card, member, isHost);
                    ShowPicture(card, showPictures, transport.AccountOf(member.ConnectionId));
                    people.Add(new(member.IsLocal ? LobbyStage.Me : member.ConnectionId, (ECharacter)member.Character, member.Skin, card.Target));
                }
                else
                {
                    MenuKit.SetLabel(card.Invite, hasReply ? "Paste Reply" : "Invite");
                    people.Add(new(LobbyStage.Nobody, ECharacter.Fox, "", card.Target));
                }
            }

            stage.Show(people);

            // Only what is on: a list of everything that is off tells nobody anything.
            var on = chips.Where(c => IsOn(c.Rule)).ToList();
            var x = -((on.Sum(c => 74f + c.Label.preferredWidth) + (10f * (on.Count - 1))) / 2f);
            foreach (var (rule, box, label) in chips)
            {
                var shown = IsOn(rule);
                Active(box.gameObject, shown);
                if (shown)
                {
                    var wide = 74f + label.preferredWidth;
                    box.sizeDelta = new Vector2(wide, ChipHeight);
                    box.anchoredPosition = new Vector2(x + (wide / 2f), -114f);
                    x += wide + 10f;
                }
            }

            RefreshSuggestions(on.Count > 0 ? SuggestionTop : -114f);
            Show(mapButton, isHost);
            Enable(mapButton, lobby.AreGuestsReady);
            Show(readyButton, !isHost && !RunReturn.HasToWait);
            MenuKit.SetLabel(readyButton, lobby.IsLocalPlayerReady ? "Not Ready" : "Ready");

            var waitingFor = members.Where(m => !m.IsHost && !m.IsReady).Select(m => m.Name).ToList();
            var (text, color) = notice.Length > 0 ? (notice, MenuKit.Orange)
                : transport.Session.State == SessionState.Reconnecting ? ("Connection lost. Reconnecting...", MenuKit.Orange)
                : isHost && members.Count < 2 ? ("Invite a friend to begin", Color.white)
                : isHost && waitingFor.Count > 0 ? ($"Waiting for {string.Join(", ", waitingFor)}", Color.white)
                : isHost ? ("Everyone is ready!", MenuKit.Green)
                : host.IsReady ? ($"{host.Name} is choosing the map", MenuKit.Green)
                : !lobby.IsLocalPlayerReady ? ("Pick your character, then press Ready", Color.white)
                : waitingFor.Count > 0 ? ($"Waiting for {string.Join(", ", waitingFor)}", Color.white)
                : ($"Waiting for {host.Name} to choose the map", Color.white);
            Text(lobbyStatus, text);
            lobbyStatus.color = color;
        }

        [HideFromIl2Cpp]
        private void RefreshCard(NameCard card, LobbyMemberView member, bool isHost)
        {
            var colour = Helpers.PlayerColours.Of(member.ConnectionId);
            card.Id = member.ConnectionId;
            Text(card.Name, member.Name);
            card.Name.color = colour;

            var data = OtherMods.Character((ECharacter)member.Character);
            Text(card.Character, data == null ? "" : data.GetName());
            ShowRank(card, member.IsLocal ? PlayerStatsSyncService.OwnRank() : (int)(stats.GetRemoteStat(member.ConnectionId, PlayerStatsSyncService.RankKey) ?? 0f));

            var suspended = transport.IsSuspended(member.ConnectionId);
            var (status, color) = suspended ? ("Reconnecting", MenuKit.Orange)
                : member.IsHost ? (member.IsReady ? "Choosing map" : "Host", MenuKit.Yellow)
                : member.IsReady ? ("Ready", MenuKit.Green)
                : member.IsStillInRun ? ("End screen", MenuKit.Soft)
                : ("Not ready", MenuKit.Soft);

            // The connection is only worth a word when it is a slow one.
            var ping = member.IsLocal || suspended ? 0 : transport.GetLatency(member.ConnectionId);
            Text(card.Status, ping < 120 ? status : $"{status}, {ping} ms");
            card.Status.color = color;
            Show(card.Remove, isHost && !member.IsLocal);
        }

        /// <summary>Who is here through Steam has their picture from there, and who is not has the mod's. In a lobby without Steam nobody has one.</summary>
        [HideFromIl2Cpp]
        private void ShowPicture(NameCard card, bool shown, ulong account)
        {
            var viaSteam = account != 0;
#if DEBUG
            viaSteam |= TestScreens && card.Id % 2 == 0;
#endif
            // The same room on both sides, so that the word stays in the middle. What is longer than a word or two needs all of it.
            ShowSteam(card.Steam, viaSteam, card.Status, 12f, CardWidth - 12f);
            if (card.Status.text.Length <= 12)
            {
                card.Status.rectTransform.sizeDelta -= new Vector2(card.Status.rectTransform.anchoredPosition.x - 12f, 0f);
            }

            Active(card.Picture.gameObject, shown);
            var left = shown ? 50f : 12f;
            card.Name.rectTransform.anchoredPosition = new Vector2(left, -9f);
            card.Name.rectTransform.sizeDelta = new Vector2(CardWidth - 12f - left, 34f);
            if (shown)
            {
                card.Picture.texture = account != 0 ? Picture(account) : Pictures.Icon;
#if DEBUG
                if (TestScreens && card.Id % 2 == 0) // in place of a picture from Steam, which the test copies don't have
                {
                    card.Picture.texture = Skins.Icon(ECharacter.Megachad);
                }
#endif
            }
        }

        /// <summary>The character's name with the game's own badge and the rank behind it, in the middle. 0: not known (an older version of the mod).</summary>
        [HideFromIl2Cpp]
        private static void ShowRank(NameCard card, int rank)
        {
            Active(card.RankFrame.gameObject, rank > 0);
            Text(card.Rank, rank > 0 ? rank.ToString() : "");
            var name = card.Character.preferredWidth;
            var x = (CardWidth - name - (rank > 0 ? 10f + 26f + 6f + card.Rank.preferredWidth : 0f)) / 2f;
            card.Character.rectTransform.anchoredPosition = new Vector2(x, -43f);
            card.RankFrame.rectTransform.anchoredPosition = new Vector2(x + name + 10f, -43f);
            card.Rank.rectTransform.anchoredPosition = new Vector2(x + name + 42f, -43f);
            if (rank > 0 && card.ShownRank != rank)
            {
                card.ShownRank = rank;
                Assets.Scripts.Menu.Shop.Rank.Ranks.GetRankTextures(rank, out var frame, out var icon, out var iconColour, out var frameColour);
                card.RankFrame.texture = frame;
                card.RankFrame.color = frameColour;
                card.RankIcon.texture = icon;
                card.RankIcon.color = iconColour;
            }
        }

        /// <summary>Per frame: the cards stay under the figures.</summary>
        private void MoveTeam()
        {
            var step = 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime);
            foreach (var card in cards)
            {
                var at = card.Root.anchoredPosition;
                if (Mathf.Abs(at.x - card.Target) > 0.1f)
                {
                    card.Root.anchoredPosition = new Vector2(Mathf.Lerp(at.x, card.Target, step), CardTop);
                }
            }

            stage.Tick();
        }

        private void ToggleReady()
        {
            Rematch.Stop();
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
                Notice("Couldn't copy it. Type it out instead.");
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

        // ---------------------------------------------------------------- inviting

        private CustomButton steamButton, showCodeButton, copyButton;
        private TextMeshProUGUI codeLabel, codeHint, steamHint;
        private bool showsCode;

        /// <summary>Only in the rare case that a friend had to send their reply code by hand.</summary>
        private bool HasReply => lobby.LobbyCode.Length == 0 && transport.Session.PublicCode.Length > 0
            && ReadClipboard().StartsWith("RE-", StringComparison.OrdinalIgnoreCase);

        private void InviteOrPaste()
        {
            if (HasReply)
            {
                PasteReply();
            }
            else
            {
                Open(View.Invite);
            }
        }

        /// <summary>A window of its own, so that the code is never on the screen that a stream shows.</summary>
        private RectTransform inviteWindow;

        private void BuildInvite()
        {
            var body = kit.Window(Dimmed(View.Invite), "Invite Friends", 0f, 20f, 680f, 530f, () => Open(View.Lobby), out _);
            inviteWindow = body.parent.GetComponent<RectTransform>();
            ShowSteam(SteamIcon(body, 40f, 20f, 28f), true, kit.Label(body, "On Steam", 40f, 22f, 600f, 34f, 26f, MenuKit.Yellow), 40f, 640f);
            steamButton = Add(kit.Button(body, "SteamInviteButton", "Choose Friends", 340f, 64f, SteamFriends.Instance.Invite, primary: true, fontSize: 32f, width: 600f));
            steamHint = kit.Label(body, "Start the game through Steam to invite friends there.", 40f, 74f, 600f, 40f, 22f, MenuKit.Soft, TextAlignmentOptions.Center);
            kit.Label(body, "With a code", 40f, 170f, 600f, 34f, 26f, MenuKit.Yellow);
            var box = MenuKit.Box(body, "Code", 40f, 212f, 600f, 72f, new Color(0f, 0f, 0f, 0.55f));
            codeLabel = kit.Label(box, "", 0f, 0f, 600f, 72f, 40f, Color.white, TextAlignmentOptions.Center);
            codeLabel.enableWordWrapping = false;
            showCodeButton = Add(kit.Button(body, "ShowCodeButton", "Show", 187f, 298f, () =>
            {
                showsCode = !showsCode;
                Refresh();
            }, fontSize: 28f, width: 294f));
            copyButton = Add(kit.Button(body, "CopyInviteButton", "Copy", 493f, 298f, CopyInvite, fontSize: 28f, width: 294f));
            codeHint = kit.Label(body, "", 40f, 382f, 600f, 90f, 22f, MenuKit.Soft, TextAlignmentOptions.Top);
        }

        private void RefreshInvite()
        {
            var viaSteam = SteamFriends.Instance.CanInvite;
            Show(steamButton, viaSteam);
            Active(steamHint.gameObject, !viaSteam);

            var code = lobby.LobbyCode;
            var steam = transport.IsSteamInvite;
#if DEBUG
            steam |= TestScreens;
            code = TestScreens ? "TS-ABCD-EFGH-JKMN-PQRS" : code; // the real one would be in the pictures
#endif
            var direct = code.Length == 0 && transport.Session.PublicCode.Length > 0;
            Text(codeLabel, !showsCode ? "Hidden" : code.Length > 0 ? code : lobby.Invite);
            codeLabel.color = showsCode ? Color.white : MenuKit.Soft;
            MenuKit.SetLabel(showCodeButton, showsCode ? "Hide" : "Show");
            Text(codeHint, notice.Length > 0 ? notice
                : steam || code.Length > 0 ? ""
                : ServerSetting().Length > 0 ? transport.Session.ServerStatus
                : direct && transport.Session.IsHardToReach ? "Your internet connection may block codes. Invite through Steam, or let a friend host."
                : direct ? "Your IP address is in it, so only give it to friends."
                : "For friends on your network. They also see this lobby by themselves.");
            inviteWindow.sizeDelta = new Vector2(680f, steam || code.Length > 0 ? 490f : 530f); // only an IP code needs explaining
            codeHint.color = notice.Length > 0 ? MenuKit.Green : MenuKit.Soft;
        }

        // ---------------------------------------------------------------- options

        /// <summary>Guests name an option by its place in this list: a new one goes to the end, or <c>Protocol.Version</c> goes up.</summary>
        [HideFromIl2Cpp]
        private static List<Rule> Rules(ILobbyViewService lobby)
        {
            var host = Plugin.Services.GetRequiredService<ILobbySettingsService>();
            static Func<Texture> Tome(ETome tome) => () => DataManager.Instance.tomeData.ContainsKey(tome) ? DataManager.Instance.GetTome(tome).icon : null; // some are not in the game yet
            static Func<Texture> Item(EItem item) => () => DataManager.Instance.itemData.ContainsKey(item) ? DataManager.Instance.GetItem(item).icon : null;
            Func<bool?> extra = () => (lobby.IsLocalPlayerHost ? ModConfig.OriginalGame.Value : host.OriginalGame) ? false : null; // the host's own choice comes back with the switch
            return
            [
                new("Original game", "No digging, team quests or shared unlocks, and none of the six below.", Item(EItem.OldMask),
                    ModConfig.OriginalGame, () => host.OriginalGame),
                new("Shared XP", "Everyone gets the same XP and gold and levels up together.", Tome(ETome.Xp),
                    ModConfig.EnabledSharedExperience, () => Plugin.Instance.Mode.EnabledSharedExperience ?? true),
                new("Never pause", "The game goes on, and your rewards wait until you open them.", Item(EItem.TurboSocks),
                    ModConfig.NeverPause, () => host.NeverPause, () => (lobby.IsLocalPlayerHost ? ModConfig.EnabledSharedExperience.Value : Plugin.Instance.Mode.EnabledSharedExperience ?? true) ? null : true),
                new("Instant chests", "Chest items go straight into your build, without a window.", Item(EItem.Key),
                    ModConfig.SkipChestAnimation, () => host.SkipChests),
                new("Endless", "Every stage is harder than the last, until the whole team is down.", Item(EItem.TimeBracelet),
                    ModConfig.EndlessRun, () => host.EndlessEnabled, extra),
                new("Duo shrines", "Shrines and pylons charge faster with every player in them.", Item(EItem.HolyBook),
                    ModConfig.ShrineDuoBoost, () => host.ShrineDuoBoost, extra),
                new("Item trading", "Give a teammate one of your items on every stage, in the pause menu.", Item(EItem.Backpack),
                    ModConfig.ItemTrading, () => host.ItemTrading, extra),
                new("Save progress", "Keep the quests and silver that you earn in team runs.", Tome(ETome.Silver), ModConfig.SaveProgress),
                new("Fade teammates", "Your teammates' attacks are fainter, so you can tell yours apart.", Item(EItem.Ghost), ModConfig.FadeTeammateAttacks),
                new("Team quests", "Extra quests for playing together, in the Quests screen. They pay silver.", Item(EItem.GoldenRing), ModConfig.TeamQuests),
                new("Team Bonk", "Kills fill a circle. When it is full, bring the hammer down together.", Item(EItem.Bonker),
                    ModConfig.TeamBonk, () => host.TeamBonk, extra),
                new("Last stands", "When everyone is down, you have a few seconds to dig yourselves out.", Item(EItem.Medkit),
                    ModConfig.LastStands, () => host.LastStands, extra),
                new("Harder swarm", "In the final swarm, enemies get stronger every minute.", Item(EItem.SoulHarvester),
                    ModConfig.HarderSwarm, () => host.HarderSwarm, extra),
            ];
        }

        private bool IsOn(Rule rule) => rule.OfHost == null || lobby.IsLocalPlayerHost ? rule.Fixed?.Invoke() ?? rule.Setting.Value : rule.OfHost();

        [HideFromIl2Cpp]
        private static void Icon(Transform parent, Rule rule, float x, float y, float size)
        {
            var picture = MenuKit.Box(parent, "Icon", x, y, size, size, Color.white).GetComponent<RawImage>();
            picture.texture = rule.Icon();
            picture.enabled = picture.texture != null;
        }

        private TextMeshProUGUI everyoneHeading;

        /// <summary>The same window for all: a guest sees what the host has chosen and can suggest a change, and sets only their own part.</summary>
        [HideFromIl2Cpp]
        private IEnumerable<string> BuildOptions()
        {
            var body = kit.Window(Dimmed(View.Options), "Options", 0f, 0f, 1300f, 982f, () => Open(View.Lobby), out _);
            everyoneHeading = kit.Label(body, "", 35f, 18f, 1200f, 36f, 28f, MenuKit.Yellow);
            kit.Label(body, "Only for you", 35f, 676f, 1200f, 36f, 28f, MenuKit.Yellow);
            AddOption(body, rules[0], 30f, 232f, isWide: true); // over those it turns off
            for (var i = 1; i < rules.Count; i++)
            {
                // The last three are newer than the personal ones, and stand above them.
                AddOption(body, rules[i], 30f + ((i - 1) % 3 * 417f), ((i - 1) / 3) switch { 0 => 62f, 1 => 328f, 2 => 720f, _ => 498f });
                yield return "options";
            }
        }

        [HideFromIl2Cpp]
        private void AddOption(Transform body, Rule rule, float x, float y, bool isWide = false)
        {
            var (width, top) = isWide ? (1239f, 13f) : (405f, 8f);
            var card = kit.Card(body, rule.Title, x, y, width, isWide ? 84f : 158f);
            Icon(card, rule, 16f, top, 58f);
            var title = kit.Label(card, rule.Title, 88f, top, 188f, 58f, 25f, Color.white, TextAlignmentOptions.Left);
            ShrinkToFit(title, 18f);
            var help = isWide ? kit.Label(card, rule.Help, 290f, top, 790f, 58f, 21f, MenuKit.Soft, TextAlignmentOptions.Left)
                : kit.Label(card, rule.Help, 18f, 84f, 370f, 66f, 21f, MenuKit.Soft);
            help.richText = false; // names of players can be in it
            var state = kit.Label(card, "", 88f, top + 30f, 170f, 26f, 21f, Color.white, TextAlignmentOptions.Left); // under the title
            var button = Add(kit.Button(card, $"{rule.Title}Toggle", "ON", width - 67f, top - 2f, () =>
            {
                Set(rule, !rule.Setting.Value);
                Refresh();
            }, fontSize: 24f, width: 100f));
            var suggest = rule.OfHost == null ? null : Add(kit.Button(card, $"{rule.Title}Suggest", "Suggest", width - 80f, top - 2f, () =>
            {
                Suggestions.Toggle(lobby.GetMembers().First(m => m.IsLocal).ConnectionId, rules.IndexOf(rule), !IsOn(rule));
                Refresh();
            }, fontSize: 22f, width: 128f));
            toggles.Add((rule, button, suggest, title, state, help));
        }

        [HideFromIl2Cpp]
        private void Set(Rule rule, bool on)
        {
            rule.Setting.Value = on;
            ModConfig.Save(); // on every press, or quitting before a run would revert it
            TellRules();
        }

        /// <summary>Host: so that everyone sees in their lobby what kind of run it will be. It is sent again when the run starts.</summary>
        private void TellRules()
        {
            if (lobby.IsLocalPlayerHost)
            {
                Plugin.Services.GetRequiredService<ILobbySettingsService>().BroadcastToClients();
            }
        }

        private void RefreshOptions()
        {
            Text(everyoneHeading, lobby.IsLocalPlayerHost ? "For everyone" : "For everyone. The host decides, and you can suggest a change");
            foreach (var (rule, button, suggest, title, state, help) in toggles)
            {
                var (on, mine) = (IsOn(rule), rule.OfHost == null || lobby.IsLocalPlayerHost);
                var index = rules.IndexOf(rule);
                var isAsked = rule.OfHost != null && Suggestions.IsAsked(index);
                var isDeclined = !mine && Suggestions.IsDeclined(index);
                Show(button, mine);
                Enable(button, rule.Fixed?.Invoke() == null);
                MenuKit.SetLabel(button, on ? "ON" : "OFF");
                kit.SetBlue(button, on);
                title.rectTransform.sizeDelta = new Vector2(mine ? 188f : 156f, mine ? 58f : 32f);
                Text(state, mine ? "" : isDeclined ? "Not now" : on ? "On" : "Off");
                state.color = isDeclined ? MenuKit.Orange : on ? MenuKit.Green : MenuKit.Soft;
                if (suggest == null)
                {
                    continue;
                }

                Show(suggest, !mine);
                Enable(suggest, rule.Fixed?.Invoke() == null && !isDeclined);
                MenuKit.SetLabel(suggest, isAsked ? "Asked" : "Suggest");
                kit.SetBlue(suggest, isAsked);
                Text(help, mine && isAsked ? SuggestionText(index) : rule.Help); // the host sees here too who asked
                help.color = mine && isAsked ? MenuKit.Yellow : MenuKit.Soft;
            }
        }
    }
}
