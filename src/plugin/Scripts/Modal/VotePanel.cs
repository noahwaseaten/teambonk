using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts._Data;
using Assets.Scripts.Camera;
using TeamBonk.Common.Messages;
using TeamBonk.Configuration;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Button;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using Rewired;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Scripts.Modal
{
    /// <summary>
    /// The team vote as a card that slides in under the minimap while the fight goes on: two tiles that say what happens either way, and
    /// everybody's face flies to the one they pick. The frame exists only in the main menu, so the lobby builds one there and keeps it; every vote shows a copy. Without it (or if
    /// anything in it fails) the question is plain text. Under it hangs a slim strip with the next question, if there is one.
    /// </summary>
    internal sealed class VotePanel
    {
        private const int Slots = 6;
        private const float Width = 336f;
        private const float Height = 176f;
        /// <summary>Drawn in the sizes below, then enlarged as a whole.</summary>
        private const float Scale = 1.4f;
        /// <summary>The stone frame takes 13 of it.</summary>
        private const float Margin = 22f;
        private const float RowWidth = Width - (2f * Margin);
        private const float PictureSize = 34f;
        private const float TextLeft = Margin + PictureSize + 10f;
        /// <summary>The time left, as the line between the question and the choices.</summary>
        private const float BarRow = 64f;
        private const float BarHeight = 4f;
        private const float TileTop = 77f;
        private const float TileGap = 8f;
        private const float TileWidth = (RowWidth - TileGap) / 2f;
        private const float TileHeight = 77f;
        private const float TileEdge = 3f;
        private const float TilePadding = 11f;
        /// <summary>What happens on top, the button and the faces in one row below it.</summary>
        private const float WordsTop = 8f;
        private const float WordsHeight = 32f;
        private const float WordsSize = 26f;
        private const float RowTop = 43f;
        private const float KeySize = 22f;
        /// <summary>Of who has picked, in their tile, and of who has not, next to the name.</summary>
        private const float FaceSize = 24f;
        private const float SmallFaceSize = 18f;
        private const float FaceGap = 3f;
        private const float BelowMinimap = 430f;
        internal const float SlideSeconds = 0.3f;
        internal const float ResultSeconds = 1.2f;
        private const float StripWidth = Width - 24f;
        private const float StripHeight = 28f;
        private const float UnfoldSeconds = 0.2f;

        /// <summary>A face that has not answered yet.</summary>
        private static readonly Color Undecided = new(0.45f, 0.45f, 0.45f);
        private static readonly Color Chosen = new Color32(0x1F, 0x5C, 0x96, 0xFF);
        private static readonly Color Lost = new(1f, 1f, 1f, 0.35f);

        private static GameObject template;
        private static GameObject emptyFrame;
        private static GameObject emptyWindow;
        private static Color blue;
        private static GameObject emptyCard;

        private readonly float openedAt = Time.unscaledTime;
        private GameObject panel;
        private Transform body;
        private GameObject place;
        private MinimapCamera minimap;
        private string yes = "Yes";
        private string no = "No";
        private int shownMetres = -1;
        private int shownNext = -1;
        private float stripOpen;

        internal static void Prepare(MenuKit kit, Transform parent)
        {
            if (template != null)
            {
                return;
            }

            try
            {
                var window = kit.Panel(parent, "TeamBonkVote", 0f, 0f, Width, Height);
                var root = window.parent.gameObject;
                root.SetActive(false);

                emptyFrame = kit.Panel(parent, "TeamBonkFrame", 0f, 0f, Width, Height).parent.gameObject;
                emptyFrame.transform.SetParent(null, false);
                UnityEngine.Object.DontDestroyOnLoad(emptyFrame);
                emptyWindow = kit.Window(parent, "TeamBonkWindow", 0f, 0f, Width, Height, null, out _).parent.gameObject;
                emptyWindow.SetActive(false);
                emptyWindow.transform.SetParent(null, false);
                UnityEngine.Object.DontDestroyOnLoad(emptyWindow);
                blue = kit.MainColour;
                emptyCard = kit.Card(parent, "TeamBonkCard", 0f, 0f, Width, Height).gameObject;
                emptyCard.transform.SetParent(null, false);
                UnityEngine.Object.DontDestroyOnLoad(emptyCard);

                kit.Portrait(window, Margin, 0f, PictureSize).transform.parent.gameObject.SetActive(false); // only for AddPortraitFrame
                MenuKit.Box(window, "Picture", Margin, 20f, PictureSize, PictureSize, Color.white);
                Label(window, "Title", TextLeft, 16f, Width - TextLeft - Margin, 25f, MenuKit.Yellow, 26f);
                Label(window, "Name", TextLeft, 40f, 140f, 16f, Color.white, 18f);
                MenuKit.Box(window, "TimeBack", Margin, BarRow, RowWidth, BarHeight, Color.black);
                MenuKit.Box(window, "Time", Margin, BarRow, RowWidth, BarHeight, MenuKit.Blue);

                foreach (var isYes in new[] { true, false })
                {
                    var tile = kit.Card(window, isYes ? "Yes" : "No", 0f, 0f, TileWidth, TileHeight);
                    tile.pivot = new Vector2(0.5f, 0.5f); // it gives way and jumps around its middle
                    tile.anchoredPosition = new Vector2((isYes ? Margin : Margin + TileWidth + TileGap) + (TileWidth / 2f), -TileTop - (TileHeight / 2f));
                    MenuKit.Box(tile, "Fill", TileEdge, TileEdge, 0f, TileHeight - (2f * TileEdge), Chosen).SetAsFirstSibling();
                    Label(tile, "Words", TilePadding, WordsTop, TileWidth - (2f * TilePadding), WordsSize, Color.white, WordsHeight);
                    var words = tile.Find("Words").GetComponent<TextMeshProUGUI>();
                    words.alignment = TextAlignmentOptions.Center;
                    words.enableAutoSizing = words.enableWordWrapping = false; // both the same size, see FitWords
                }

                for (var i = 0; i < Slots; i++)
                {
                    MenuKit.Box(window, "Voter" + i, 0f, 0f, SmallFaceSize, SmallFaceSize, Undecided);
                }

                var strip = kit.Card(window, "Strip", 12f, Height, StripWidth, StripHeight);
                MenuKit.Box(strip, "Face", 4f, 4f, 20f, 20f, Color.white);
                Label(strip, "Next", 31f, 2f, StripWidth - 31f - 44f, 17f, Color.white);
                Label(strip, "More", StripWidth - 40f, 2f, 34f, 17f, MenuKit.Yellow);
                strip.Find("More").GetComponent<TextMeshProUGUI>().alignment = TextAlignmentOptions.Right;

                var rect = root.GetComponent<RectTransform>();
                rect.SetParent(null, false);
                rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one; // the top right corner
                rect.localScale = Vector3.one * Scale;
                UnityEngine.Object.DontDestroyOnLoad(root);
                template = root;

                void Label(Transform parent, string name, float x, float y, float width, float size, Color color, float height = 24f)
                {
                    var label = kit.Label(parent, "", x, y, width, height, size, color, TextAlignmentOptions.Left);
                    label.gameObject.name = name;
                    label.richText = false; // players choose their names
                    label.enableWordWrapping = false;
                    label.enableAutoSizing = true;
                    label.fontSizeMin = 13f;
                    label.fontSizeMax = size;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[vote] no notice, votes will be shown as text: {ex}");
            }
        }

        /// <summary>The game's own frame, for screens during a run. Placed like a box; what goes into it belongs in what comes back.</summary>
        internal static RectTransform AddFrame(Transform parent, string name, float x, float y, float width, float height)
        {
            if (emptyFrame == null)
            {
                return MenuKit.Box(parent, name, x, y, width, height, new Color32(0x25, 0x24, 0x28, 0xFF));
            }

            var frame = UnityEngine.Object.Instantiate(emptyFrame).GetComponent<RectTransform>();
            frame.name = name;
            frame.GetComponent<Image>().raycastTarget = false;
            MenuKit.Place(frame, parent, x, y, width, height);
            return frame.Find("Body").GetComponent<RectTransform>();
        }

        /// <summary>The window with the green title bar, in the middle of the screen. Null if the main menu had none.</summary>
        internal static RectTransform AddWindow(Transform parent, string title, float width, float height, System.Action onClose)
        {
            if (emptyWindow == null)
            {
                return null;
            }

            var window = UnityEngine.Object.Instantiate(emptyWindow, parent, false);
            var rect = window.GetComponent<RectTransform>();
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(width, height);
            rect.localScale = Vector3.one * Mathf.Min(1f, 960f / height); // somebody with one of everything
            var label = window.transform.Find("Header/Header/T_Title").GetComponent<TextMeshProUGUI>();
            label.richText = false; // players choose their names
            label.text = title;
            window.transform.Find("Header/Header/B_Back").GetComponent<CustomButton>().SetOnClickAction(onClose);
            window.SetActive(true);
            return window.transform.Find("Body").GetComponent<RectTransform>();
        }

        /// <summary>The red X of the game's windows on its own. Null if the menus were never seen.</summary>
        internal static CustomButton AddCross(Transform parent, string name, float x, float y, System.Action onClick)
        {
            if (emptyWindow == null)
            {
                return null;
            }

            var cross = UnityEngine.Object.Instantiate(emptyWindow.transform.Find("Header/Header/B_Back").gameObject, parent, false);
            cross.name = name;
            MenuKit.Place(cross.GetComponent<RectTransform>(), parent, x, y, 30f, 30f);
            var button = cross.GetComponent<CustomButton>();
            button.SetOnClickAction(onClick);
            return button;
        }

        /// <summary>The colour of a screen's main button.</summary>
        internal static void SetBlue(CustomButton button) => button.SetColours(blue, new Color(blue.r * 0.8f, blue.g * 0.8f, blue.b * 0.8f, blue.a));

        /// <summary>The thin bordered card of the lobby, for a word or two during a run.</summary>
        internal static RectTransform AddCard(Transform parent, string name, float x, float y, float width, float height)
        {
            if (emptyCard == null)
            {
                return MenuKit.Box(parent, name, x, y, width, height, new Color32(0x25, 0x24, 0x28, 0xFF));
            }

            var card = UnityEngine.Object.Instantiate(emptyCard).GetComponent<RectTransform>();
            card.name = name;
            MenuKit.Place(card, parent, x, y, width, height);
            return card;
        }

        /// <summary>The border of the game's portraits, which outside of the main menu exists only here. Null if that failed.</summary>
        internal static Image AddPortraitFrame(Transform portrait)
        {
            var original = template == null ? null : template.transform.Find("Body/Portrait/Border");
            return original == null ? null : UnityEngine.Object.Instantiate(original.gameObject, portrait, false).GetComponent<Image>();
        }

        internal VotePanel(VoteState vote)
        {
            if (template == null)
            {
                return;
            }

            try
            {
                panel = UnityEngine.Object.Instantiate(template, UiManager.Instance.encounterWindows.transform, false);
                body = panel.transform.Find("Body");
                var thing = TeamVote.Find(vote);
                (yes, no) = TeamVote.Choices(vote.Topic, thing);
                Text("Title").text = TeamVote.Title(vote.Topic);
                Text("Yes/Words").text = yes;
                Text("No/Words").text = no;

                ShowFace("Picture", vote.AskedBy);
                var (picture, colour) = TeamVote.IconOf(thing);
                if (picture != null)
                {
                    var icon = Part("Picture").GetComponent<RawImage>();
                    (icon.texture, icon.color) = (picture, colour);
                }

                ShowVotes(vote, isFirst: true);
                Text("Name").color = PlayerColours.Of(vote.AskedBy);
                MarkOnMinimap(vote);

                ShowNext(vote);
                Slide(0f);
                panel.SetActive(true);
                FitWords();
                AddKeys();
                MenuKit.PlaySelectSfx();
            }
            catch (Exception ex)
            {
                GiveUp(ex);
            }
        }

        /// <summary>Where the thing is that everybody is asked about.</summary>
        private void MarkOnMinimap(VoteState vote)
        {
            var player = GameManager.Instance.player;
            minimap = player.minimapCamera == null ? null : player.minimapCamera.GetComponent<MinimapCamera>();
            place = new GameObject("TeamBonkVotePlace");
            place.transform.position = new Vector3(vote.X, player.transform.position.y, vote.Z);
            if (minimap != null)
            {
                minimap.AddArrow(place.transform, PlayerColours.Of(vote.AskedBy));
            }
        }

        private void RemoveMark()
        {
            if (place == null)
            {
                return;
            }

            if (minimap != null)
            {
                minimap.RemoveArrow(place.transform);
            }

            UnityEngine.Object.Destroy(place);
            place = null;
        }

        private void ShowFace(string image, uint player)
        {
            var asker = Plugin.Services.GetRequiredService<IPlayerManagerService>().GetPlayer(player);
            var face = asker == null ? null : Skins.Icon((ECharacter)asker.Character);
#if DEBUG
            face ??= Skins.Icon((ECharacter)(player % 8)); // the made-up players of the test tour
#endif
            if (face != null)
            {
                Part(image).GetComponent<RawImage>().texture = face;
            }
        }

        /// <summary>Who wants what next, and how many more wait behind that. Unfolds from the notice, and only when there is something.</summary>
        private void ShowNext(VoteState vote)
        {
            var next = vote.Waiting == 0 ? 0 : HashCode.Combine(vote.Waiting, vote.NextTopic, vote.NextBy);
            if (next != shownNext && vote.Waiting > 0)
            {
                ShowFace("Strip/Face", vote.NextBy);
                Text("Strip/Next").text = $"Next: {TeamVote.Title(vote.NextTopic)}";
                Text("Strip/More").text = vote.Waiting > 1 ? $"+{vote.Waiting - 1}" : "";
            }

            shownNext = next;
            stripOpen = Mathf.MoveTowards(stripOpen, vote.Waiting > 0 ? 1f : 0f, Time.unscaledDeltaTime / UnfoldSeconds);
            var strip = Part("Strip");
            strip.gameObject.SetActive(stripOpen > 0f);
            strip.localScale = new Vector3(1f, stripOpen, 1f);
        }

        private static bool UsesMouse => ModConfig.VoteWithMouse.Value && !MyInputManager.IsUsingController();

        /// <summary>The player's own keys; on a controller both are the interact button.</summary>
        private static (string Yes, string No) KeyNames()
        {
            if (!MyInputManager.IsUsingController())
            {
                return UsesMouse ? ("Left click", "Right click") : (ModConfig.VoteYesKey.Value.ToString(), ModConfig.VoteNoKey.Value.ToString());
            }

            var map = MyInputManager.GetPlayer().controllers.maps.GetFirstElementMapWithAction(ControllerType.Joystick, MyInputManager.Interact, true);
            var button = map == null ? "Interact" : map.elementIdentifierName;
            return (button, button);
        }

        private void AddKeys()
        {
            var (yesKey, noKey) = KeyNames();
            AddKey(Part("Yes"), yesKey, "Hold", isLeft: true);
            AddKey(Part("No"), noKey, MyInputManager.IsUsingController() ? "Tap" : "Hold", isLeft: false);
        }

        /// <summary>The mouse with that button lit, or a key cap, and what to do with it.</summary>
        private void AddKey(Transform tile, string key, string how, bool isLeft)
        {
            const float Widest = 38f; // "Interact"
            var font = Text("Title").font;
            var row = MenuKit.Box(tile, "Keys", TilePadding, RowTop + 1f, KeySize, KeySize, Color.clear);
            row.gameObject.AddComponent<CanvasGroup>();
            var width = KeySize * 11f / 13f;
            if (UsesMouse)
            {
                MenuKit.Box(row, "Mouse", 0f, 0f, width, KeySize, Color.white).GetComponent<RawImage>().texture = Pictures.Mouse(isLeft, MenuKit.Yellow);
            }
            else
            {
                var cap = MenuKit.KeyCap(font, row, 0f, 0f, KeySize, out var name);
                width = MenuKit.SetKey(cap, name, key, KeySize);
                if (width > Widest)
                {
                    cap.localScale = Vector3.one * (Widest / width);
                    cap.anchoredPosition = new Vector2(0f, -KeySize * (1f - (Widest / width)) / 2f);
                    width = Widest;
                }
            }

            MenuKit.Label(font, row, how, width + 5f, 0f, 40f, KeySize, 16f, MenuKit.Yellow, TextAlignmentOptions.Left).enableWordWrapping = false;
        }

        /// <summary>As large as fits, and the same in both tiles: neither choice is the louder one.</summary>
        private void FitWords()
        {
            var (left, right) = (Text("Yes/Words"), Text("No/Words"));
            left.fontSize = right.fontSize = WordsSize;
            var widest = Mathf.Max(left.GetPreferredValues(yes).x, right.GetPreferredValues(no).x);
            left.fontSize = right.fontSize = WordsSize * Mathf.Min(1f, (TileWidth - (2f * TilePadding)) / widest);
        }

        /// <param name="timeLeft">1 to 0</param>
        /// <param name="canPress">The buttons count now: not in the first second</param>
        /// <param name="hold">0 to 1: how far the button has been held</param>
        /// <param name="visible">Not on top of a reward window</param>
        internal void Refresh(VoteState vote, bool canAnswer, bool canPress, float timeLeft, float hold, bool isForNo, bool visible)
        {
            if (panel == null)
            {
                var (yesKey, noKey) = KeyNames();
                if (visible)
                {
                    (yes, no) = TeamVote.Choices(vote.Topic, null);
                    ShowText($"{NameOf(vote.AskedBy)}: {TeamVote.Title(vote.Topic)}", canAnswer ? $"Hold {yesKey}: {yes}   {(MyInputManager.IsUsingController() ? "Tap" : "Hold")} {noKey}: {no}" : $"{yes}: {vote.Yes.Length}   {no}: {vote.No.Length}");
                }
                else
                {
                    Banner.Clear(Asking);
                }

                return;
            }

            try
            {
                panel.SetActive(visible);
                Slide((Time.unscaledTime - openedAt) / SlideSeconds);
                hasKeys = canAnswer;
                ShowVotes(vote);
                ShowNext(vote);
                ShowDistance(vote);
                ShowKeys(canPress);
                Bar(timeLeft);
                var me = Plugin.Services.GetRequiredService<IPlayerManagerService>().GetLocalPlayer().ConnectionId;
                Light("Yes", ref yesTile, vote.Yes.Contains(me), isForNo ? 0f : hold);
                Light("No", ref noTile, vote.No.Contains(me), isForNo ? hold : 0f);
            }
            catch (Exception ex)
            {
                GiveUp(ex);
            }
        }

        /// <summary>Until this player has picked.</summary>
        private bool hasKeys = true;

        /// <summary>Faint until they start to count, and gone once this player has picked.</summary>
        private void ShowKeys(bool canPress)
        {
            foreach (var keys in new[] { "Yes/Keys", "No/Keys" })
            {
                Part(keys).gameObject.SetActive(hasKeys);
                Part(keys).GetComponent<CanvasGroup>().alpha = canPress ? 1f : 0.4f;
            }
        }

        /// <summary>How far a tile is filled and how large it is right now.</summary>
        private (float Fill, float Size, bool IsLit) yesTile = (0f, 1f, false);
        private (float Fill, float Size, bool IsLit) noTile = (0f, 1f, false);

        /// <summary>It fills and gives way under the button, runs back when let go, and stays lit with a small jump once it is picked.</summary>
        private void Light(string name, ref (float Fill, float Size, bool IsLit) tile, bool isPicked, float hold)
        {
            if (isPicked && !tile.IsLit)
            {
                tile.Size = 1.05f;
            }

            tile.IsLit = isPicked;
            var held = Mathf.Clamp01(hold);
            tile.Fill = held > tile.Fill && !isPicked ? held : Mathf.MoveTowards(tile.Fill, isPicked ? 1f : held, Time.unscaledDeltaTime / 0.15f);
            tile.Size = Mathf.Lerp(tile.Size, held > 0f && !isPicked ? 0.97f : 1f, 1f - Mathf.Exp(-16f * Time.unscaledDeltaTime));
            Part(name).localScale = new Vector3(tile.Size, tile.Size, 1f);
            Part(name + "/Fill").GetComponent<RectTransform>().sizeDelta = new Vector2((TileWidth - (2f * TileEdge)) * tile.Fill, TileHeight - (2f * TileEdge));
        }

        private void ShowDistance(VoteState vote)
        {
            var at = GameManager.Instance.player.transform.position;
            var metres = Mathf.RoundToInt(Vector2.Distance(new Vector2(at.x, at.z), new Vector2(vote.X, vote.Z)));
            if (metres != shownMetres)
            {
                shownMetres = metres;
                Text("Name").text = $"{NameOf(vote.AskedBy)}, {metres} m";
            }
        }

        /// <summary>Says how it ended, then slides out by itself.</summary>
        internal void Finish(VoteState vote, bool? passed)
        {
            if (passed == null)
            {
                Close();
                return;
            }

            CoroutineRunner.Instance.Run(ShowResult(vote, passed.Value));
        }

        private IEnumerator ShowResult(VoteState vote, bool passed)
        {
            RemoveMark();
            if (panel == null)
            {
                ShowText(passed ? yes : no, "");
            }
            else
            {
                panel.SetActive(true);
                Slide(1f); // all had answered while it waited in line: decided before it could slide in
                hasKeys = false;
                ShowKeys(canPress: false);
                Bar(0f);
                Text(passed ? "Yes/Words" : "No/Words").color = MenuKit.Yellow;
                Text(passed ? "No/Words" : "Yes/Words").color = Lost;
                MenuKit.PlaySelectSfx();
                yesTile.IsLit = noTile.IsLit = false; // the jump is for the choice that won
                for (var t = 0f; t < ResultSeconds && panel != null; t += Time.unscaledDeltaTime)
                {
                    ShowVotes(vote);
                    Light("Yes", ref yesTile, passed, 0f);
                    Light("No", ref noTile, !passed, 0f);
                    yield return null;
                }
            }

            if (panel == null)
            {
                yield return new WaitForSecondsRealtime(ResultSeconds);
            }

            for (var t = 1f; t > 0f && panel != null; t -= Time.unscaledDeltaTime / SlideSeconds)
            {
                Slide(t);
                yield return null;
            }

            Close();
        }

        /// <summary>Refreshed every frame, so nothing is looked up by its name twice.</summary>
        private readonly Dictionary<string, Transform> parts = [];

        private Transform Part(string name) => parts.TryGetValue(name, out var part) ? part : parts[name] = body.Find(name);

        private TextMeshProUGUI Text(string name) => Part(name).GetComponent<TextMeshProUGUI>();

        private void Bar(float timeLeft) =>
            Part("Time").GetComponent<RectTransform>().sizeDelta = new Vector2(RowWidth * Mathf.Clamp01(timeLeft), BarHeight);

        /// <summary>From beyond the edge of the screen (0) to its place (1), fast first and then settling.</summary>
        private void Slide(float t)
        {
            var left = 1f - Mathf.Clamp01(t);
            panel.GetComponent<RectTransform>().anchoredPosition = new Vector2(-20f + (((Width * Scale) + 40f) * left * left * left), -BelowMinimap);
        }

        /// <summary>Whose face each of the six is. A copy: the host takes out who dies or leaves.</summary>
        private uint[] shownVoters = [];
        private readonly Vector3[] faces = new Vector3[Slots];

        /// <summary>Faces of who has not picked wait next to the name, then fly to their tile.</summary>
        private void ShowVotes(VoteState vote, bool isFirst = false)
        {
            if (!shownVoters.SequenceEqual(vote.Voters))
            {
                shownVoters = vote.Voters;
                for (var i = 0; i < Slots; i++)
                {
                    Part("Voter" + i).gameObject.SetActive(i < shownVoters.Length);
                    if (i < shownVoters.Length)
                    {
                        ShowFace("Voter" + i, shownVoters[i]);
                    }
                }
            }

            var shown = shownVoters.Take(Slots).ToArray();
            var silent = shown.Where(v => !vote.Yes.Contains(v) && !vote.No.Contains(v)).ToArray();
            for (var i = 0; i < shown.Length; i++)
            {
                var isSilent = silent.Contains(shown[i]);
                var row = isSilent ? silent : shown.Where((vote.Yes.Contains(shown[i]) ? vote.Yes : vote.No).Contains).ToArray();
                var at = Array.IndexOf(row, shown[i]);
                Vector3 target; // x, y and size
                if (isSilent)
                {
                    target = new Vector3(Width - Margin - ((silent.Length - at) * (SmallFaceSize + FaceGap)) + FaceGap, 40f, SmallFaceSize);
                }
                else
                {
                    // Beside the button at first, then in the middle. Many of them move together, one a little over the other.
                    var room = TileWidth - (2f * TilePadding) - (hasKeys ? 58f : 0f);
                    var step = row.Length < 2 ? 0f : Mathf.Min(FaceSize + FaceGap, (room - FaceSize) / (row.Length - 1));
                    var width = FaceSize + (step * (row.Length - 1));
                    var left = (vote.Yes.Contains(shown[i]) ? Margin : Margin + TileWidth + TileGap) + (hasKeys ? TileWidth - TilePadding - width : (TileWidth - width) / 2f);
                    target = new Vector3(left + (at * step), TileTop + RowTop, FaceSize);
                }

                faces[i] = isFirst ? target : Vector3.Lerp(faces[i], target, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
                var face = Part("Voter" + i).GetComponent<RectTransform>();
                face.anchoredPosition = new Vector2(faces[i].x, -faces[i].y);
                face.sizeDelta = new Vector2(faces[i].z, faces[i].z);
                face.GetComponent<RawImage>().color = isSilent ? Undecided : Color.white;
            }
        }

        private const string Asking = "vote";

        private static void ShowText(string title, string detail) =>
            Banner.Show(Asking, new Banner.Message { Title = title, Detail = detail, At = Banner.Place.Low });

        private void GiveUp(Exception ex)
        {
            Plugin.Log.LogWarning($"[vote] the notice failed, showing text: {ex}");
            Close();
        }

        internal void Close()
        {
            RemoveMark();
            if (panel != null)
            {
                UnityEngine.Object.Destroy(panel);
                panel = null;
            }

            Banner.Clear(Asking);
        }

        private static string NameOf(uint player) =>
            Plugin.Services.GetRequiredService<IPlayerManagerService>().GetPlayer(player)?.Name ?? "A teammate";
    }
}
