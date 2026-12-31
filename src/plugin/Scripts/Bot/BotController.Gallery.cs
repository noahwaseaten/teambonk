// Debug-only test tooling. See docs/netplay/05-local-testing.md.
#if DEBUG
using System.Collections;
using System.IO;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Modal;
using TeamBonk.Services;
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>TB_GALLERY=folder: one copy opens every multiplayer screen with made-up friends, saves a picture of each, and closes.</summary>
    public partial class BotController
    {
        private static readonly string gallery = System.Environment.GetEnvironmentVariable("TB_GALLERY");
        private bool galleryStarted;

        /// <summary>True: nothing else for the bot to do.</summary>
        private bool TickGallery()
        {
            if (string.IsNullOrEmpty(gallery))
            {
                return false;
            }

            if (!galleryStarted && WindowManager.activeWindow != null && WindowManager.activeWindow.name == "Menu" && Plugin.Instance.PlayTogetherButton != null)
            {
                galleryStarted = true;
                CoroutineRunner.Instance.Run(gallery == "press" ? PressButtons() : gallery == "solo" ? SoloScene() : gallery == "locked" ? LockedScene() : ShowGallery());
            }

            if (gallery is not ("press" or "solo" or "locked") && Rewired.ReInput.isReady)
            {
                // The window may take the focus, and whoever sits at the computer goes on typing.
                Rewired.ReInput.players.GetPlayer(0).controllers.maps.SetAllMapsEnabled(false);
            }

            return true;
        }

        /// <summary>TB_GALLERY=press: opens Multiplayer, says what shows in each frame, and whether a mouse could press the buttons. No pictures.</summary>
        private IEnumerator PressButtons()
        {
            yield return new WaitForSecondsRealtime(3f);
            var menu = Plugin.Instance.GetMainMenu();
            for (var round = 0; round < 2; round++)
            {
                Plugin.Instance.PlayTogetherButton.OnClick();
                var before = "";
                for (var frame = 0; frame < 90; frame++)
                {
                    var now = LobbyPanel.Current == null ? "no panel" : LobbyPanel.Current.TestLook();
                    if (now != before)
                    {
                        Plugin.Log.LogInfo($"[press] frame {frame}: {now}");
                        before = now;
                    }

                    yield return null;
                }

                // As a player would: change the name, host, look at the characters, come back, leave.
                foreach (var name in new[] { "NameButton", "EntryConfirmButton", "", "HostButton", "CharacterButton", "", "OptionsButton", "" })
                {
                    if (name == "")
                    {
                        if (LobbyPanel.Current.IsAway) menu.GoToMenu();
                        else if (LobbyPanel.Current.TestView == "Entry") LobbyPanel.Current.TestOpen(1);
                        yield return new WaitForSecondsRealtime(0.5f);
                        continue;
                    }

                    LobbyPanel.Current.TestPress(name);
                    yield return new WaitForSecondsRealtime(name == "HostButton" ? 3f : 1f);
                    Plugin.Log.LogInfo($"[press] === pressed {name}: {LobbyPanel.Current.TestView}, {LobbyPanel.Current.TestLook()}");
                }

                LobbyPanel.Current.TestPress("");
                menu.GoToMenu();
                yield return new WaitForSecondsRealtime(1f);
            }

            Plugin.Log.LogInfo("[gallery] done");
            Application.Quit();
        }

        /// <summary>TB_GALLERY=locked: looks at a character that is not unlocked, leaves with the X, and says who stands on the stage.</summary>
        private IEnumerator LockedScene()
        {
            yield return new WaitForSecondsRealtime(3f);
            var menu = Plugin.Instance.GetMainMenu();
            Plugin.Instance.PlayTogetherButton.OnClick();
            yield return new WaitForSecondsRealtime(3f);
            LobbyPanel.Current.TestPress("HostButton");
            yield return new WaitForSecondsRealtime(3f);
            CharacterMenu.selectedCharacter = ECharacter.Fox; // these saves remember one that is locked
            Say("in the lobby");
            LobbyPanel.Current.TestPress("CharacterButton");
            yield return new WaitForSecondsRealtime(1.5f);
            var characters = menu.tabCharacters.GetComponentInChildren<CharacterMenu>(true);
            foreach (var button in characters.characterButtons)
            {
                if (!button.canUseCharacter)
                {
                    Plugin.Log.LogInfo($"[locked] clicks {button.characterData.eCharacter}.");
                    button.StartHover();
                    button.OnClick();
                    break;
                }
            }

            yield return new WaitForSecondsRealtime(1f);
            Say("looking at a locked one");
            OwnShot.Take("locked-0-looking");
            yield return new WaitForSecondsRealtime(1f);
            menu.GoToMenu();
            yield return new WaitForSecondsRealtime(2f);
            Say("back in the lobby");
            OwnShot.Take("locked-1-back");
            yield return new WaitForSecondsRealtime(2f);
            Plugin.Log.LogInfo("[gallery] done");
            Application.Quit();

            static void Say(string when)
            {
                var shown = UnityEngine.Object.FindObjectOfType<CharacterDisplay>();
                Plugin.Log.LogInfo($"[locked] {when}: selected {CharacterMenu.selectedCharacter}, on the stage {shown.currentCharacter?.eCharacter}, "
                    + $"material {shown.playerRenderer.renderer?.sharedMaterial?.name}.");
            }
        }

        /// <summary>A picture taken by the game itself, in place of the note that asks for one.</summary>
        [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
        private IEnumerator ShowGallery()
        {
            var number = 0;
            string note = null;

            // The picture is taken from outside (artifacts/shots.ps1), which removes the note again.
            // TB_OWNSHOTS: on a hidden desktop nobody else can take the picture.
            var own = System.Environment.GetEnvironmentVariable("TB_OWNSHOTS") == "1";
            void Shot(string name)
            {
                File.WriteAllText(note = Path.Combine(gallery, $"{number++:00}-{name}.want"), "");
                if (own) CoroutineRunner.Instance.Run(OwnShot.TakeOwn(note));
            }

            static WaitForSecondsRealtime Wait(float seconds) => new(seconds);

            yield return Wait(3f);
            Shot("menu");
            while (File.Exists(note)) yield return null;
            if (System.Environment.GetEnvironmentVariable("TB_LOBBYONLY") != "1")
            {
                Plugin.Instance.GetMainMenu().GoToSettings();
                yield return Wait(1f);
                Shot("settings");
                var all = UnityEngine.Object.FindObjectOfType<Settings>(true).settingsWindow.allButtons;
                var dead = 0;
                for (var i = 0; i < all.Count; i++) dead += all[i] == null ? 1 : 0;
                Plugin.Log.LogInfo($"[settings] dead buttons: {dead} of {all.Count}");
                while (File.Exists(note)) yield return null;
                Configuration.ModConfig.TeamQuests.Value = false;
                Plugin.Instance.GetMainMenu().GoToQuests();
                yield return Wait(1f);
                Shot("quests-off");
                while (File.Exists(note)) yield return null;
                Plugin.Instance.GetMainMenu().GoToMenu();
                Configuration.ModConfig.TeamQuests.Value = true;
                Configuration.ModConfig.SaveProgress.Value = true; // gallery.sh puts the settings back
                QuestBook.TestFill();
                Plugin.Instance.GetMainMenu().GoToQuests();
                yield return Wait(1f);
                var quests = UnityEngine.Object.FindObjectOfType<QuestsWindowNew>(true);
                if (QuestProbe.IsOn)
                {
                    yield return QuestProbe.Run(quests);
                    yield return Wait(1f);
                    Application.Quit();
                    yield break;
                }

                quests.tabNavigation.ButtonPressed(quests.tabNavigation.buttons.Length - 1, true);
                yield return Wait(1f);
                Shot("quests");
                while (File.Exists(note)) yield return null;
                var silver = SaveManager.Instance.progression.silver;
                var content = quests.tabVertNavigation.buttonsParent.transform;
                for (var i = 0; i < content.childCount; i++)
                {
                    if (content.GetChild(i).gameObject.activeSelf)
                    {
                        content.GetChild(i).GetComponent<MyButton>().OnClick(); // the first can be claimed
                        content.GetChild(i).GetComponent<MyButton>().StartHover();
                        break;
                    }
                }

                yield return Wait(1f);
                Plugin.Log.LogInfo($"[picture] silver {silver} -> {SaveManager.Instance.progression.silver}");
                Shot("quests-claimed");
                while (File.Exists(note)) yield return null;
                quests.tabNavigation.ButtonPressed(0, true);
                yield return Wait(1f);
                Shot("quests-first-tab");
                while (File.Exists(note)) yield return null;
                if (System.Environment.GetEnvironmentVariable("TB_QUESTSONLY") == "1")
                {
                    Application.Quit();
                    yield break;
                }
            }

            Plugin.Instance.GetMainMenu().GoToMenu();
            yield return Wait(1f);
            Plugin.Instance.PlayTogetherButton.OnClick();
            yield return Wait(1f); // it counts as away from its first frame on
            for (var i = 0; i < 60 && LobbyPanel.Current?.IsAway != false; i++) yield return Wait(0.5f); // slow on purpose while somebody plays
            yield return Wait(2f);
            Shot("home-empty");
            var look = LobbyPanel.Current.TestLook();
            Plugin.Log.LogInfo($"[gallery] {(look.Contains("menu 0,") ? "menu hidden" : "FAIL: the menu shows behind the lobby")}: {look}");
            while (File.Exists(note)) yield return null;
            PastRuns.TestFill();
            LobbyPanel.Current.TestOpen(7);
            yield return Wait(1f);
            Shot("runs");
            while (File.Exists(note)) yield return null;
            LobbyPanel.Current.TestRun(2);
            yield return Wait(1f);
            Shot("runs-six");
            while (File.Exists(note)) yield return null;
            LobbyPanel.Current.TestOpen(1);
            Configuration.ModConfig.SteamOnly.Value = true;
            netplaySessionService.Host(); // refused: this copy runs without Steam
            yield return Wait(1f);
            Shot("home-no-steam");
            while (File.Exists(note)) yield return null;
            netplaySessionService.Cancel();
            Configuration.ModConfig.SteamOnly.Value = false;
            netplaySessionService.Join("127.0.0.1:9"); // nobody there
            for (var i = 0; i < 60 && netplaySessionService.Problem == null; i++) yield return Wait(0.5f);
            yield return Wait(1f);
            Shot("no-answer");
            while (File.Exists(note)) yield return null;
            netplaySessionService.Cancel();
            LobbyPanel.TestShowLobbies();
            yield return Wait(1f);
            Shot("home");
            while (File.Exists(note)) yield return null;
            if (UpdateCheck.State == UpdateCheck.Step.Available)
            {
                UpdateCheck.Press();
                for (var i = 0; i < 40 && UpdateCheck.State == UpdateCheck.Step.Installing; i++) yield return Wait(0.5f);
                yield return Wait(1f);
                Shot("home-updated");
                while (File.Exists(note)) yield return null;
            }

            LobbyPanel.Current.TestOpen(0);
            yield return Wait(1f);
            Shot("join");
            while (File.Exists(note)) yield return null;
            LobbyPanel.Current.TestOpen(1);
            netplaySessionService.Host();
            yield return Wait(3f);
            Shot("lobby-1");
            while (File.Exists(note)) yield return null;
            foreach (var (count, name) in new[] { (1, "lobby-2"), (3, "lobby-4"), (5, "lobby-6") })
            {
                LobbyViewService.TestFriends = count;
                yield return Wait(0.45f);
                Shot($"{name}-arriving");
                while (File.Exists(note)) yield return null;
                yield return Wait(2f);
                Shot(name);
                while (File.Exists(note)) yield return null;
            }

            LobbyViewService.TestFriends = 2;
            LobbyPanel.Current.TestOpen(6);
            yield return Wait(2f);
            Shot("invite");
            while (File.Exists(note)) yield return null;
            LobbyPanel.Current.TestOpen(2);
            yield return Wait(2f);
            Shot("invite-shown");
            while (File.Exists(note)) yield return null;
            LobbyPanel.Current.TestOpen(3);
            yield return Wait(1f);
            Shot("options");
            while (File.Exists(note)) yield return null;
            Configuration.ModConfig.OriginalGame.Value = true;
            LobbyPanel.Current.TestOpen(3);
            yield return Wait(1f);
            Shot("options-original");
            while (File.Exists(note)) yield return null;
            Configuration.ModConfig.OriginalGame.Value = false;
            LobbyPanel.Current.TestOpen(4);
            yield return Wait(1f);
            LobbyPanel.Current.TestOpen(5);
            yield return Wait(2f);
            Shot("characters");
            while (File.Exists(note)) yield return null;
            Plugin.Log.LogInfo("[gallery] done.");
            Application.Quit();
        }
    }
}
#endif
