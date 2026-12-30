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
    /// The team vote as a notice that slides in under the minimap while the fight goes on, laid out like the game's quest pop-up. The
    /// frame exists only in the main menu, so the lobby builds one there and keeps it; every vote shows a copy. Without it (or if
    /// anything in it fails) the question is plain text. Under it hangs a slim strip with the next question, if there is one.
    /// </summary>
    internal sealed class VotePanel
    {
        private const int Slots = 6;
        private const float Width = 320f;
        private const float Height = 176f;
        /// <summary>Drawn in the sizes below, then enlarged as a whole.</summary>
        private const float Scale = 1.4f;
        private const float Margin = 14f;
        private const float BarWidth = Width - (2f * Margin);
        private const float BarHeight = 5f;
        private const float PictureSize = 62f;
        private const float TextLeft = Margin + PictureSize + 12f;
        private const float FaceRow = 84f;
        private const float FaceSize = 28f;
        private const float KeyRow = 126f;
        private const float KeySize = 26f;
        private const float BarRow = 160f;
        private const float BelowMinimap = 430f;
        internal const float SlideSeconds = 0.3f;
        internal const float ResultSeconds = 1.2f;
        private const float StripWidth = Width - 24f;
        private const float StripHeight = 28f;
        private const float UnfoldSeconds = 0.2f;

        /// <summary>A face that has not answered yet.</summary>
        private static readonly Color Undecided = new(0.35f, 0.35f, 0.35f);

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

                kit.Portrait(window, Margin, 12f, PictureSize);
                Label(window, "Name", TextLeft, 5f, Width - TextLeft - Margin, 16f, Color.white);
                Label(window, "Question", TextLeft, 25f, Width - TextLeft - Margin, 24f, MenuKit.Yellow);
                Label(window, "Effect", TextLeft, 48f, Width - TextLeft - Margin, 16f, Color.white, 30f);
                Label(window, "Distance", Width - Margin - 60f, FaceRow + 2f, 60f, 17f, Color.white);
                window.Find("Distance").GetComponent<TextMeshProUGUI>().alignment = TextAlignmentOptions.Right;
                Label(window, "Prompt", Margin, KeyRow + 1f, BarWidth, 20f, Color.white);

                for (var i = 0; i < Slots; i++)
                {
                    var face = MenuKit.Box(window, "Voter" + i, Margin + (i * (FaceSize + 6f)), FaceRow, FaceSize, FaceSize, Undecided);
                    MenuKit.Box(face, "Answer", 0f, FaceSize + 1f, FaceSize, 4f, Color.clear);
                }

                MenuKit.Box(window, "TimeBack", Margin, BarRow, BarWidth, BarHeight, Color.black);
                MenuKit.Box(window, "Time", Margin, BarRow, BarWidth, BarHeight, MenuKit.Blue);
                MenuKit.Box(window, "Hold", Margin, BarRow, 0f, BarHeight, MenuKit.Green);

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
                    label.enableWordWrapping = height > 24f;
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
                Text("Name").text = $"{NameOf(vote.AskedBy)} asks";
                Text("Question").text = TeamVote.Question(vote.Topic);
                Text("Question").color = TeamVote.IsRisky(vote.Topic) ? MenuKit.Red : MenuKit.Yellow;
                var thing = TeamVote.Find(vote);
                Text("Effect").text = TeamVote.Effect(vote.Topic, thing);

                ShowFace("Portrait/Icon", vote.AskedBy);
                var (picture, colour) = TeamVote.IconOf(thing);
                if (picture != null)
                {
                    var icon = Part("Portrait/Icon").GetComponent<RawImage>();
                    (icon.texture, icon.color) = (picture, colour);
                }

                ShowVoters(vote);
                Text("Name").color = PlayerColours.Of(vote.AskedBy);
                MarkOnMinimap(vote);

                ShowNext(vote);
                Slide(0f);
                panel.SetActive(true);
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

        private int shownVoters;
        private (int, int, int) shownVotes = (-1, -1, -1);

        private void ShowFace(string image, uint player)
        {
            var asker = Plugin.Services.GetRequiredService<IPlayerManagerService>().GetPlayer(player);
            var face = asker == null ? null : Skins.Icon((ECharacter)asker.Character);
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
                Text("Strip/Next").text = $"Next: {TeamVote.Short(vote.NextTopic)}";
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
            var (yes, no) = KeyNames();
            var row = MenuKit.Box(body, "Keys", Margin, KeyRow, 1f, KeySize, Color.clear);
            AddKey(row, 0f, yes, "Hold: yes", MenuKit.Green, isLeft: true);
            AddKey(row, BarWidth * 0.55f, no, MyInputManager.IsUsingController() ? "Tap: no" : "No", MenuKit.Red, isLeft: false);
        }

        /// <summary>A key cap, or the mouse with that button lit, and what it does.</summary>
        private void AddKey(Transform row, float x, string key, string meaning, Color color, bool isLeft)
        {
            var font = Text("Prompt").font;
            var width = KeySize * 11f / 13f;
            if (UsesMouse)
            {
                MenuKit.Box(row, "Mouse", x, 0f, width, KeySize, Color.white).GetComponent<RawImage>().texture = Pictures.Mouse(isLeft, color);
            }
            else
            {
                width = MenuKit.SetKey(MenuKit.KeyCap(font, row, x, 0f, KeySize, out var name), name, key, KeySize);
            }

            x += width + 6f;
            MenuKit.Label(font, row, meaning, x, 0f, 110f, KeySize, 20f, color, TextAlignmentOptions.Left).enableWordWrapping = false;
        }

        /// <param name="timeLeft">1 to 0</param>
        /// <param name="hold">0 to 1: how far the button has been held towards a yes</param>
        /// <param name="visible">Not on top of a reward window</param>
        internal void Refresh(VoteState vote, bool canAnswer, float timeLeft, float hold, bool visible)
        {
            if (panel == null)
            {
                var (yes, no) = KeyNames();
                if (visible)
                {
                    ShowText($"{NameOf(vote.AskedBy)}: {TeamVote.Question(vote.Topic)}", canAnswer ? $"Hold {yes}: yes, {no}: no" : $"{vote.Yes.Length} yes, {vote.No.Length} no");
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
                ShowVotes(vote);
                ShowNext(vote);
                ShowDistance(vote);
                Text("Prompt").text = canAnswer ? "" : WaitingFor(vote);
                Part("Keys").gameObject.SetActive(canAnswer);
                Bar("Time", timeLeft);
                Bar("Hold", hold);
            }
            catch (Exception ex)
            {
                GiveUp(ex);
            }
        }

        private static string WaitingFor(VoteState vote)
        {
            var silent = vote.Voters.Where(v => !vote.Yes.Contains(v) && !vote.No.Contains(v)).ToArray();
            return silent.Length == 1 ? $"Waiting for {NameOf(silent[0])}" : $"Waiting for {silent.Length} players";
        }

        private void ShowDistance(VoteState vote)
        {
            var at = GameManager.Instance.player.transform.position;
            var metres = Mathf.RoundToInt(Vector2.Distance(new Vector2(at.x, at.z), new Vector2(vote.X, vote.Z)));
            if (metres != shownMetres)
            {
                shownMetres = metres;
                Text("Distance").text = $"{metres} m";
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
            var text = passed ? "The team agrees!" : "The team said no";
            if (panel == null)
            {
                ShowText(text, "");
            }
            else
            {
                panel.SetActive(true);
                Slide(1f); // all had said yes while it waited in line: decided before it could slide in
                ShowVotes(vote);
                Part("Keys").gameObject.SetActive(false);
                Bar("Hold", 0f);
                Bar("Time", 1f);
                Part("Time").GetComponent<RawImage>().color = passed ? MenuKit.Green : MenuKit.Red;
                Text("Prompt").text = text;
                Text("Prompt").color = passed ? MenuKit.Green : MenuKit.Red;
            }

            yield return new WaitForSecondsRealtime(ResultSeconds);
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

        private void Bar(string name, float part) =>
            Part(name).GetComponent<RectTransform>().sizeDelta = new Vector2(BarWidth * Mathf.Clamp01(part), BarHeight);

        /// <summary>From beyond the edge of the screen (0) to its place (1), fast first and then settling.</summary>
        private void Slide(float t)
        {
            var left = 1f - Mathf.Clamp01(t);
            panel.GetComponent<RectTransform>().anchoredPosition = new Vector2(-20f + (((Width * Scale) + 40f) * left * left * left), -BelowMinimap);
        }

        private void ShowVoters(VoteState vote)
        {
            shownVoters = vote.Voters.Length;
            for (var i = 0; i < Slots; i++)
            {
                var face = Part("Voter" + i);
                face.gameObject.SetActive(i < vote.Voters.Length);
                if (i < vote.Voters.Length)
                {
                    ShowFace("Voter" + i, vote.Voters[i]);
                }
            }
        }

        private void ShowVotes(VoteState vote)
        {
            if (vote.Voters.Length != shownVoters)
            {
                ShowVoters(vote); // somebody died or left
            }

            var votes = (vote.Voters.Length, vote.Yes.Length, vote.No.Length);
            if (votes == shownVotes)
            {
                return;
            }

            shownVotes = votes;
            for (var i = 0; i < Mathf.Min(vote.Voters.Length, Slots); i++)
            {
                var yes = vote.Yes.Contains(vote.Voters[i]);
                var no = vote.No.Contains(vote.Voters[i]);
                var face = Part("Voter" + i);
                face.GetComponent<RawImage>().color = yes || no ? Color.white : Undecided;
                face.Find("Answer").GetComponent<RawImage>().color = yes ? MenuKit.Green : no ? MenuKit.Red : Color.clear;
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
